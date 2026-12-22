using System.Globalization;

using Corefinity.Application.HvacBuild;
using Corefinity.Contracts.Cad;
using Corefinity.Contracts.Revit;
using Corefinity.Domain.HvacBuild;

namespace Corefinity.Application.HvacDesign;

/// <summary>What the designer decided for one room.</summary>
public sealed record RoomDesign(
    string LevelName,
    string Number,
    string Name,
    string RoomType,
    double AreaM2,
    double OutdoorAirLps,
    double SupplyLps,
    double ExhaustLps,
    int SupplyTerminals,
    int ReturnTerminals,
    int ExhaustTerminals,
    int Units,
    string Note,
    double? SensibleLoadW = null,
    double? CoilLoadKw = null,
    int? PeakHour = null,
    RoomLoad? Load = null,
    string? ServedBy = null);

/// <summary>The build items for one level. <see cref="ElevationMm"/> lets Revit create the level when missing.</summary>
public sealed record LevelDesign(string LevelName, double ElevationMm, IReadOnlyList<BuildItem> Items, IReadOnlyList<string> Notes);

public sealed record HvacDesignResult(IReadOnlyList<RoomDesign> Rooms, IReadOnlyList<LevelDesign> Levels, IReadOnlyList<string> Notes)
{
    /// <summary>The design checked against the standards it follows (see <see cref="DesignAudit"/>).</summary>
    public IReadOnlyList<DesignCheck> Checks { get; init; } = [];
}

/// <summary>
/// Designs supply, return and exhaust air for every room of a building from its outline, ceiling height and type
/// (D-031). Deterministic and explainable, one zone per room:
/// 1. airflow: ASHRAE 62.1 outdoor air; supply the larger of that and the air that removes the room's sensible
///    cooling load (Radiant Time Series, when the design basis is complete and Revit reported the room's exterior
///    walls), otherwise the space type's supply rate per m²;
/// 2. terminals on a grid aligned with the room, as many as the airflow needs and the spacing limits allow;
/// 3. an air handling unit in the room, the smallest type that handles the room's supply air (more if one is not enough);
/// 4. ducts above the ceiling as a fishbone: a trunk from the unit between the terminal rows, a branch along each
///    column of terminals, every piece sized from the air it carries.
/// The Revit add-in then places everything, joins the ducts with fittings and connects terminals and units.
/// </summary>
public static class HvacDesigner
{
    private const double LevelMatchToleranceMm = 100;

    // What the design sized and chose, kept while Design runs (it is synchronous) for the audit.
    [ThreadStatic]
    private static List<SizedDuct>? t_ducts;

    [ThreadStatic]
    private static List<ChosenUnit>? t_units;

    [ThreadStatic]
    private static string? t_level;

    internal static void Sized(string source, double flowLps, DuctSize size, bool trunk) =>
        t_ducts?.Add(new SizedDuct(t_level ?? string.Empty, source, flowLps, size, trunk));

    internal static void Chose(string tag, EquipmentChoice unit, double servedLps, IReadOnlyList<(string Key, double Share)> rooms, double outdoorLps = 0) =>
        t_units?.Add(new ChosenUnit(t_level ?? string.Empty, tag, unit.TypeName, unit.CapacityLps, servedLps, rooms, outdoorLps));

    internal static string? CurrentLevel
    {
        get => t_level;
        set => t_level = value;
    }

    internal static IEnumerable<ChosenUnit> UnitsOn(string levelName) => (t_units ?? []).Where(u => u.LevelName == levelName);

    [ThreadStatic]
    private static List<(string Level, CadPoint At, double FlowLps)>? t_exhaustEnds;

    /// <summary>Where a room's exhaust duct ends open (world, mm) and the air it carries, for the exhaust riser.</summary>
    internal static IReadOnlyList<(string Level, CadPoint At, double FlowLps)> ExhaustEnds => t_exhaustEnds ?? [];

    internal static string RoomKey(string levelName, CatalogRoom room) => levelName + "\n" + room.Number + "\n" + room.Name;
    internal const double ColumnToleranceMm = 100;
    internal const double UnitToTrunkMm = 1200;

    /// <summary>Supplied rooms smaller than this get no unit of their own.</summary>

    /// <summary>Clear space kept between a unit and the room's wall.</summary>
    private const double UnitClearanceMm = 1200;

    /// <summary>Levels this close to a busier level are the same storey (stair landings, finish-level offsets).</summary>
    internal const double SameStoreyMm = 250;

    /// <summary>
    /// Puts rooms on levels within <see cref="SameStoreyMm"/> of a level with more rooms onto that level, so a storey
    /// modelled on several levels (a stair core on its own level 20 mm up, say) is designed as one: its corridor shares
    /// the storey's unit and mains. Heights and ceilings are kept in place by measuring them from the new level.
    /// </summary>
    internal static IReadOnlyList<CatalogRoom> Storeys(IReadOnlyList<CatalogRoom> rooms, List<string> notes)
    {
        var levels = rooms.GroupBy(r => (r.LevelName, r.LevelElevationMm)).Select(g => (g.Key.LevelName, Elevation: g.Key.LevelElevationMm, Count: g.Count()))
            .OrderByDescending(l => l.Count).ThenBy(l => l.Elevation).ToList();
        var host = new Dictionary<(string, double), (string LevelName, double Elevation)>();
        var hosts = new List<(string LevelName, double Elevation)>();
        foreach (var level in levels)
        {
            var near = hosts.Where(h => Math.Abs(h.Elevation - level.Elevation) <= SameStoreyMm).OrderBy(h => Math.Abs(h.Elevation - level.Elevation)).ToList();
            if (near.Count > 0)
            {
                host[(level.LevelName, level.Elevation)] = near[0];
            }
            else
            {
                hosts.Add((level.LevelName, level.Elevation));
            }
        }

        foreach (var merged in host.GroupBy(h => h.Value.LevelName))
        {
            notes.Add(string.Create(CultureInfo.InvariantCulture,
                $"{string.Join(", ", merged.Select(m => m.Key.Item1))} designed with {merged.Key} as one storey (within {SameStoreyMm:0} mm of it)."));
        }

        return [.. rooms.Select(r =>
        {
            if (!host.TryGetValue((r.LevelName, r.LevelElevationMm), out var h))
            {
                return r;
            }

            var up = r.LevelElevationMm - h.Elevation;
            return r with { LevelName = h.LevelName, LevelElevationMm = h.Elevation, HeightMm = r.HeightMm + up, CeilingMm = r.CeilingMm + up };
        })];
    }

