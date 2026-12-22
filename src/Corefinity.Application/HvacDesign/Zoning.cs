using System.Globalization;

using Corefinity.Application.HvacBuild;
using Corefinity.Contracts.Cad;
using Corefinity.Contracts.Revit;
using Corefinity.Domain.HvacBuild;

namespace Corefinity.Application.HvacDesign;

/// <summary>A room whose air comes from a zone's unit: its terminals (in its own frame) and its air.</summary>
internal sealed record SharedRoom(
    CatalogRoom Room,
    RoomTypeRule Rule,
    string Label,
    HvacDesigner.Frame Frame,
    List<CadPoint> Supply,
    List<CadPoint> Return,
    double SupplyLps,
    double ReturnLps,
    double OutdoorLps,
    double DutyLps)
{
    public string Key => Room.Number + "\n" + Room.Name;

    public bool IsCorridor => Rule.Name.Contains("corridor", StringComparison.OrdinalIgnoreCase)
        || Rule.Keywords.Any(k => string.Equals(k, "corridor", StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// The rooms of one level that share units, and the heights every shared duct of the level runs at: supply above the
/// highest ceiling of those rooms, return one duct depth above it, exhaust above that. One height per system lets a
/// main meet any room's run end to end.
/// </summary>
internal sealed class SharedLevel(double supplyBottomMm, double ductHeightMm)
{
    public List<SharedRoom> Rooms { get; } = [];

    public double SupplyBottom { get; } = supplyBottomMm;

    public double SupplyCentre => SupplyBottom + (ductHeightMm / 2);

    public double ReturnCentre => SupplyBottom + ductHeightMm + 100 + (ductHeightMm / 2);

    /// <summary>Exhaust runs in the return layer: a room with exhaust has no return grilles, so the two never meet in a room.</summary>
    public double ExhaustBottom => SupplyBottom + ductHeightMm + 100;
}

/// <summary>
/// Zoning (D-033): the rooms of a level that do not need a unit of their own are grouped, in order along the level,
/// into zones no larger than the largest unit available; each zone gets one air handling unit and supply and return
/// mains to every room. The main runs along the zone's corridor when it has one (the corridor's own terminals hang
/// off it), otherwise along the zone's middle. The unit stands in the nearest plant room of the level (a room named
/// mechanical, plant, AHU, fan room or HVAC) with a lead to the main, or at the main's end when the level has none.
/// Every piece of a main is sized by equal friction for the air of the rooms beyond it.
/// </summary>
internal static class Zoning
{
    /// <summary>Length a fitting needs beyond the duct width on each leg, mm.</summary>
    internal const double FittingMarginMm = 300;

    private static readonly string[] PlantWords = ["MECH", "PLANT", "AHU", "FAN ROOM", "HVAC"];

    public static Dictionary<string, string> Plan(string levelName, IReadOnlyList<CatalogRoom> levelRooms, SharedLevel shared, HvacDesignSettings s,
        List<BuildItem> items, List<string> notes, ref int sequence)
    {
        var servedBy = new Dictionary<string, string>(StringComparer.Ordinal);
        var largest = s.Equipment[^1];
        var axisRoom = shared.Rooms.OrderByDescending(r => r.IsCorridor ? 1 : 0).ThenByDescending(r => r.Room.AreaM2).First();
        var axis = HvacDesigner.Frame.Of(axisRoom.Room.Outline);
        var zones = new List<List<SharedRoom>>();
        foreach (var room in shared.Rooms.OrderBy(r => axis.ToLocal(Centre(r.Room)).X))
        {
            if (zones.Count == 0 || zones[^1].Sum(r => r.DutyLps) + room.DutyLps > largest.CapacityLps)
            {
                zones.Add([]);
            }

            zones[^1].Add(room);
        }

        var plants = levelRooms.Where(r => PlantWords.Any(w => (r.Name ?? string.Empty).ToUpperInvariant().Contains(w, StringComparison.Ordinal))).ToList();
        for (var n = 0; n < zones.Count; n++)
        {
            var zone = zones[n];
            var tag = string.Create(CultureInfo.InvariantCulture, $"AHU-{HvacDesigner.Clean(string.Empty, levelName)}-{n + 1}");
            var host = zone.Where(r => r.IsCorridor).OrderByDescending(r => r.Room.AreaM2).FirstOrDefault();
            var frame = HvacDesigner.Frame.Of((host ?? zone.MaxBy(r => r.Room.AreaM2)!).Room.Outline);
            var supply = new List<(CadPoint P, double Flow)>();
            var returns = new List<(CadPoint P, double Flow)>();
            double v;
            if (host is not null)
            {
                var local = host.Supply.Select(p => frame.ToLocal(host.Frame.ToWorld(p))).ToList();
                v = HvacDesigner.TrunkV(local, HvacDesigner.Spacing(local));
                supply.AddRange(local.Select(p => (p, host.SupplyLps / local.Count)));
                returns.AddRange(host.Return.Select(p => (frame.ToLocal(host.Frame.ToWorld(p)), host.ReturnLps / host.Return.Count)));
            }
            else
            {
                var vs = zone.Select(r => frame.ToLocal(Centre(r.Room)).Y).Order().ToList();
                v = vs[vs.Count / 2];
            }

            var zoneCentre = new CadPoint(zone.Average(r => Centre(r.Room).X), zone.Average(r => Centre(r.Room).Y));
            var plant = plants.OrderBy(p => Centre(p).DistanceTo(zoneCentre)).FirstOrDefault();
            var towards = plant is null ? (CadPoint?)null : frame.ToLocal(Centre(plant));
            var mainGap = DuctSizer.Size(zone.Sum(r => r.SupplyLps), s.FrictionPaPerM, s.TrunkVelocityMps, s.DuctHeightMm, maxAspect: s.MaxAspect).WidthMm + FittingMarginMm;
            foreach (var room in zone.Where(r => r != host))
            {
                RoomRuns(room, frame, v, towards, s, shared, mainGap, supply, returns, items, ref sequence);
                servedBy[room.Key] = tag;
            }

            if (host is not null)
            {
                servedBy[host.Key] = tag;
            }

            if (supply.Count == 0)
            {
                continue;
            }

            var zoneSupply = zone.Sum(r => r.SupplyLps);
            var unit = s.Equipment.FirstOrDefault(e => e.CapacityLps >= zone.Sum(r => r.DutyLps)) ?? largest;
            var trunk = DuctSizer.Size(zoneSupply, s.FrictionPaPerM, s.TrunkVelocityMps, s.DuctHeightMm, maxAspect: s.MaxAspect).WidthMm;
            var gap = Math.Clamp((2.5 * trunk) + 600, HvacDesigner.UnitToTrunkMm, 3400);
            var uMin = supply.Min(p => p.P.X);
            CadPoint unitAt;
            CadPoint root;
            double rotation;
            string where;
            if (towards is { } c)
            {
                var dir = v >= c.Y ? 1 : -1;
                if (Math.Abs(v - c.Y) < gap + 300)
                {
                    c = new CadPoint(c.X, v - (dir * (gap + 300)));
                }

                unitAt = c;
                root = new CadPoint(c.X, c.Y + (dir * gap));
                rotation = frame.Degrees + (dir * 90);
                where = $"in plant room {$"{plant!.Number} {plant.Name}".Trim()}";
            }
            else
            {
                unitAt = new CadPoint(uMin - 600 - gap, v);
                root = new CadPoint(uMin - 600, v);
                rotation = frame.Degrees;
                where = "at the end of its main (no room named mechanical, plant, AHU, fan room or HVAC on this level: give it a plant room)";
            }

            var world = frame.ToWorld(unitAt);
            items.Add(BuildItem.Designed(++sequence, BuildElementKind.Equipment, tag, $"Design: zone {tag}", unit.FamilyName, unit.TypeName, null,
                world.X, world.Y, null, null, 0, Math.Round(rotation, 4), null, null));
            HvacDesigner.Chose(tag, unit, zoneSupply, [.. zone.Select(r => (HvacDesigner.RoomKey(levelName, r.Room), 1.0))], zone.Sum(r => r.OutdoorLps));
            Tree(items, ref sequence, $"Design: {tag} supply main", s, s.SupplySystem, frame, root, v, supply, shared.SupplyCentre);
            if (returns.Count > 0)
            {
                Tree(items, ref sequence, $"Design: {tag} return main", s, s.ReturnSystem, frame, root, v, returns, shared.ReturnCentre);
            }

            var outdoor = zone.Sum(r => r.OutdoorLps);
            notes.Add(string.Create(CultureInfo.InvariantCulture,
                $"{tag} ({unit.FamilyName} : {unit.TypeName}) serves {zone.Count} room(s): supply {zoneSupply:0} L/s, outdoor air {outdoor:0} L/s ({100 * outdoor / Math.Max(1, zoneSupply):0}%); main along {(host is null ? "the zone's middle" : $"corridor {host.Label}")}; unit {where}."));
            if (zoneSupply > unit.CapacityLps)
            {
                notes.Add($"{tag}: the zone needs more air than the largest unit loaded; load a larger unit type.");
            }
        }

        return servedBy;
    }

    /// <summary>
    /// The room's own supply and return runs, started from the end of the room that is nearer the main (then nearer the
    /// unit), and the points where the main meets them. A run square to the main is carried out to it, so it meets the
    /// main at a tee; a run along the main that sits closer to it than its fittings need is moved onto its line.
    /// </summary>
    private static void RoomRuns(SharedRoom room, HvacDesigner.Frame frame, double v, CadPoint? unit, HvacDesignSettings s, SharedLevel shared, double mainGap,
        List<(CadPoint P, double Flow)> supply, List<(CadPoint P, double Flow)> returns, List<BuildItem> items, ref int sequence)
    {
        var points = room.Supply;
        var spacing = HvacDesigner.Spacing(points);
        var trunkV = HvacDesigner.TrunkV(points, spacing);
        var minEnd = points.Min(p => p.X) - Math.Min(spacing / 2, 600);
        var maxEnd = points.Max(p => p.X) + Math.Min(spacing / 2, 600);
        var atMin = frame.ToLocal(room.Frame.ToWorld(new CadPoint(minEnd, trunkV)));
        var atMax = frame.ToLocal(room.Frame.ToWorld(new CadPoint(maxEnd, trunkV)));
        var dMin = Math.Abs(atMin.Y - v);
        var dMax = Math.Abs(atMax.Y - v);
        var fromMin = Math.Abs(dMin - dMax) > 100 ? dMin < dMax
            : unit is not { } u || atMin.DistanceTo(u) <= atMax.DistanceTo(u);

        var (start, startV) = Reach(room, frame, v, points, spacing, trunkV, fromMin, room.SupplyLps, s, supply, mainGap);
        HvacDesigner.Fishbone(items, ref sequence, $"Design: {room.Label} supply", s, s.SupplySystem, room.Frame, points, room.SupplyLps / points.Count, startV,
            start, fromMin, shared.SupplyBottom, shared.SupplyCentre);
        supply.Add((frame.ToLocal(room.Frame.ToWorld(new CadPoint(start, startV))), room.SupplyLps));

        if (room.Return.Count == 0)
        {
            return;
        }

        var returnSpacing = HvacDesigner.Spacing(room.Return);
        var returnV = HvacDesigner.TrunkV(room.Return, returnSpacing);
        var (returnStart, returnStartV) = Reach(room, frame, v, room.Return, returnSpacing, returnV, fromMin, room.ReturnLps, s, returns, mainGap);
        HvacDesigner.Fishbone(items, ref sequence, $"Design: {room.Label} return", s, s.ReturnSystem, room.Frame, room.Return, room.ReturnLps / room.Return.Count, returnStartV,
            returnStart, fromMin, shared.SupplyBottom, shared.ReturnCentre);
        returns.Add((frame.ToLocal(room.Frame.ToWorld(new CadPoint(returnStart, returnStartV))), room.ReturnLps));
    }

    /// <summary>
    /// Where a room run starts (along the room) and the line it runs on. Every leg next to a fitting must be longer than
    /// the fitting: an elbow or tee on a duct takes about its width from the corner, so a leg shorter than the width plus
    /// a margin is one Revit cannot build. For the same reason a run's take-off keeps <paramref name="mainGap"/> along the
    /// main from the take-offs already on it (<paramref name="taken"/>), lengthening the run's start where it can.
    /// </summary>
    private static (double StartU, double TrunkV) Reach(SharedRoom room, HvacDesigner.Frame frame, double v, IReadOnlyList<CadPoint> points, double spacing,
        double trunkV, bool fromMin, double flowLps, HvacDesignSettings s, IReadOnlyList<(CadPoint P, double Flow)> taken, double mainGap)
    {
        var (start, line) = Leg(room, frame, v, points, spacing, trunkV, fromMin, flowLps, s);
        bool Clear(double u)
        {
            var x = frame.ToLocal(room.Frame.ToWorld(new CadPoint(u, line))).X;
            return taken.All(t => Math.Abs(t.P.X - x) >= mainGap || Math.Abs(t.P.X - x) < 1);
        }

        // Only a start along the main moves its take-off; step it outward up to about one bay.
        var slope = Math.Abs(frame.ToLocal(room.Frame.ToWorld(new CadPoint(1, line))).Y - frame.ToLocal(room.Frame.ToWorld(new CadPoint(0, line))).Y);
        if (slope < 0.001)
        {
            for (var extra = 0.0; extra <= 3000 && !Clear(start); extra += 100)
            {
                if (Clear(fromMin ? start - extra : start + extra))
                {
                    return (fromMin ? start - extra : start + extra, line);
                }
            }
        }

        return (start, line);
    }

    private static (double StartU, double TrunkV) Leg(SharedRoom room, HvacDesigner.Frame frame, double v, IReadOnlyList<CadPoint> points, double spacing,
        double trunkV, bool fromMin, double flowLps, HvacDesignSettings s)
    {
        var width = DuctSizer.Size(flowLps, s.FrictionPaPerM, s.TrunkVelocityMps, s.DuctHeightMm, maxAspect: s.MaxAspect).WidthMm;
        var leg = width + FittingMarginMm;
        var stub = Math.Max(Math.Min(spacing / 2, 600), leg);
        var first = fromMin ? points.Min(p => p.X) : points.Max(p => p.X);
        var start = fromMin ? first - stub : first + stub;

        // The level's Y along the run: Y(u) = y0 + slope * u.
        var y0 = frame.ToLocal(room.Frame.ToWorld(new CadPoint(0, trunkV))).Y;
        var slope = frame.ToLocal(room.Frame.ToWorld(new CadPoint(1, trunkV))).Y - y0;
        if (Math.Abs(slope) > 0.999)
        {
            // Square to the main: carry the run out to it when the main lies beyond the room's first terminal.
            var meet = (v - y0) / slope;
            if (fromMin ? meet <= first - leg : meet >= first + leg)
            {
                return (meet, trunkV);
            }
        }
        else if (Math.Abs(slope) < 0.001)
        {
            // Along the main: a jog to it shorter than its fittings cannot be built, so the run moves away from the
            // main until the jog is long enough, as long as it stays among the room's terminals.
            var offset = y0 - v;
            var side = frame.ToLocal(room.Frame.ToWorld(new CadPoint(0, trunkV + 1))).Y - y0;
            if (Math.Abs(offset) > 1 && Math.Abs(offset) < leg)
            {
                var moved = trunkV + (Math.Sign(offset) * (leg - Math.Abs(offset)) / side);
                if (moved >= points.Min(p => p.Y) && moved <= points.Max(p => p.Y))
                {
                    return (start, moved);
                }
            }
        }

        return (start, trunkV);
    }

    /// <summary>
    /// A main: a lead from <paramref name="root"/> (next to the unit) square to the line <paramref name="v"/>, the main
    /// along that line over every point, and a branch square from it to each point off the line. Each piece carries the
    /// air of the points beyond it, found by walking the pieces out from the root.
    /// </summary>
    internal static void Tree(List<BuildItem> items, ref int sequence, string source, HvacDesignSettings s, string system, HvacDesigner.Frame frame,
        CadPoint root, double v, IReadOnlyList<(CadPoint P, double Flow)> points, double centreMm, string? tag = null, bool allMains = false)
    {
        var segments = new List<(CadPoint A, CadPoint B)>();
        var lo = Math.Min(points.Min(p => p.P.X), root.X);
        var hi = Math.Max(points.Max(p => p.P.X), root.X);
        if (Math.Abs(root.Y - v) > 1)
        {
            segments.Add((root, new CadPoint(root.X, v)));
        }

        if (hi - lo > 1)
        {
            segments.Add((new CadPoint(lo, v), new CadPoint(hi, v)));
        }

        var mains = segments.ToList();
        foreach (var column in points.Where(p => Math.Abs(p.P.Y - v) > 1).GroupBy(p => (Up: p.P.Y > v, U: Math.Round(p.P.X / HvacDesigner.ColumnToleranceMm))))
        {
            var far = column.MaxBy(p => Math.Abs(p.P.Y - v));
            segments.Add((new CadPoint(far.P.X, v), far.P));
        }

        // Points on the main itself cut it there, so the room run that ends there meets a joint.
        // The root cuts it too, when it stands part way along (a riser between the points it feeds).
        var cuts = points.Where(p => Math.Abs(p.P.Y - v) <= 1).Select(p => (p.P, p.P)).Append((root, root));
        var pieces = BuildPlanner.Split([.. segments, .. cuts]).Where(x => x.A.DistanceTo(x.B) >= BuildPlanner.MinimumDuctMm).ToList();
        if (pieces.Count == 0)
        {
            return;
        }

        // Nodes within 2 mm are one; air flows out from the root.
        var nodes = new List<CadPoint>();
        int Node(CadPoint p)
        {
            var i = nodes.FindIndex(n => n.DistanceTo(p) <= 2);
            if (i >= 0)
            {
                return i;
            }

            nodes.Add(p);
            return nodes.Count - 1;
        }

        var ends = pieces.Select(x => (A: Node(x.A), B: Node(x.B))).ToList();
        var demand = new double[nodes.Count];
        foreach (var (p, flow) in points)
        {
            demand[Enumerable.Range(0, nodes.Count).MinBy(i => nodes[i].DistanceTo(p))] += flow;
        }

        var start = Enumerable.Range(0, nodes.Count).MinBy(i => nodes[i].DistanceTo(root));
        var parentPiece = new int?[nodes.Count];
        var seen = new bool[nodes.Count];
        var order = new List<int> { start };
        seen[start] = true;
        for (var k = 0; k < order.Count; k++)
        {
            var at = order[k];
            for (var e = 0; e < ends.Count; e++)
            {
                var other = ends[e].A == at ? ends[e].B : ends[e].B == at ? ends[e].A : -1;
                if (other >= 0 && !seen[other])
                {
                    seen[other] = true;
                    parentPiece[other] = e;
                    order.Add(other);
                }
            }
        }

        var beyond = demand.ToArray();
        for (var k = order.Count - 1; k > 0; k--)
        {
            var node = order[k];
            var e = parentPiece[node]!.Value;
            beyond[ends[e].A == node ? ends[e].B : ends[e].A] += beyond[node];
        }

        var smallest = points.Min(p => p.Flow);
        for (var e = 0; e < pieces.Count; e++)
        {
            var child = parentPiece[ends[e].A] == e ? ends[e].A : parentPiece[ends[e].B] == e ? ends[e].B : -1;
            var flow = child >= 0 ? beyond[child] : smallest;
            var (a, b) = pieces[e];
            var main = allMains || mains.Any(m => HvacDesigner.OnSegment(m.A, m.B, a) && HvacDesigner.OnSegment(m.A, m.B, b));
            var size = DuctSizer.Size(Math.Max(flow, smallest), s.FrictionPaPerM, main ? s.TrunkVelocityMps : s.BranchVelocityMps, s.DuctHeightMm, maxAspect: s.MaxAspect);
            HvacDesigner.Sized(source, Math.Max(flow, smallest), size, main);
            var wa = frame.ToWorld(a);
            var wb = frame.ToWorld(b);
            items.Add(BuildItem.Designed(++sequence, BuildElementKind.Duct, tag, source, null, s.DuctTypeName, system,
                wa.X, wa.Y, wb.X, wb.Y, centreMm, 0, size.WidthMm, size.HeightMm));
        }
    }

    private static CadPoint Centre(CatalogRoom room) => new(room.Outline.Average(p => p.X), room.Outline.Average(p => p.Y));
}
