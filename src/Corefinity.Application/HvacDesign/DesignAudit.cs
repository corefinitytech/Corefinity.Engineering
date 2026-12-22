using System.Globalization;

using Corefinity.Domain.HvacBuild;

namespace Corefinity.Application.HvacDesign;

/// <summary>How a design check came out.</summary>
public enum CheckOutcome
{
    Pass,
    Fail,
    NotChecked,
}

/// <summary>One check of the design against a standard: what was checked, against which clause, and how it came out.</summary>
public sealed record DesignCheck(string Standard, string Check, CheckOutcome Outcome, string Detail)
{
    /// <summary>The outcome as shown to the engineer.</summary>
    public string Result => Outcome switch
    {
        CheckOutcome.Pass => "Pass",
        CheckOutcome.Fail => "Fail",
        _ => "Not checked",
    };
}

/// <summary>A duct piece as it was sized: the air it carries and the size chosen for it.</summary>
internal sealed record SizedDuct(string LevelName, string Source, double FlowLps, DuctSize Size, bool Trunk);

/// <summary>A unit as it was chosen: its capacity, the air it serves and the rooms it serves (key: level, number, name).</summary>
internal sealed record ChosenUnit(string LevelName, string Tag, string TypeName, double CapacityLps, double ServedLps, IReadOnlyList<(string Key, double Share)> Rooms, double OutdoorLps = 0);

/// <summary>
/// Checks a finished design against the standards it claims to follow, from the numbers the designer used, so the
/// engineer sees each claim with its result (D-033). What the tool cannot check is listed as not checked, with why.
/// </summary>
public static class DesignAudit
{
    /// <summary>One nominal ton of refrigeration in kW.</summary>
    internal const double KwPerTon = 3.517;

    /// <summary>Nominal supply air per ton used to read unit capacity from type names (400 cfm per ton), L/s.</summary>
    internal const double LpsPerTon = 188.78;

    internal static IReadOnlyList<DesignCheck> Run(IReadOnlyList<RoomDesign> rooms, IReadOnlyList<LevelDesign> levels, IReadOnlyList<CatalogLevelSpan> spans,
        HvacDesignSettings s, IReadOnlyList<SizedDuct> ducts, IReadOnlyList<ChosenUnit> units, IReadOnlyList<Contracts.Revit.CatalogBeam> beams)
    {
        var checks = new List<DesignCheck>();
        SpaceTypes(rooms, checks);
        Ventilation(rooms, s, checks);
        Exhaust(rooms, s, checks);
        Ducts(ducts, s, checks);
        Units(rooms, units, checks);
        Void(levels, spans, s, checks);
        Beams(levels, spans, beams, checks);
        checks.Add(new DesignCheck("ASHRAE 62.1 §6.2.5", "Outdoor air at the unit of a multiple-zone system (system ventilation efficiency)", CheckOutcome.NotChecked,
            "The unit's outdoor air is the sum of its rooms' outdoor air; the correction for the room with the highest outdoor-air fraction is not applied."));
        checks.Add(new DesignCheck("ASHRAE Fundamentals, duct design", "Fan static pressure (sum of friction and fitting losses on the longest run)", CheckOutcome.NotChecked,
            "Friction per metre is checked; the total for the fan is not summed."));
        checks.Add(new DesignCheck("Manufacturer data / ASHRAE Fundamentals, room air distribution", "Diffuser throw and noise (NC)", CheckOutcome.NotChecked,
            "Needs the selected diffuser's catalogue data; spacing follows the design basis limits."));
        checks.Add(new DesignCheck("NFPA 90A / local fire code", "Fire and smoke dampers where ducts cross rated walls and floors", CheckOutcome.NotChecked, "Fire ratings are not read from the model."));
        return checks;
    }