    /// <summary>Height from the ceiling to the bottom of the lowest duct: room for the elbow that drops to each terminal.</summary>
    internal const double TerminalDropMm = 350;

    public static HvacDesignResult Design(IReadOnlyList<CatalogRoom> rooms, IReadOnlyList<CatalogLevel> hostLevels, HvacDesignSettings settings,
        IReadOnlyList<CatalogBeam>? beams = null)
    {
        ArgumentNullException.ThrowIfNull(rooms);
        ArgumentNullException.ThrowIfNull(hostLevels);
        ArgumentNullException.ThrowIfNull(settings);
        var roomDesigns = new List<RoomDesign>();
        var levels = new List<LevelDesign>();
        var notes = new List<string>();
        rooms = Storeys(rooms, notes);
        var context = LoadContext.For(rooms, settings);
        t_ducts = [];
        t_units = [];
        t_exhaustEnds = [];
        var risers = Risers.Wanted(rooms, settings);
        var spans = new List<CatalogLevelSpan>();
        var works = new List<Risers.LevelWork>();
        var groups = rooms.GroupBy(r => Math.Round(r.LevelElevationMm / 10) * 10).OrderBy(g => g.Key).ToList();
        for (var gi = 0; gi < groups.Count; gi++)
        {
            var group = groups[gi];
            var (levelName, elevation) = HostLevel(group.First(), hostLevels);
            t_level = levelName;
            // The floor above as Revit reports it: the lowest room height on the level (split levels make the next
            // level's elevation no guide).
            var heights = group.Where(r => r.HeightMm > CeilingOf(r, settings)).Select(r => r.HeightMm).ToList();
            var span = new CatalogLevelSpan(levelName, group.First().LevelElevationMm, group.Max(r => CeilingOf(r, settings)),
                heights.Count > 0 ? group.First().LevelElevationMm + heights.Min() : null);
            var levelSettings = PhysicalFit.Fit(group.ToList(), ref span, beams ?? [], settings, out var fitNote);
            spans.Add(span);
            var items = new List<BuildItem>();
            var levelNotes = new List<string>();
            if (fitNote is not null)
            {
                levelNotes.Add(fitNote);
            }
            var sequence = 0;
            var levelRooms = group.OrderBy(r => r.Number, StringComparer.Ordinal).ThenBy(r => r.Name, StringComparer.Ordinal).ToList();
            var shared = levelSettings.Zoned ? new SharedLevel(SharedBottom(levelRooms, levelSettings), levelSettings.DuctHeightMm) : null;
            var first = roomDesigns.Count;
            foreach (var room in levelRooms)
            {
                roomDesigns.Add(DesignRoom(room, levelName, levelSettings, context, items, levelNotes, ref sequence, shared));
            }

            if (shared is { Rooms.Count: > 0 })
            {
                var servedBy = Zoning.Plan(levelName, levelRooms, shared, levelSettings, items, levelNotes, ref sequence);
                for (var i = first; i < roomDesigns.Count; i++)
                {
                    if (servedBy.TryGetValue(roomDesigns[i].Number + "\n" + roomDesigns[i].Name, out var tag))
                    {
                        roomDesigns[i] = roomDesigns[i] with { ServedBy = tag, Note = string.IsNullOrEmpty(roomDesigns[i].Note) ? $"served by {tag}" : $"served by {tag}; {roomDesigns[i].Note}" };
                    }
                }
            }

            works.Add(new Risers.LevelWork(levelName, elevation, span, levelSettings.DuctHeightMm, items, levelNotes, sequence, group.ToList()));
        }

        if (risers)
        {
            Risers.Plan(works, settings, notes);
        }

        levels.AddRange(works.Where(w => w.Items.Count > 0).Select(w => new LevelDesign(w.LevelName, w.ElevationMm, w.Items, w.Notes)));

        var served = roomDesigns.Count(r => r.SupplyTerminals + r.ExhaustTerminals > 0);
        var units = levels.Sum(l => l.Items.Count(i => i.Kind == BuildElementKind.Equipment));
        notes.Add(string.Create(CultureInfo.InvariantCulture,
            $"{rooms.Count} room(s) on {levels.Count} level(s); {served} served by {units} unit(s){(settings.Zoned ? " (zoned: rooms share a unit unless their space type has its own)" : " (a unit per room)")}. Outdoor air {roomDesigns.Sum(r => r.OutdoorAirLps):0} L/s, supply {roomDesigns.Sum(r => r.SupplyLps):0} L/s, exhaust {roomDesigns.Sum(r => r.ExhaustLps):0} L/s."));
        var loaded = roomDesigns.Where(r => r.CoilLoadKw is not null).ToList();
        notes.Add(loaded.Count > 0
            ? string.Create(CultureInfo.InvariantCulture, $"Cooling by RTS for {loaded.Count} room(s): room sensible {loaded.Sum(r => r.SensibleLoadW!.Value) / 1000:0.0} kW, coil {loaded.Sum(r => r.CoilLoadKw!.Value):0.0} kW ({loaded.Sum(r => r.CoilLoadKw!.Value) / 3.517:0.0} TR).{context.Note}")
            : $"Cooling loads not calculated: {context.Reason} Supply air is the space type's rate per m².");
        var checks = DesignAudit.Run(roomDesigns, levels, spans, settings, t_ducts, t_units, beams ?? []);
        t_ducts = null;
        t_units = null;
        t_level = null;
        t_exhaustEnds = null;
        var failed = checks.Count(c => c.Outcome == CheckOutcome.Fail);
        notes.Add($"Standards check: {checks.Count(c => c.Outcome == CheckOutcome.Pass)} passed, {failed} failed, {checks.Count(c => c.Outcome == CheckOutcome.NotChecked)} not checked (see the check list).");
        return new HvacDesignResult(roomDesigns, levels, notes) { Checks = checks };
    }

