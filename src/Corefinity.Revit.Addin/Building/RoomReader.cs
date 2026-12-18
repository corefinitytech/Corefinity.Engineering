using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;

using Corefinity.Contracts.Revit;

namespace Corefinity.Revit.Addin.Building;

/// <summary>
/// Reads the placed rooms of a model and of its loaded links, in the host model's coordinates, for HVAC design.
/// Read-only; API thread only.
/// </summary>
internal static class RoomReader
{
    private const int MaxOutlinePoints = 400;

    public static IReadOnlyList<CatalogRoom> Read(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var rooms = new List<CatalogRoom>();
        // Angle from project north to true north in the host model (radians, counterclockwise positive).
        var northDeg = (document.ActiveProjectLocation?.GetProjectPosition(XYZ.Zero)?.Angle ?? 0) * 180 / Math.PI;
        rooms.AddRange(ReadDocument(document, Transform.Identity, "host", northDeg));
        foreach (var link in new FilteredElementCollector(document).OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>())
        {
            if (link.GetLinkDocument() is { } linked)
            {
                rooms.AddRange(ReadDocument(linked, link.GetTotalTransform(), linked.Title, northDeg));
            }
        }

        return rooms;
    }

    private static IEnumerable<CatalogRoom> ReadDocument(Document document, Transform transform, string source, double northDeg)
    {
        var ceilings = CeilingHeights(document);
        var windows = WindowsByHost(document);
        var options = new SpatialElementBoundaryOptions { SpatialElementBoundaryLocation = SpatialElementBoundaryLocation.Finish };
        foreach (var room in new FilteredElementCollector(document).OfCategory(BuiltInCategory.OST_Rooms).WhereElementIsNotElementType().OfType<Room>())
        {
            if (room.Area <= 0 || room.Level is not { } level || room.Location is null)
            {
                continue;
            }

            var outline = Outline(room, options, transform);
            if (outline.Count < 3)
            {
                continue;
            }

            ceilings.TryGetValue(room.Id, out var ceilingFeet);
            yield return new CatalogRoom(
                source,
                room.UniqueId,
                room.Number ?? string.Empty,
                room.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? string.Empty,
                level.Name,
                Mm(level.Elevation + transform.Origin.Z),
                Math.Round(UnitUtils.ConvertFromInternalUnits(room.Area, UnitTypeId.SquareMeters), 2),
                Mm(room.UnboundedHeight),
                ceilingFeet > 0 ? Mm(ceilingFeet) : null,
                outline,
                Exposures(room, options, transform, northDeg, windows));
        }
    }

    /// <summary>The outer boundary loop (the longest), tessellated and transformed into host coordinates.</summary>
    private static List<CatalogPoint> Outline(Room room, SpatialElementBoundaryOptions options, Transform transform)
    {
        var loops = room.GetBoundarySegments(options);
        if (loops is null || loops.Count == 0)
        {
            return [];
        }

        var outer = loops.OrderByDescending(loop => loop.Sum(s => s.GetCurve()?.Length ?? 0)).First();
        var points = new List<CatalogPoint>();
        foreach (var segment in outer)
        {
            if (segment.GetCurve() is not { } curve)
            {
                continue;
            }

            var tessellated = curve.Tessellate();
            foreach (var point in tessellated.Take(tessellated.Count - 1))
            {
                var p = transform.OfPoint(point);
                points.Add(new CatalogPoint(Mm(p.X), Mm(p.Y)));
            }
        }

        return points.Count > MaxOutlinePoints ? [.. points.Where((_, i) => i % ((points.Count / MaxOutlinePoints) + 1) == 0)] : points;
    }