    /// <summary>Every room must be given a space type by the design basis: a room no keyword matches is designed as an office, which may be wrong.</summary>
    private static void SpaceTypes(IReadOnlyList<RoomDesign> rooms, List<DesignCheck> checks)
    {
        var unmatched = rooms.Where(r => r.RoomType == DesignRules.Unmatched.Name).ToList();
        const string Check = "Every room has a space type from the design basis (its ventilation, exhaust and load rates)";
        if (unmatched.Count == 0)
        {
            checks.Add(new DesignCheck("ASHRAE 62.1 Table 6.2.2.1", Check, CheckOutcome.Pass, string.Create(CultureInfo.InvariantCulture, $"{rooms.Count} room(s) matched.")));
            return;
        }

        var names = unmatched.Select(r => r.Name).Distinct(StringComparer.OrdinalIgnoreCase).Take(12).ToList();
        checks.Add(new DesignCheck("ASHRAE 62.1 Table 6.2.2.1", Check, CheckOutcome.Fail, string.Create(CultureInfo.InvariantCulture,
            $"{unmatched.Count} of {rooms.Count} room(s) match no space type and were designed as offices: {string.Join(", ", names)}{(unmatched.Select(r => r.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() > names.Count ? ", ..." : string.Empty)}. Add their names to the space types' keywords in the design basis.")));
    }

    private static void Ventilation(IReadOnlyList<RoomDesign> rooms, HvacDesignSettings s, List<DesignCheck> checks)
    {
        var failures = new List<string>();
        var passed = 0;
        foreach (var room in rooms)
        {
            var rule = s.RoomTypes.FirstOrDefault(r => r.Name == room.RoomType);
            if (rule is null || !rule.Served || rule.PeopleRateLps + rule.AreaRateLpsM2 <= 0)
            {
                continue;
            }

            var required = (rule.PeopleRateLps * rule.OccupantsPer100M2 * room.AreaM2 / 100) + (rule.AreaRateLpsM2 * room.AreaM2);
            if (room.OutdoorAirLps + 0.5 >= required && room.SupplyLps + 0.5 >= required && room.SupplyTerminals > 0)
            {
                passed++;
            }
            else
            {
                failures.Add(string.Create(CultureInfo.InvariantCulture, $"{room.Number} {room.Name}: needs {required:0} L/s, gets {(room.SupplyTerminals > 0 ? room.OutdoorAirLps : 0):0}"));
            }
        }

        checks.Add(new DesignCheck("ASHRAE 62.1 §6.2.2 (Ventilation Rate Procedure)", "Breathing-zone outdoor air Vbz = Rp·Pz + Ra·Az in every occupied room",
            failures.Count == 0 ? CheckOutcome.Pass : CheckOutcome.Fail,
            failures.Count == 0 ? $"{passed} room(s) meet it." : $"{passed} meet it; {failures.Count} do not: {string.Join("; ", failures.Take(5))}{(failures.Count > 5 ? "; …" : string.Empty)}"));
    }

    private static void Exhaust(IReadOnlyList<RoomDesign> rooms, HvacDesignSettings s, List<DesignCheck> checks)
    {
        var failures = new List<string>();
        var passed = 0;
        foreach (var room in rooms)
        {
            var rule = s.RoomTypes.FirstOrDefault(r => r.Name == room.RoomType);
            if (rule is null || !rule.Served || rule.ExhaustLpsM2 <= 0)
            {
                continue;
            }

            var required = rule.ExhaustLpsM2 * room.AreaM2;
            if (room.ExhaustLps + 0.5 >= required && room.ExhaustTerminals > 0)
            {
                passed++;
            }
            else
            {
                failures.Add(string.Create(CultureInfo.InvariantCulture, $"{room.Number} {room.Name}: needs {required:0} L/s"));
            }
        }

        if (passed + failures.Count > 0)
        {
            checks.Add(new DesignCheck("ASHRAE 62.1 Table 6.5", "Exhaust from kitchens, toilets, parking and plant rooms",
                failures.Count == 0 ? CheckOutcome.Pass : CheckOutcome.Fail,
                failures.Count == 0 ? $"{passed} room(s) meet it." : $"{passed} meet it; {failures.Count} do not: {string.Join("; ", failures.Take(5))}"));
        }
    }