    private static (string Name, double Elevation) HostLevel(CatalogRoom room, IReadOnlyList<CatalogLevel> hostLevels)
    {
        var match = hostLevels.Where(l => Math.Abs(l.ElevationMm - room.LevelElevationMm) <= LevelMatchToleranceMm)
            .OrderBy(l => Math.Abs(l.ElevationMm - room.LevelElevationMm)).FirstOrDefault();
        if (match is not null)
        {
            return (match.Name, match.ElevationMm);
        }

        var name = hostLevels.Any(l => string.Equals(l.Name, room.LevelName, StringComparison.Ordinal)) ? $"{room.LevelName} (linked)" : room.LevelName;
        return (name, room.LevelElevationMm);
    }

    /// <summary>The ceiling a room's terminals sit in: the room's own, else the basis default within the room's height.</summary>
    internal static double CeilingOf(CatalogRoom room, HvacDesignSettings s) =>
        room.CeilingMm is > 1800 and var c ? c : Math.Min(s.DefaultCeilingMm, Math.Max(2100, room.HeightMm - 600));

    /// <summary>Bottom of the shared supply ducts on a level: above the highest ceiling of the rooms that may share a unit.</summary>
    internal static double SharedBottom(IReadOnlyList<CatalogRoom> rooms, HvacDesignSettings s) =>
        rooms.Where(r => DesignRules.Classify(r.Name, s.RoomTypes) is { Served: true, OwnUnit: false })
            .Select(r => CeilingOf(r, s)).DefaultIfEmpty(s.DefaultCeilingMm).Max() + TerminalDropMm;

