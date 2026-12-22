using System.Globalization;

using Corefinity.Application.HvacBuild;
using Corefinity.Contracts.Cad;
using Corefinity.Contracts.Revit;
using Corefinity.Domain.HvacBuild;

namespace Corefinity.Application.HvacDesign;

/// <summary>
/// Shafts and risers (D-035). A building of more than one served level gets one riser stack: an outdoor air riser
/// from a fresh air handling unit (FAHU) on the roof down to every level's units, and an exhaust riser from every
/// level's exhaust ducts up to an exhaust fan on the roof. The stack stands in a room named as a shaft or riser when
/// the model has one (the same place on every level), else beside the building's core. Each storey's riser piece is
/// sized by equal friction for the air of every level it serves; on each level a branch runs from the riser to the
/// units (outdoor air, the layer above exhaust) and a main collects the exhaust ducts (at their height).
/// </summary>
internal static class Risers
{
    /// <summary>Space between the two risers in the shaft, mm.</summary>
    private const double RiserGapMm = 150;

    /// <summary>Clearance from the core to the shaft when no shaft is drawn, mm.</summary>
    private const double CoreClearanceMm = 600;

    /// <summary>Height a riser rises above the roof to its unit, mm.</summary>
    private const double AboveRoofMm = 500;

    /// <summary>Where the roof unit stands from its riser, mm.</summary>
    private const double RoofUnitOffsetMm = 2500;

    /// <summary>
    /// Mark of the outdoor air ducts and riser. The add-in leaves ducts with this mark out when it connects units to
    /// their supply and return, because the units' families carry no outdoor air connector: the branch ends at the unit.
    /// </summary>
    internal const string OutdoorAirMark = "OA";

    private static readonly string[] ShaftWords = ["SHAFT", "RISER", "DUCT"];
    private static readonly string[] CoreWords = ["STAIR", "ELEV", "LIFT", "CORE"];

    /// <summary>One level of the design while it is being made.</summary>
    internal sealed class LevelWork(string levelName, double elevationMm, CatalogLevelSpan span, double ductHeightMm, List<BuildItem> items, List<string> notes,
        int sequence, List<CatalogRoom> rooms)
    {
        public string LevelName { get; } = levelName;

        public double ElevationMm { get; } = elevationMm;

        public CatalogLevelSpan Span { get; } = span;

        public double DuctHeightMm { get; } = ductHeightMm;

        public List<BuildItem> Items { get; } = items;

        public List<string> Notes { get; } = notes;

        public int Sequence { get; set; } = sequence;

        public List<CatalogRoom> Rooms { get; } = rooms;
    }

    /// <summary>Risers are made when served rooms sit on more than one level.</summary>
    public static bool Wanted(IReadOnlyList<CatalogRoom> rooms, HvacDesignSettings s) =>
        rooms.Where(r => DesignRules.Classify(r.Name, s.RoomTypes).Served).Select(r => Math.Round(r.LevelElevationMm / 10)).Distinct().Count() > 1;

