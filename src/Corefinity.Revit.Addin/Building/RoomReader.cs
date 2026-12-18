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
        rooms.AddRange(ReadDocument(document, Transform.Identity, "host"));
        foreach (var link in new FilteredElementCollector(document).OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>())
        {
            if (link.GetLinkDocument() is { } linked)
            {
                rooms.AddRange(ReadDocument(linked, link.GetTotalTransform(), linked.Title));
            }
        }

        return rooms;
    }

    private static IEnumerable<CatalogRoom> ReadDocument(Document document, Transform transform, string source)
    {
        var ceilings = CeilingHeights(document);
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
                outline);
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