    private static RoomDesign DesignRoom(CatalogRoom room, string levelName, HvacDesignSettings s, LoadContext context, List<BuildItem> items, List<string> notes, ref int sequence, SharedLevel? shared)
    {
        var rule = DesignRules.Classify(room.Name, s.RoomTypes);
        var label = $"{room.Number} {room.Name}".Trim();
        RoomLoad? load = null;
        RoomDesign Result(double oa, double supply, double exhaust, int st, int rt, int et, int units, string note) =>
            new(levelName, room.Number, room.Name, rule.Name, room.AreaM2, Math.Round(oa, 0), Math.Round(supply, 0), Math.Round(exhaust, 0), st, rt, et, units, note,
                load?.SensibleW, load is null ? null : Math.Round(load.CoilW / 1000, 2), load?.PeakHour, load);
        if (!rule.Served)
        {
            return Result(0, 0, 0, 0, 0, 0, 0, "Not served.");
        }

        if (shared is null && rule.ExhaustLpsM2 <= 0 && room.AreaM2 < s.MinUnitRoomM2)
        {
            return Result(0, 0, 0, 0, 0, 0, 0, string.Create(CultureInfo.InvariantCulture, $"Smaller than {s.MinUnitRoomM2} m²: no unit of its own; serve it from a neighbouring room or by transfer air."));
        }

        var people = rule.OccupantsPer100M2 * room.AreaM2 / 100;
        var outdoor = (rule.PeopleRateLps * people) + (rule.AreaRateLpsM2 * room.AreaM2);
        var supplyAir = Math.Max(outdoor, rule.CoolingSupplyLpsM2 * room.AreaM2);
        if (rule.CoolingSupplyLpsM2 > 0 && context.Load(room, people, outdoor, rule) is { } calculated)
        {
            load = calculated;
            var basis = s.Basis!;
            supplyAir = Math.Max(outdoor, load.SupplyLps(basis.Indoor.CoolingC, (basis.Loads ?? LoadBasis.Default).SupplyAirC));
        }
        var exhaustAir = rule.ExhaustLpsM2 * room.AreaM2;
        var ceiling = CeilingOf(room, s);
        var frame = Frame.Of(room.Outline);
        var outline = room.Outline.Select(frame.ToLocal).ToList();
        var noteParts = new List<string>();
        if (room.CeilingMm is null)
        {
            noteParts.Add(string.Create(CultureInfo.InvariantCulture, $"no ceiling found, {ceiling:0} mm assumed"));
        }

        // Supply terminals and the units that feed them.
        // The unit stands on the trunk's line behind its start, so keep that end of the room free of terminals: the gap
        // gives the unit's connection room for its elbows (1.25 duct sizes each) and a stub.
        var largest = s.Equipment[^1];

        // A unit must carry both the room's air and its coil load; its duty in supply air is the larger of the two.
        var duty = Math.Max(supplyAir, load is null ? 0 : load.CoilW / 1000 / DesignAudit.KwPerTon * DesignAudit.LpsPerTon);
        if (shared is not null && !rule.OwnUnit && supplyAir > 0 && duty <= largest.CapacityLps)
        {
            // Zoned: terminals and the room's own runs; the zone's unit and main ducts come after every room of the level.
            List<CadPoint> points = [.. Grid(outline, supplyAir / s.Supply.CapacityLps, s)];
            var sharedReturns = new List<CadPoint>();
            if (points.Count > 0)
            {
                foreach (var p in points)
                {
                    AddTerminal(items, ref sequence, s.Supply, label, frame, p, ceiling);
                }

                if (exhaustAir <= 0)
                {
                    sharedReturns = Pick(Shifted(points, outline, Spacing(points), s.WallClearanceMm), (int)Math.Ceiling(supplyAir * s.ReturnAirFraction / s.Return.CapacityLps));
                    foreach (var p in sharedReturns)
                    {
                        AddTerminal(items, ref sequence, s.Return, label, frame, p, ceiling);
                    }
                }

                shared.Rooms.Add(new SharedRoom(room, rule, label, frame, points, sharedReturns, supplyAir, exhaustAir > 0 ? 0 : supplyAir * s.ReturnAirFraction, outdoor, duty));
            }

            var sharedExhaust = Exhaust(room, label, s, frame, outline, points, exhaustAir, ceiling, shared.ExhaustBottom, items, noteParts, ref sequence);
            if (noteParts.Count > 0)
            {
                notes.Add($"{label}: {string.Join("; ", noteParts)}.");
            }

            return Result(outdoor, supplyAir, exhaustAir, points.Count, sharedReturns.Count, sharedExhaust, 0, string.Join("; ", noteParts));
        }

        var zones = Math.Max(1, (int)Math.Ceiling(duty / largest.CapacityLps));
        var estimatedTrunk = DuctSizer.Size(Math.Min(supplyAir, largest.CapacityLps), s.FrictionPaPerM, s.TrunkVelocityMps, s.DuctHeightMm, maxAspect: s.MaxAspect).WidthMm;
        var gap = Math.Max(UnitToTrunkMm, (2.5 * estimatedTrunk) + 600);
        var reserve = gap + UnitClearanceMm;
        var supplyPoints = supplyAir > 0 ? Grid(outline, supplyAir / s.Supply.CapacityLps, s, reserve, zones > 1 ? reserve : 0) : [];
        var unitCount = 0;
        var returnCount = 0;
        if (supplyPoints.Count > 0)
        {
            var spacing = Spacing(supplyPoints);
            var flowPer = supplyAir / supplyPoints.Count;
            var chunks = Chunk(supplyPoints, Math.Min(zones, supplyPoints.Count));
            var returnPoints = exhaustAir > 0 ? [] : Pick(Shifted(supplyPoints, outline, spacing, s.WallClearanceMm), (int)Math.Ceiling(supplyAir * s.ReturnAirFraction / s.Return.CapacityLps));
            returnCount = returnPoints.Count;
            var supplyBottom = ceiling + TerminalDropMm;
            var returnBottom = supplyBottom + s.DuctHeightMm + 100;
            for (var z = 0; z < chunks.Count; z++)
            {
                var zone = chunks[z];
                var zoneAir = flowPer * zone.Count;
                var zoneDuty = supplyAir > 0 ? duty * zoneAir / supplyAir : zoneAir;
                var unit = s.Equipment.FirstOrDefault(e => e.CapacityLps >= zoneDuty) ?? largest;
                var fromMin = z % 2 == 0;
                var supplyTrunkV = TrunkV(zone, spacing);
                var back = fromMin ? -1 : 1;
                var startU = fromMin ? zone.Min(p => p.X) - Math.Min(spacing / 2, 600) : zone.Max(p => p.X) + Math.Min(spacing / 2, 600);
                var zoneReturns = returnPoints.Where(p => p.X >= zone.Min(q => q.X) - (spacing / 2) - 1 && p.X <= zone.Max(q => q.X) + (spacing / 2) + 1
                    && (fromMin ? p.X > startU + 300 : p.X < startU - 300)).ToList();
                var unitAt = new CadPoint(startU + (back * gap), supplyTrunkV);
                if (!Inside(outline, unitAt, 300))
                {
                    noteParts.Add("the unit stands close to or outside the room outline; check where it stands");
                }

                var tag = string.Create(CultureInfo.InvariantCulture, $"AHU-{Clean(room.Number, room.Name)}{(chunks.Count > 1 ? $"-{z + 1}" : string.Empty)}");
                items.Add(BuildItem.Designed(++sequence, BuildElementKind.Equipment, tag, $"Design: {label}", unit.FamilyName, unit.TypeName, null,
                    frame.ToWorld(unitAt).X, frame.ToWorld(unitAt).Y, null, null, 0, frame.Degrees, null, null));
                unitCount++;
                Chose(tag, unit, zoneAir, [(RoomKey(levelName, room), supplyAir > 0 ? zoneAir / supplyAir : 1)], supplyAir > 0 ? outdoor * zoneAir / supplyAir : outdoor);
                foreach (var p in zone)
                {
                    AddTerminal(items, ref sequence, s.Supply, label, frame, p, ceiling);
                }

                Fishbone(items, ref sequence, $"Design: {label} supply", s, s.SupplySystem, frame, zone, flowPer, supplyTrunkV, startU, fromMin, supplyBottom);
                if (zoneReturns.Count > 0)
                {
                    var returnFlow = supplyAir * s.ReturnAirFraction / Math.Max(1, returnPoints.Count);
                    foreach (var p in zoneReturns)
                    {
                        AddTerminal(items, ref sequence, s.Return, label, frame, p, ceiling);
                    }

                    var returnTrunkV = TrunkV(zoneReturns, spacing);
                    Fishbone(items, ref sequence, $"Design: {label} return", s, s.ReturnSystem, frame, zoneReturns, returnFlow, returnTrunkV, startU, fromMin, returnBottom);
                }
            }

            if (chunks.Count > 2)
            {
                noteParts.Add($"{chunks.Count} units in one room; check the middle ones connect to their own ducts");
            }
        }

        var exhaustCount = Exhaust(room, label, s, frame, outline, supplyPoints, exhaustAir, ceiling,
            ceiling + TerminalDropMm + (supplyPoints.Count > 0 ? s.DuctHeightMm + 100 : 0), items, noteParts, ref sequence);

        if (noteParts.Count > 0)
        {
            notes.Add($"{label}: {string.Join("; ", noteParts)}.");
        }

        return Result(outdoor, supplyAir, exhaustAir, supplyPoints.Count, returnCount, exhaustCount, unitCount, string.Join("; ", noteParts));
    }