    private static void Ducts(IReadOnlyList<SizedDuct> ducts, HvacDesignSettings s, List<DesignCheck> checks)
    {
        if (ducts.Count == 0)
        {
            return;
        }

        var overFriction = ducts.Where(d => d.Size.FrictionPaPerM > s.FrictionPaPerM + 1e-6).ToList();
        var worst = ducts.Max(d => d.Size.FrictionPaPerM);
        checks.Add(new DesignCheck("ASHRAE Fundamentals, duct design; SMACNA", string.Create(CultureInfo.InvariantCulture, $"Equal friction: every piece at or under {s.FrictionPaPerM:0.##} Pa/m"),
            overFriction.Count == 0 ? CheckOutcome.Pass : CheckOutcome.Fail,
            overFriction.Count == 0
                ? string.Create(CultureInfo.InvariantCulture, $"{ducts.Count} piece(s); highest {worst:0.###} Pa/m.")
                : string.Create(CultureInfo.InvariantCulture, $"{overFriction.Count} of {ducts.Count} over it, up to {worst:0.###} Pa/m: the duct depth limit cannot carry the air ({string.Join("; ", overFriction.Select(d => $"{d.LevelName} {d.Source} {d.FlowLps:0} L/s").Distinct().Take(3))}).")));

        foreach (var (trunk, limit, name) in new[] { (true, s.TrunkVelocityMps, "mains and trunks"), (false, s.BranchVelocityMps, "branches") })
        {
            var set = ducts.Where(d => d.Trunk == trunk).ToList();
            if (set.Count == 0)
            {
                continue;
            }

            var over = set.Where(d => d.Size.VelocityMps > limit + 1e-6).ToList();
            checks.Add(new DesignCheck("ASHRAE Fundamentals, duct design (noise)", string.Create(CultureInfo.InvariantCulture, $"Velocity in {name} at or under {limit:0.#} m/s"),
                over.Count == 0 ? CheckOutcome.Pass : CheckOutcome.Fail,
                string.Create(CultureInfo.InvariantCulture, $"{set.Count} piece(s); highest {set.Max(d => d.Size.VelocityMps):0.##} m/s{(over.Count > 0 ? $"; {over.Count} over ({string.Join("; ", over.OrderByDescending(d => d.Size.VelocityMps).Select(d => $"{d.LevelName} {d.Source} {d.Size.VelocityMps:0.#} m/s").Distinct().Take(3))})" : string.Empty)}.")));
        }
    }

    private static void Units(IReadOnlyList<RoomDesign> rooms, IReadOnlyList<ChosenUnit> units, List<DesignCheck> checks)
    {
        if (units.Count == 0)
        {
            return;
        }

        var byKey = rooms.GroupBy(Key).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var airShort = units.Where(u => u.ServedLps > u.CapacityLps + 0.5).ToList();
        checks.Add(new DesignCheck("Design basis (unit capacity, 400 cfm per nominal ton)", "Each unit carries the supply air of the rooms it serves",
            airShort.Count == 0 ? CheckOutcome.Pass : CheckOutcome.Fail,
            airShort.Count == 0 ? $"{units.Count} unit(s)." : $"{airShort.Count} of {units.Count} short: {string.Join("; ", airShort.Take(4).Select(u => string.Create(CultureInfo.InvariantCulture, $"{u.Tag} {u.ServedLps:0} of {u.CapacityLps:0} L/s")))}; load a larger unit type."));

        var withLoad = 0;
        var coilShort = new List<string>();
        foreach (var unit in units)
        {
            var parts = unit.Rooms.Select(r => byKey.TryGetValue(r.Key, out var d) && d.CoilLoadKw is { } kw ? kw * r.Share : (double?)null).ToList();
            if (parts.Count == 0 || parts.Any(p => p is null))
            {
                continue;
            }

            withLoad++;
            var coil = parts.Sum(p => p!.Value);
            var capacity = unit.CapacityLps / LpsPerTon * KwPerTon;
            if (coil > capacity + 0.05)
            {
                coilShort.Add(string.Create(CultureInfo.InvariantCulture, $"{unit.Tag} {coil:0.0} kW on {capacity:0.0} kW nominal"));
            }
        }

        checks.Add(new DesignCheck("ASHRAE Fundamentals, RTS cooling load", "Each unit's nominal cooling covers its rooms' coil load",
            withLoad == 0 ? CheckOutcome.NotChecked : coilShort.Count == 0 ? CheckOutcome.Pass : CheckOutcome.Fail,
            withLoad == 0 ? "No unit has every room's cooling load (complete the design basis)."
                : coilShort.Count == 0 ? $"{withLoad} unit(s) with loads; all covered." : $"{coilShort.Count} of {withLoad} short: {string.Join("; ", coilShort.Take(4))}; choose a larger unit."));
    }