    public static void Plan(List<LevelWork> works, HvacDesignSettings s, List<string> notes)
    {
        var ordered = works.OrderBy(w => w.ElevationMm).ToList();
        var outdoor = ordered.Select(w => Units(w).Sum(u => u.OutdoorLps)).ToList();
        var exhaust = ordered.Select(w => HvacDesigner.ExhaustEnds.Where(e => e.Level == w.LevelName).Sum(e => e.FlowLps)).ToList();
        if (outdoor.Sum() <= 0 && exhaust.Sum() <= 0)
        {
            return;
        }

        var (at, where) = Place(ordered, s);
        var frame = Axis(ordered, s);
        // A riser stands in a shaft, not a ceiling void: its depth is limited by the shaft, so let it grow to 1000 mm.
        var depth = Math.Max(s.DuctHeightMm, 1000);
        var oaSize = Size(outdoor.Sum(), s, depth);
        var exSize = Size(exhaust.Sum(), s, depth);
        var local = frame.ToLocal(at);
        var oaAt = frame.ToWorld(local);
        var exAt = frame.ToWorld(new CadPoint(local.X + (oaSize.WidthMm / 2) + RiserGapMm + (exSize.WidthMm / 2), local.Y));

        var oaCentres = ordered.Select(w => OutdoorCentre(w, s)).ToList();
        var exCentres = ordered.Select((w, i) => ExhaustCentre(w, s, oaCentres[i])).ToList();
        var top = ordered[^1];
        var roof = (top.Span.NextLevelMm ?? (top.Span.ElevationMm + top.Span.CeilingMm + 1500)) - top.ElevationMm;

        if (outdoor.Sum() > 0)
        {
            Stack(ordered, s, "Outdoor air riser", s.SupplySystem, oaAt, oaCentres, outdoor, roof, depth, OutdoorAirMark);
            for (var i = 0; i < ordered.Count; i++)
            {
                var units = Units(ordered[i]).Where(u => u.OutdoorLps > 0).ToList();
                if (units.Count > 0)
                {
                    Branch(ordered[i], s, frame, $"Design: {ordered[i].LevelName} outdoor air from the riser", s.SupplySystem, oaAt,
                        [.. units.Select(u => (u.At, u.OutdoorLps))], oaCentres[i], OutdoorAirMark);
                }
            }

            // As many units of the largest loaded type as the outdoor air needs, side by side on the roof.
            var fahuAir = outdoor.Sum();
            var count = Math.Max(1, (int)Math.Ceiling(fahuAir / s.Equipment[^1].CapacityLps));
            var each = fahuAir / count;
            var fahu = s.Equipment.FirstOrDefault(e => e.CapacityLps >= each) ?? s.Equipment[^1];
            for (var n = 0; n < count; n++)
            {
                var tag = string.Create(CultureInfo.InvariantCulture, $"FAHU-{n + 1}");
                var fahuAt = frame.ToWorld(new CadPoint(local.X - (oaSize.WidthMm / 2) - (RoofUnitOffsetMm * (n + 1)), local.Y));
                top.Items.Add(BuildItem.Designed(++top.Sequence, BuildElementKind.Equipment, tag, "Design: roof fresh air unit", fahu.FamilyName, fahu.TypeName, null,
                    fahuAt.X, fahuAt.Y, null, null, roof, frame.Degrees, null, null));
                HvacDesigner.Chose(tag, fahu, each, []);
            }

            notes.Add(string.Create(CultureInfo.InvariantCulture,
                $"{(count == 1 ? "FAHU-1" : $"FAHU-1 to FAHU-{count}")} ({fahu.FamilyName} : {fahu.TypeName}) on the roof treat{(count == 1 ? "s" : string.Empty)} {fahuAir:0} L/s of outdoor air and feed every level's units through the outdoor air riser {where}."));
        }

        if (exhaust.Sum() > 0)
        {
            Stack(ordered, s, "Exhaust riser", s.ExhaustSystem, exAt, exCentres, exhaust, roof, depth);
            for (var i = 0; i < ordered.Count; i++)
            {
                var ends = HvacDesigner.ExhaustEnds.Where(e => e.Level == ordered[i].LevelName).ToList();
                if (ends.Count > 0)
                {
                    Branch(ordered[i], s, frame, $"Design: {ordered[i].LevelName} exhaust to the riser", s.ExhaustSystem, exAt,
                        [.. ends.Select(e => (e.At, e.FlowLps))], exCentres[i]);
                }
            }

            if (s.ExhaustFan is { } fan)
            {
                top.Items.Add(BuildItem.Designed(++top.Sequence, BuildElementKind.Equipment, "EF-1", "Design: roof exhaust fan", fan.FamilyName, fan.TypeName, null,
                    exAt.X, exAt.Y, null, null, roof + AboveRoofMm, frame.Degrees, null, null));
                notes.Add(string.Create(CultureInfo.InvariantCulture, $"EF-1 ({fan.FamilyName} : {fan.TypeName}) on the roof draws {exhaust.Sum():0} L/s up the exhaust riser {where}."));
            }
            else
            {
                notes.Add(string.Create(CultureInfo.InvariantCulture, $"The exhaust riser {where} carries {exhaust.Sum():0} L/s to the roof, where it ends open: load an exhaust fan family to put one on it."));
            }
        }
    }