    /// <summary>Exhaust grilles, ducted to an open end at the room edge for a fan or shaft.</summary>
    private static int Exhaust(CatalogRoom room, string label, HvacDesignSettings s, Frame frame, List<CadPoint> outline, IReadOnlyList<CadPoint> supplyPoints,
        double exhaustAir, double ceiling, double bottomMm, List<BuildItem> items, List<string> noteParts, ref int sequence)
    {
        _ = room;
        if (exhaustAir <= 0)
        {
            return 0;
        }

        var exhaustPoints = supplyPoints.Count > 0
            ? Pick(Shifted(supplyPoints, outline, Spacing(supplyPoints), s.WallClearanceMm), (int)Math.Ceiling(exhaustAir / s.Exhaust.CapacityLps))
            : [.. Grid(outline, exhaustAir / s.Exhaust.CapacityLps, s)];
        if (exhaustPoints.Count == 0)
        {
            return 0;
        }

        var spacing = Spacing(exhaustPoints);
        foreach (var p in exhaustPoints)
        {
            AddTerminal(items, ref sequence, s.Exhaust, label, frame, p, ceiling);
        }

        Fishbone(items, ref sequence, $"Design: {label} exhaust", s, s.ExhaustSystem, frame, exhaustPoints, exhaustAir / exhaustPoints.Count, TrunkV(exhaustPoints, spacing),
            exhaustPoints.Min(p => p.X) - (spacing / 2), true, bottomMm);
        t_exhaustEnds?.Add((t_level ?? string.Empty, frame.ToWorld(new CadPoint(exhaustPoints.Min(p => p.X) - (spacing / 2), TrunkV(exhaustPoints, spacing))), exhaustAir));
        return exhaustPoints.Count;
    }

    internal static void AddTerminal(List<BuildItem> items, ref int sequence, TerminalChoice terminal, string label, Frame frame, CadPoint local, double ceiling)
    {
        var world = frame.ToWorld(local);
        items.Add(BuildItem.Designed(++sequence, BuildElementKind.AirTerminal, null, $"Design: {label}", terminal.FamilyName, terminal.TypeName, null,
            world.X, world.Y, null, null, ceiling, frame.Degrees, null, null));
    }