    private static void Void(IReadOnlyList<LevelDesign> levels, IReadOnlyList<CatalogLevelSpan> spans, HvacDesignSettings s, List<DesignCheck> checks)
    {
        var voidDepth = s.Basis?.Ducts.CeilingVoidMm;
        var failures = new List<string>();
        var checkedLevels = 0;
        foreach (var level in levels)
        {
            var ducts = level.Items.Where(i => i.Kind == BuildElementKind.Duct && i.HeightMm is not null && i.TopOffsetMm is null).ToList();
            var span = spans.FirstOrDefault(x => x.LevelName == level.LevelName);
            if (ducts.Count == 0 || span is null)
            {
                continue;
            }

            checkedLevels++;
            var top = ducts.Max(d => d.OffsetMm + (d.HeightMm!.Value / 2));
            if (span.NextLevelMm is { } next && top > next - span.ElevationMm)
            {
                failures.Add(string.Create(CultureInfo.InvariantCulture, $"{level.LevelName}: ducts reach {top:0} mm, above the room height of {next - span.ElevationMm:0} mm (the floor above)"));
            }
            else if (voidDepth is { } depth && top > span.CeilingMm + depth)
            {
                failures.Add(string.Create(CultureInfo.InvariantCulture, $"{level.LevelName}: ducts reach {top:0} mm, {top - span.CeilingMm:0} mm above the {span.CeilingMm:0} mm ceiling (void {depth:0} mm)"));
            }
        }

        if (checkedLevels > 0)
        {
            checks.Add(new DesignCheck("Design basis (ceiling void) / coordination", voidDepth is null ? "Ducts below the floor above" : "Ducts inside the ceiling void and below the floor above",
                failures.Count == 0 ? CheckOutcome.Pass : CheckOutcome.Fail,
                failures.Count == 0 ? $"{checkedLevels} level(s).{(voidDepth is null ? " The void depth is not in the design basis, so only the floor above is checked." : string.Empty)}" : string.Join("; ", failures.Take(5))));
        }
    }

    private static void Beams(IReadOnlyList<LevelDesign> levels, IReadOnlyList<CatalogLevelSpan> spans, IReadOnlyList<Contracts.Revit.CatalogBeam> beams, List<DesignCheck> checks)
    {
        if (beams.Count == 0)
        {
            checks.Add(new DesignCheck("Coordination (clash check)", "Ducts below the beams", CheckOutcome.NotChecked,
                "No beams in the catalog: link the structural model with the architectural one (separate the paths with ;) and request the catalog again."));
            return;
        }

        var clashes = new List<string>();
        var pieces = 0;
        foreach (var level in levels)
        {
            if (spans.FirstOrDefault(x => x.LevelName == level.LevelName) is not { } span)
            {
                continue;
            }

            var ceiling = span.ElevationMm + span.CeilingMm;
            var roof = span.NextLevelMm is { } next ? next + 300 : ceiling + 3000;
            var near = beams.Where(b => b.BottomMm > ceiling && b.BottomMm < roof).ToList();
            foreach (var duct in level.Items.Where(i => i.Kind == BuildElementKind.Duct && i.X2 is not null && i.HeightMm is not null && i.TopOffsetMm is null))
            {
                pieces++;
                var top = span.ElevationMm + duct.OffsetMm + (duct.HeightMm!.Value / 2);
                var hit = near.FirstOrDefault(b => top > b.BottomMm && PhysicalFit.Overlap(duct.X, duct.Y, duct.X2!.Value, duct.Y2!.Value, duct.WidthMm ?? 0, b));
                if (hit is not null)
                {
                    clashes.Add(string.Create(CultureInfo.InvariantCulture, $"{level.LevelName}: {duct.Source} top {top - span.ElevationMm:0} mm, beam soffit {hit.BottomMm - span.ElevationMm:0} mm"));
                }
            }
        }

        checks.Add(new DesignCheck("Coordination (clash check)", "Ducts below the beams", clashes.Count == 0 ? CheckOutcome.Pass : CheckOutcome.Fail,
            clashes.Count == 0
                ? string.Create(CultureInfo.InvariantCulture, $"{pieces} duct piece(s) against {beams.Count} beam(s): none reaches a beam it passes under.")
                : $"{clashes.Count} of {pieces} piece(s) reach a beam: {string.Join("; ", clashes.Distinct().Take(4))}"));
    }

    internal static string Key(RoomDesign room) => room.LevelName + "\n" + room.Number + "\n" + room.Name;
}

/// <summary>A level's elevation, the highest ceiling of its rooms and the underside of the floor above as the rooms' height gives it (null when unknown).</summary>
internal sealed record CatalogLevelSpan(string LevelName, double ElevationMm, double CeilingMm, double? NextLevelMm);