    /// <summary>One riser piece per storey, from its level's branch up to the next level's, and from the top level to the roof.</summary>
    private static void Stack(List<LevelWork> ordered, HvacDesignSettings s, string name, string system, CadPoint at, List<double> centres,
        List<double> flows, double roof, double depth, string? tag = null)
    {
        var lowest = Enumerable.Range(0, flows.Count).First(i => flows[i] > 0);
        for (var i = lowest; i < ordered.Count; i++)
        {
            var w = ordered[i];
            var flow = flows.Take(i + 1).Sum();
            var size = Size(flow, s, depth);
            var topOffset = i + 1 < ordered.Count ? ordered[i + 1].ElevationMm - w.ElevationMm + centres[i + 1] : roof + AboveRoofMm;
            var source = $"Design: {name} {w.LevelName}";
            HvacDesigner.Sized(source, flow, size, true);
            w.Items.Add(BuildItem.Designed(++w.Sequence, BuildElementKind.Duct, tag, source, null, s.DuctTypeName, system,
                at.X, at.Y, at.X, at.Y, centres[i], 0, size.WidthMm, size.HeightMm, topOffset));
        }
    }

    /// <summary>A main from the riser along the level's axis with a branch to each point, every piece sized for its air.</summary>
    private static void Branch(LevelWork w, HvacDesignSettings s, HvacDesigner.Frame frame, string source, string system, CadPoint riser,
        IReadOnlyList<(CadPoint At, double Flow)> points, double centre, string? tag = null)
    {
        var root = frame.ToLocal(riser);
        var targets = points.Select(p => (frame.ToLocal(p.At), p.Flow)).Where(p => p.Item1.DistanceTo(root) >= BuildPlanner.MinimumDuctMm).ToList();
        if (targets.Count == 0)
        {
            return;
        }

        var sequence = w.Sequence;
        var level = w.Items.Count;
        var levelSettings = s with { DuctHeightMm = w.DuctHeightMm };
        var previous = HvacDesigner.CurrentLevel;
        HvacDesigner.CurrentLevel = w.LevelName;
        // Every piece between the riser and a level's ducts carries a whole system's air: size them all as mains.
        Zoning.Tree(w.Items, ref sequence, source, levelSettings, system, frame, root, root.Y, targets, centre, tag, allMains: true);
        HvacDesigner.CurrentLevel = previous;
        w.Sequence = sequence;
        if (w.Items.Count == level)
        {
            w.Notes.Add($"{source}: nothing to route.");
        }
    }

    private static List<(CadPoint At, double OutdoorLps)> Units(LevelWork w) =>
        [.. HvacDesigner.UnitsOn(w.LevelName).Join(
            w.Items.Where(i => i.Kind == BuildElementKind.Equipment && i.Tag is not null), u => u.Tag, i => i.Tag, (u, i) => (new CadPoint(i.X, i.Y), u.OutdoorLps))];

    /// <summary>The outdoor air layer: above supply and return (or exhaust).</summary>
    private static double OutdoorCentre(LevelWork w, HvacDesignSettings s) =>
        HvacDesigner.SharedBottom(w.Rooms, s with { DuctHeightMm = w.DuctHeightMm }) + (2 * (w.DuctHeightMm + 100)) + (w.DuctHeightMm / 2);

    /// <summary>The exhaust main sits at the height of the level's exhaust ducts (the most common one), else under the outdoor air.</summary>
    private static double ExhaustCentre(LevelWork w, HvacDesignSettings s, double outdoorCentre)
    {
        var heights = HvacDesigner.ExhaustEnds.Where(e => e.Level == w.LevelName)
            .Select(e => w.Items.Where(i => i.Kind == BuildElementKind.Duct && i.SystemTypeName == s.ExhaustSystem && i.X2 is not null
                    && (Near(i.X, i.Y, e.At) || Near(i.X2!.Value, i.Y2!.Value, e.At)))
                .Select(i => (double?)i.OffsetMm).FirstOrDefault())
            .Where(o => o is not null).Select(o => o!.Value).ToList();
        return heights.Count > 0
            ? heights.GroupBy(h => h).OrderByDescending(g => g.Count()).First().Key
            : outdoorCentre - (w.DuctHeightMm + 100);
    }