    /// <summary>
    /// A trunk from the unit along the room's long axis between terminal rows, and a branch from it along each column
    /// of terminals out to the farthest one. The add-in drops each end terminal from its branch end and taps the others.
    /// Every piece is sized by equal friction for the air it carries: a trunk piece for all the branches beyond it, a
    /// branch piece for the terminals beyond it. All pieces share one centre line, so the deepest sits on
    /// <paramref name="bottomMm"/>.
    /// </summary>
    internal static void Fishbone(List<BuildItem> items, ref int sequence, string source, HvacDesignSettings s, string system, Frame frame,
        IReadOnlyList<CadPoint> terminals, double flowPerTerminal, double trunkV, double startU, bool fromMin, double bottomMm, double? centreMm = null)
    {
        var segments = new List<(CadPoint A, CadPoint B, bool Trunk)>();
        var columns = Columns(terminals);
        foreach (var column in columns)
        {
            var u = column.Average(p => p.X);
            var above = column.Where(p => p.Y > trunkV + 1).ToList();
            var below = column.Where(p => p.Y < trunkV - 1).ToList();
            if (above.Count > 0)
            {
                segments.Add((new CadPoint(u, trunkV), new CadPoint(u, above.Max(p => p.Y)), false));
            }

            if (below.Count > 0)
            {
                segments.Add((new CadPoint(u, trunkV), new CadPoint(u, below.Min(p => p.Y)), false));
            }
        }

        var farU = fromMin ? columns.Max(c => c.Average(p => p.X)) : columns.Min(c => c.Average(p => p.X));
        segments.Add((new CadPoint(startU, trunkV), new CadPoint(farU, trunkV), true));

        var sized = new List<(CadPoint A, CadPoint B, DuctSize Size)>();
        foreach (var (a, b) in BuildPlanner.Split([.. segments.Select(x => (x.A, x.B))]))
        {
            if (a.DistanceTo(b) < BuildPlanner.MinimumDuctMm)
            {
                continue;
            }

            var owner = segments.First(x => OnSegment(x.A, x.B, a) && OnSegment(x.A, x.B, b));
            var mid = new CadPoint((a.X + b.X) / 2, (a.Y + b.Y) / 2);
            double flow;
            if (owner.Trunk)
            {
                // Everything beyond this piece, away from the unit.
                flow = terminals.Count(t => fromMin ? t.X > mid.X : t.X < mid.X) * flowPerTerminal;
            }
            else
            {
                // The terminals of this column beyond this piece, away from the trunk.
                var up = Math.Max(a.Y, b.Y) > trunkV;
                flow = terminals.Count(t => Math.Abs(t.X - a.X) <= ColumnToleranceMm && (up ? t.Y > mid.Y : t.Y < mid.Y)) * flowPerTerminal;
            }

            var size = DuctSizer.Size(Math.Max(flow, flowPerTerminal), s.FrictionPaPerM, owner.Trunk ? s.TrunkVelocityMps : s.BranchVelocityMps, s.DuctHeightMm, maxAspect: s.MaxAspect);
            Sized(source, Math.Max(flow, flowPerTerminal), size, owner.Trunk);
            sized.Add((a, b, size));
        }

        if (sized.Count == 0)
        {
            return;
        }

        var centre = centreMm ?? bottomMm + (sized.Max(x => x.Size.HeightMm) / 2);
        foreach (var (a, b, size) in sized)
        {
            var wa = frame.ToWorld(a);
            var wb = frame.ToWorld(b);
            items.Add(BuildItem.Designed(++sequence, BuildElementKind.Duct, null, source, null, s.DuctTypeName, system,
                wa.X, wa.Y, wb.X, wb.Y, centre, 0, size.WidthMm, size.HeightMm));
        }
    }

    /// <summary>
    /// Terminal positions on a square grid aligned with the room, at least <c>needed</c> of them where the spacing limits
    /// allow, kept off the walls.
    /// </summary>
    public static IReadOnlyList<CadPoint> Grid(IReadOnlyList<CadPoint> outline, double needed, HvacDesignSettings settings, double reserveStartMm = 0, double reserveEndMm = 0)
    {
        ArgumentNullException.ThrowIfNull(outline);
        ArgumentNullException.ThrowIfNull(settings);
        var count = Math.Max(1, (int)Math.Ceiling(needed - 1e-6));
        var area = Math.Abs(SignedArea(outline));
        var spacing = Math.Clamp(Math.Sqrt(area / count), settings.MinTerminalSpacingMm, settings.MaxTerminalSpacingMm);
        List<CadPoint> points = [];
        for (var attempt = 0; attempt < 12; attempt++)
        {
            points = GridAt(outline, spacing, Math.Min(settings.WallClearanceMm, spacing / 2), reserveStartMm, reserveEndMm);
            if (points.Count >= count || spacing <= settings.MinTerminalSpacingMm)
            {
                break;
            }

            spacing = Math.Max(settings.MinTerminalSpacingMm, spacing * 0.9);
        }

        // Enough terminals for the air and for coverage at the largest spacing; no more (long corridors).
        var coverage = (int)Math.Ceiling(area / (settings.MaxTerminalSpacingMm * settings.MaxTerminalSpacingMm));
        if (points.Count > Math.Max(count, coverage))
        {
            points = Pick(points, Math.Max(count, coverage));
        }

        if (points.Count == 0)
        {
            var centre = Centroid(outline);
            points.Add(Inside(outline, centre, 0) ? centre : Deepest(outline));
        }

        return points;
    }

    /// <summary>
    /// The point of the room farthest from its walls, from a fine scan: where an L-shaped or narrow room too small for
    /// the grid takes its one terminal (its centroid may be outside it).
    /// </summary>
    internal static CadPoint Deepest(IReadOnlyList<CadPoint> outline)
    {
        double minX = outline.Min(p => p.X), maxX = outline.Max(p => p.X), minY = outline.Min(p => p.Y), maxY = outline.Max(p => p.Y);
        var step = Math.Max(25, Math.Min(maxX - minX, maxY - minY) / 20);
        var best = Centroid(outline);
        var bestDepth = double.MinValue;
        for (var x = minX + (step / 2); x < maxX; x += step)
        {
            for (var y = minY + (step / 2); y < maxY; y += step)
            {
                var p = new CadPoint(x, y);
                if (!Inside(outline, p, 0))
                {
                    continue;
                }

                var depth = double.MaxValue;
                for (int i = 0, j = outline.Count - 1; i < outline.Count; j = i++)
                {
                    depth = Math.Min(depth, SegmentDistance(p, outline[j], outline[i]));
                }

                if (depth > bestDepth)
                {
                    (best, bestDepth) = (p, depth);
                }
            }
        }

        return best;
    }

    private static double SegmentDistance(CadPoint p, CadPoint a, CadPoint b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        var length = (dx * dx) + (dy * dy);
        var t = length <= 0 ? 0 : Math.Clamp((((p.X - a.X) * dx) + ((p.Y - a.Y) * dy)) / length, 0, 1);
        return p.DistanceTo(new CadPoint(a.X + (t * dx), a.Y + (t * dy)));
    }