    /// <summary>
    /// The room's exterior walls: each boundary segment whose element is a wall of exterior function (or a curtain
    /// wall), with the direction it faces, its area over the room's height, and the windows hosted in it along the
    /// segment. Segments are merged by facing (to the nearest degree).
    /// </summary>
    private static List<CatalogExposure> Exposures(Room room, SpatialElementBoundaryOptions options, Transform transform, double northDeg, Dictionary<ElementId, List<FamilyInstance>> windows)
    {
        var document = room.Document;
        var height = room.UnboundedHeight;
        var z = (room.Level?.Elevation ?? 0) + 1;
        var byFacing = new Dictionary<int, (double Wall, double Glass)>();
        foreach (var loop in room.GetBoundarySegments(options) ?? [])
        {
            foreach (var segment in loop)
            {
                if (document.GetElement(segment.ElementId) is not Wall wall || segment.GetCurve() is not { } curve || curve.Length <= 0)
                {
                    continue;
                }

                var curtain = wall.WallType.Kind == WallKind.Curtain;
                var exterior = wall.WallType.get_Parameter(BuiltInParameter.FUNCTION_PARAM)?.AsInteger() == (int)WallFunction.Exterior;
                if (!exterior && !curtain)
                {
                    continue;
                }

                var a = curve.GetEndPoint(0);
                var b = curve.GetEndPoint(1);
                var along = (b - a).Normalize();
                var normal = new XYZ(along.Y, -along.X, 0);
                var mid = curve.Evaluate(0.5, true);
                if (room.IsPointInRoom(new XYZ(mid.X + (normal.X * 0.5), mid.Y + (normal.Y * 0.5), z)))
                {
                    normal = normal.Negate();
                }

                // A wall with a room on its other side is a partition, whatever its type says: glazed partitions,
                // storage cages and curtain-wall screens between rooms carry no outdoor load.
                var reach = wall.Width + 0.5;
                if (document.GetRoomAtPoint(new XYZ(mid.X + (normal.X * reach), mid.Y + (normal.Y * reach), z)) is { } other && other.Id != room.Id)
                {
                    continue;
                }

                var world = transform.OfVector(normal);
                var azimuth = ((Math.Atan2(world.X, world.Y) * 180 / Math.PI) - northDeg + 720) % 360;
                var wallArea = curve.Length * height;
                var glass = curtain ? wallArea : 0;
                if (!curtain && windows.TryGetValue(wall.Id, out var hosted))
                {
                    foreach (var window in hosted)
                    {
                        if (window.Location is LocationPoint lp && curve.Distance(new XYZ(lp.Point.X, lp.Point.Y, a.Z)) < wall.Width + 1
                            && lp.Point.Z >= (room.Level?.Elevation ?? 0) - 1 && lp.Point.Z <= (room.Level?.Elevation ?? 0) + height)
                        {
                            glass += WindowArea(window);
                        }
                    }
                }

                var key = (int)Math.Round(azimuth) % 360;
                byFacing.TryGetValue(key, out var sum);
                byFacing[key] = (sum.Wall + wallArea, sum.Glass + Math.Min(glass, wallArea));
            }
        }

        return [.. byFacing.Select(f => new CatalogExposure(f.Key, M2(f.Value.Wall), M2(Math.Min(f.Value.Glass, f.Value.Wall))))];
    }

    private static Dictionary<ElementId, List<FamilyInstance>> WindowsByHost(Document document)
    {
        var map = new Dictionary<ElementId, List<FamilyInstance>>();
        foreach (var window in new FilteredElementCollector(document).OfCategory(BuiltInCategory.OST_Windows).WhereElementIsNotElementType().OfType<FamilyInstance>())
        {
            if (window.Host is { } host)
            {
                if (!map.TryGetValue(host.Id, out var list))
                {
                    map[host.Id] = list = [];
                }

                list.Add(window);
            }
        }

        return map;
    }

    /// <summary>Rough opening width × height (feet²), from the instance or its type.</summary>
    private static double WindowArea(FamilyInstance window)
    {
        double Get(BuiltInParameter id) =>
            window.get_Parameter(id)?.AsDouble() is > 0 and var v ? v : window.Symbol?.get_Parameter(id)?.AsDouble() ?? 0;
        var width = Get(BuiltInParameter.WINDOW_WIDTH);
        if (width <= 0)
        {
            width = Get(BuiltInParameter.FAMILY_WIDTH_PARAM);
        }

        var height = Get(BuiltInParameter.WINDOW_HEIGHT);
        if (height <= 0)
        {
            height = Get(BuiltInParameter.FAMILY_HEIGHT_PARAM);
        }

        return width * height;
    }

    private static double M2(double squareFeet) => Math.Round(UnitUtils.ConvertFromInternalUnits(squareFeet, UnitTypeId.SquareMeters), 2);

    /// <summary>Lowest ceiling height above its level for each room that contains a ceiling's centre (feet).</summary>
    private static Dictionary<ElementId, double> CeilingHeights(Document document)
    {
        var heights = new Dictionary<ElementId, double>();
        foreach (var ceiling in new FilteredElementCollector(document).OfCategory(BuiltInCategory.OST_Ceilings).WhereElementIsNotElementType())
        {
            if (ceiling.get_BoundingBox(null) is not { } box || document.GetElement(ceiling.LevelId) is not Level level)
            {
                continue;
            }

            var height = ceiling.get_Parameter(BuiltInParameter.CEILING_HEIGHTABOVELEVEL_PARAM)?.AsDouble() ?? 0;
            if (height <= 0)
            {
                continue;
            }

            var centre = new XYZ((box.Min.X + box.Max.X) / 2, (box.Min.Y + box.Max.Y) / 2, level.Elevation + Math.Min(height / 2, 3));
            if (document.GetRoomAtPoint(centre) is { } room && (!heights.TryGetValue(room.Id, out var existing) || height < existing))
            {
                heights[room.Id] = height;
            }
        }

        return heights;
    }

    private static double Mm(double feet) => Math.Round(UnitUtils.ConvertFromInternalUnits(feet, UnitTypeId.Millimeters), 1);
}