    private static bool Near(double x, double y, CadPoint p) => Math.Abs(x - p.X) + Math.Abs(y - p.Y) < 2;

    private static DuctSize Size(double flow, HvacDesignSettings s, double depth) =>
        DuctSizer.Size(Math.Max(flow, 1), s.FrictionPaPerM, s.TrunkVelocityMps, depth, maxAspect: 2);

    /// <summary>The riser stack's place: a shaft room on the most levels, else beside the core nearest the building's middle.</summary>
    private static (CadPoint At, string Where) Place(List<LevelWork> ordered, HvacDesignSettings s)
    {
        var all = ordered.SelectMany(w => w.Rooms).ToList();
        static string Upper(CatalogRoom r) => (r.Name ?? string.Empty).ToUpperInvariant();
        var shaft = all.Where(r => ShaftWords.Any(w => Upper(r).Contains(w, StringComparison.Ordinal)) && !Upper(r).Contains("PRODUCT", StringComparison.Ordinal))
            .GroupBy(r => (Math.Round(Centre(r).X / 500), Math.Round(Centre(r).Y / 500)))
            .OrderByDescending(g => g.Count()).FirstOrDefault();
        if (shaft is not null)
        {
            var room = shaft.First();
            return (Centre(room), $"in shaft {$"{room.Number} {room.Name}".Trim()}");
        }

        var served = all.Where(r => DesignRules.Classify(r.Name, s.RoomTypes).Served).ToList();
        var middle = new CadPoint(served.Average(r => Centre(r).X), served.Average(r => Centre(r).Y));
        var core = all.Where(r => CoreWords.Any(w => Upper(r).Contains(w, StringComparison.Ordinal)))
            .OrderBy(r => Centre(r).DistanceTo(middle)).FirstOrDefault();
        if (core is null)
        {
            return (middle, "at the middle of the served rooms (the model has no shaft, stair or lift room: give the riser a shaft)");
        }

        // Just outside the core's box, on the side that faces the middle of the building.
        var minX = core.Outline.Min(p => p.X);
        var maxX = core.Outline.Max(p => p.X);
        var minY = core.Outline.Min(p => p.Y);
        var maxY = core.Outline.Max(p => p.Y);
        var c = Centre(core);
        var dx = middle.X - c.X;
        var dy = middle.Y - c.Y;
        var point = Math.Abs(dx) >= Math.Abs(dy)
            ? new CadPoint(dx >= 0 ? maxX + CoreClearanceMm : minX - CoreClearanceMm, c.Y)
            : new CadPoint(c.X, dy >= 0 ? maxY + CoreClearanceMm : minY - CoreClearanceMm);
        return (point, $"beside {$"{core.Number} {core.Name}".Trim()} (no room named shaft or riser in the model: the architect must give the risers a shaft here)");
    }

    /// <summary>The axis the risers' branches follow: the corridor, else the largest served room, of the lowest level.</summary>
    private static HvacDesigner.Frame Axis(List<LevelWork> ordered, HvacDesignSettings s)
    {
        var rooms = ordered.SelectMany(w => w.Rooms).Where(r => DesignRules.Classify(r.Name, s.RoomTypes).Served).ToList();
        var axis = rooms.OrderByDescending(r => (r.Name ?? string.Empty).Contains("corridor", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
            .ThenByDescending(r => r.AreaM2).First();
        return HvacDesigner.Frame.Of(axis.Outline);
    }

    private static CadPoint Centre(CatalogRoom room) => new(room.Outline.Average(p => p.X), room.Outline.Average(p => p.Y));
}