    private static List<CadPoint> GridAt(IReadOnlyList<CadPoint> outline, double spacing, double clearance, double reserveStart, double reserveEnd)
    {
        var minX = outline.Min(p => p.X);
        var maxX = outline.Max(p => p.X);
        if (maxX - minX - reserveStart - reserveEnd > spacing / 2)
        {
            // Keep the reserved ends free; a room too short for that keeps its whole length.
            minX += reserveStart;
            maxX -= reserveEnd;
        }
        var minY = outline.Min(p => p.Y);
        var maxY = outline.Max(p => p.Y);
        var nx = Math.Max(1, (int)Math.Floor((maxX - minX) / spacing));
        var ny = Math.Max(1, (int)Math.Floor((maxY - minY) / spacing));
        var x0 = minX + (((maxX - minX) - ((nx - 1) * spacing)) / 2);
        var y0 = minY + (((maxY - minY) - ((ny - 1) * spacing)) / 2);
        var points = new List<CadPoint>();
        for (var j = 0; j < ny; j++)
        {
            for (var i = 0; i < nx; i++)
            {
                var p = new CadPoint(Math.Round(x0 + (i * spacing), 1), Math.Round(y0 + (j * spacing), 1));
                if (Inside(outline, p, clearance))
                {
                    points.Add(p);
                }
            }
        }

        return points;
    }

    internal static List<CadPoint> Shifted(IReadOnlyList<CadPoint> points, IReadOnlyList<CadPoint> outline, double spacing, double clearance)
    {
        foreach (var (dx, dy) in new[] { (spacing / 2, 0.0), (-spacing / 2, 0.0), (0.0, spacing / 2), (0.0, -spacing / 2) })
        {
            var moved = points.Select(p => new CadPoint(p.X + dx, p.Y + dy)).Where(p => Inside(outline, p, Math.Min(clearance, spacing / 3))).ToList();
            if (moved.Count > 0)
            {
                return moved;
            }
        }

        return [];
    }

    /// <summary>Takes <paramref name="count"/> points spread evenly through the list.</summary>
    internal static List<CadPoint> Pick(List<CadPoint> points, int count)
    {
        if (points.Count <= count)
        {
            return points;
        }

        var ordered = points.OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
        return [.. Enumerable.Range(0, Math.Max(1, count)).Select(i => ordered[(int)Math.Floor((i + 0.5) * ordered.Count / count)])];
    }

    private static List<List<CadPoint>> Chunk(IReadOnlyList<CadPoint> points, int zones)
    {
        var ordered = points.OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
        var size = (int)Math.Ceiling(ordered.Count / (double)Math.Max(1, zones));
        return [.. ordered.Chunk(size).Select(c => c.ToList())];
    }

    internal static List<List<CadPoint>> Columns(IReadOnlyList<CadPoint> points)
    {
        var columns = new List<List<CadPoint>>();
        foreach (var p in points.OrderBy(p => p.X))
        {
            if (columns.Count > 0 && Math.Abs(columns[^1][0].X - p.X) <= ColumnToleranceMm)
            {
                columns[^1].Add(p);
            }
            else
            {
                columns.Add([p]);
            }
        }

        return columns;
    }

    /// <summary>The trunk runs between the two middle rows of terminals, never over a row.</summary>
    internal static double TrunkV(IReadOnlyList<CadPoint> points, double spacing)
    {
        var rows = points.Select(p => p.Y).OrderBy(y => y).Aggregate(new List<double>(), (acc, y) =>
        {
            if (acc.Count == 0 || y - acc[^1] > ColumnToleranceMm)
            {
                acc.Add(y);
            }

            return acc;
        });
        if (rows.Count == 1)
        {
            return rows[0] + (spacing / 2);
        }

        var m = rows.Count / 2;
        return (rows[m - 1] + rows[m]) / 2;
    }

    internal static double Spacing(IReadOnlyList<CadPoint> points)
    {
        var xs = points.Select(p => p.X).Distinct().OrderBy(x => x).ToList();
        var ys = points.Select(p => p.Y).Distinct().OrderBy(y => y).ToList();
        var gaps = xs.Zip(xs.Skip(1), (a, b) => b - a).Concat(ys.Zip(ys.Skip(1), (a, b) => b - a)).Where(g => g > ColumnToleranceMm).ToList();
        return gaps.Count > 0 ? gaps.Min() : 3000;
    }

    internal static bool OnSegment(CadPoint a, CadPoint b, CadPoint p)
    {
        var length = a.DistanceTo(b);
        return Math.Abs(a.DistanceTo(p) + p.DistanceTo(b) - length) < 1;
    }

    internal static string Clean(string number, string name)
    {
        var text = string.IsNullOrWhiteSpace(number) ? name : number;
        return new string([.. text.Where(char.IsLetterOrDigit).Take(20)]);
    }

    internal static bool Inside(IReadOnlyList<CadPoint> polygon, CadPoint p, double clearance)
    {
        var inside = false;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            var a = polygon[i];
            var b = polygon[j];
            if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < ((b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y)) + a.X)
            {
                inside = !inside;
            }
        }

        if (!inside || clearance <= 0)
        {
            return inside;
        }

        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            if (DistanceToSegment(p, polygon[j], polygon[i]) < clearance)
            {
                return false;
            }
        }

        return true;
    }

    private static double DistanceToSegment(CadPoint p, CadPoint a, CadPoint b)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var lengthSquared = (dx * dx) + (dy * dy);
        var t = lengthSquared < 1e-9 ? 0 : Math.Clamp((((p.X - a.X) * dx) + ((p.Y - a.Y) * dy)) / lengthSquared, 0, 1);
        return p.DistanceTo(new CadPoint(a.X + (t * dx), a.Y + (t * dy)));
    }

    private static double SignedArea(IReadOnlyList<CadPoint> polygon)
    {
        var sum = 0.0;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            sum += (polygon[j].X * polygon[i].Y) - (polygon[i].X * polygon[j].Y);
        }

        return sum / 2;
    }

    internal static CadPoint Centroid(IReadOnlyList<CadPoint> polygon) => new(polygon.Average(p => p.X), polygon.Average(p => p.Y));

    /// <summary>A frame aligned with the room's longest wall, so grids and ducts run parallel to the walls.</summary>
    internal sealed record Frame(double OriginX, double OriginY, double Angle)
    {
        public double Degrees => Math.Round(Angle * 180 / Math.PI, 4);

        public static Frame Of(IReadOnlyList<CatalogPoint> outline)
        {
            var best = 0.0;
            var angle = 0.0;
            for (int i = 0, j = outline.Count - 1; i < outline.Count; j = i++)
            {
                var dx = outline[i].X - outline[j].X;
                var dy = outline[i].Y - outline[j].Y;
                var length = Math.Sqrt((dx * dx) + (dy * dy));
                if (length > best)
                {
                    best = length;
                    angle = Math.Atan2(dy, dx);
                }
            }

            // Fold to (-45°, 45°] so the frame stays close to the model's axes.
            var quarter = Math.PI / 2;
            angle -= Math.Round(angle / quarter) * quarter;
            return new Frame(outline.Average(p => p.X), outline.Average(p => p.Y), Math.Abs(angle) < 1e-4 ? 0 : angle);
        }

        public CadPoint ToLocal(CatalogPoint p) => ToLocal(new CadPoint(p.X, p.Y));

        public CadPoint ToLocal(CadPoint p)
        {
            var dx = p.X - OriginX;
            var dy = p.Y - OriginY;
            return new CadPoint((dx * Math.Cos(Angle)) + (dy * Math.Sin(Angle)), (-dx * Math.Sin(Angle)) + (dy * Math.Cos(Angle)));
        }

        public CadPoint ToWorld(CadPoint p) =>
            new(OriginX + (p.X * Math.Cos(Angle)) - (p.Y * Math.Sin(Angle)), OriginY + (p.X * Math.Sin(Angle)) + (p.Y * Math.Cos(Angle)));
    }
}

/// <summary>
/// What every room's load calculation shares: the basis, whether it is complete, which rooms have the roof above them
/// (no room of a higher level covers their centre) and whether the model has any glazing at all (if not, the basis's
/// window-to-wall ratio is applied to exterior walls).
/// </summary>
internal sealed class LoadContext
{
    private readonly DesignBasisDocument? _basis;
    private readonly HashSet<CatalogRoom> _underRoof = [];
    private readonly bool _modelHasGlass;

    private LoadContext(DesignBasisDocument? basis, string reason, bool modelHasGlass)
    {
        _basis = basis;
        Reason = reason;
        _modelHasGlass = modelHasGlass;
    }

    public string Reason { get; }

    public string Note => _basis is null ? string.Empty : _modelHasGlass ? string.Empty : " The model has no windows; glass is the window-to-wall ratio of each exterior wall.";

    public static LoadContext For(IReadOnlyList<CatalogRoom> rooms, HvacDesignSettings settings)
    {
        if (settings.Basis is not { } basis)
        {
            return new(null, "no design basis was given.", false);
        }

        var missing = CoolingLoadCalculator.Missing(basis);
        if (missing.Count > 0)
        {
            return new(null, $"the design basis lacks {string.Join(", ", missing)}.", false);
        }

        if (rooms.All(r => r.Exposures is null))
        {
            return new(null, "Revit did not report the rooms' exterior walls (update the Corefinity add-in and request the catalog again).", false);
        }

        var context = new LoadContext(basis, string.Empty, rooms.Any(r => r.Exposures?.Any(e => e.GlassAreaM2 > 0) == true));
        foreach (var room in rooms)
        {
            var centre = new CadPoint(room.Outline.Average(p => p.X), room.Outline.Average(p => p.Y));
            if (!rooms.Any(o => o.LevelElevationMm > room.LevelElevationMm + 500 && Contains(o.Outline, centre)))
            {
                context._underRoof.Add(room);
            }
        }

        return context;
    }

    public RoomLoad? Load(CatalogRoom room, double people, double outdoorAirLps, RoomTypeRule rule)
    {
        if (_basis is null || room.Exposures is null)
        {
            return null;
        }

        var wwr = (_basis.Envelope.WindowToWallPercent ?? 0) / 100;
        var walls = room.Exposures.Select(e =>
        {
            var glass = _modelHasGlass ? e.GlassAreaM2 : e.WallAreaM2 * wwr;
            return new LoadSurface(e.AzimuthDeg, Math.Max(0, e.WallAreaM2 - glass), glass);
        }).ToList();
        return CoolingLoadCalculator.Calculate(_basis, new RoomLoadInput(room.AreaM2, people, rule.LightingWM2, rule.EquipmentWM2, walls, _underRoof.Contains(room) ? room.AreaM2 : 0, outdoorAirLps));
    }

    private static bool Contains(IReadOnlyList<CatalogPoint> polygon, CadPoint p)
    {
        var inside = false;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            if ((polygon[i].Y > p.Y) != (polygon[j].Y > p.Y)
                && p.X < ((polygon[j].X - polygon[i].X) * (p.Y - polygon[i].Y) / (polygon[j].Y - polygon[i].Y)) + polygon[i].X)
            {
                inside = !inside;
            }
        }

        return inside;
    }
}
