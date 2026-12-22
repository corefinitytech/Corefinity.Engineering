using Corefinity.Contracts.Revit;

namespace Corefinity.Application.HvacDesign;

/// <summary>
/// How a kind of room is treated. A room matches the first rule whose keyword appears in its name.
/// Outdoor air = <see cref="PeopleRateLps"/> × people + <see cref="AreaRateLpsM2"/> × area, people =
/// <see cref="OccupantsPer100M2"/> × area / 100 (ASHRAE 62.1 ventilation rate procedure). Supply air is the larger of
/// outdoor air and <see cref="CoolingSupplyLpsM2"/> × area; the cooling rate is a sizing estimate until loads are
/// calculated, not an ASHRAE value. <see cref="ExhaustLpsM2"/> > 0 makes exhaust grilles instead of return grilles.
/// <see cref="LightingWM2"/> and <see cref="EquipmentWM2"/> are the internal gains for loads: typical allowances to
/// replace with the project's electrical design. <see cref="OwnUnit"/> rooms get a unit of their own (dwellings, where
/// each unit is metered and controlled apart); the others share a zone's air handling unit when the system is zoned.
/// </summary>
public sealed record RoomTypeRule(
    string Name,
    IReadOnlyList<string> Keywords,
    bool Served,
    double PeopleRateLps,
    double AreaRateLpsM2,
    double OccupantsPer100M2,
    double CoolingSupplyLpsM2,
    double ExhaustLpsM2,
    string Basis,
    double LightingWM2 = 0,
    double EquipmentWM2 = 0,
    bool OwnUnit = false);

/// <summary>An equipment type the designer may choose, with the supply air it is taken to handle.</summary>
public sealed record EquipmentChoice(string FamilyName, string TypeName, double CapacityLps);

/// <summary>A terminal family type and the air one terminal is selected for.</summary>
public sealed record TerminalChoice(string FamilyName, string TypeName, double CapacityLps);

/// <summary>Everything the designer needs besides the building. Every value is visible and editable.</summary>
public sealed record HvacDesignSettings(
    IReadOnlyList<RoomTypeRule> RoomTypes,
    TerminalChoice Supply,
    TerminalChoice Return,
    TerminalChoice Exhaust,
    IReadOnlyList<EquipmentChoice> Equipment,
    string DuctTypeName,
    string SupplySystem,
    string ReturnSystem,
    string ExhaustSystem,
    double DuctHeightMm,
    double TrunkVelocityMps,
    double BranchVelocityMps,
    double FrictionPaPerM,
    double DefaultCeilingMm,
    double MinTerminalSpacingMm,
    double MaxTerminalSpacingMm,
    double WallClearanceMm,
    double ReturnAirFraction = 0.9,
    double MinUnitRoomM2 = 12,
    DesignBasisDocument? Basis = null,
    bool Zoned = false)
{
    /// <summary>The exhaust fan family put on the roof over the exhaust riser; null when the model has none loaded.</summary>
    public EquipmentChoice? ExhaustFan { get; init; }

    /// <summary>Widest rectangular duct, as width over depth (4:1 unless the void limits the depth).</summary>
    public double MaxAspect { get; init; } = 4;
}

public static class DesignRules
{
    /// <summary>Families with "fan" in their name that are not fans: fan coils and fan-powered terminal boxes.</summary>
    private static readonly string[] NotFans = ["coil", "vav", "powered", "terminal", "box"];

    /// <summary>
    /// Room types with ASHRAE 62.1 (Tables 6.2.2.1 and 6.5, SI) ventilation and exhaust rates. Check them against the
    /// edition the project uses; they are defaults to edit, not a substitute for the engineer's design basis.
    /// </summary>
    public static IReadOnlyList<RoomTypeRule> AshraeDefaults { get; } =
    [
        new("Parking garage", ["parking", "garage"], true, 0, 0, 0, 0, 3.7, "ASHRAE 62.1 Table 6.5: parking garages 3.7 L/s·m² exhaust.", 2, 0),
        new("Not served (stairs, lifts, shafts, outdoor)", ["stair", "elevator", "lift", "shaft", "green roof", "patio", "pocket park", "bandstand", "outdoor", "terrace", "balcony"], false, 0, 0, 0, 0, 0, "Not conditioned.", 0, 0),
        new("Machine / plant room", ["machine", "mechanical", "plant", "electrical", "utility"], true, 0, 0, 0, 0, 5.0, "ASHRAE 62.1 Table 6.5: elevator machine rooms 5.0 L/s·m² exhaust.", 5, 0),
        new("Commercial kitchen", ["kitchen"], true, 3.8, 0.6, 20, 8, 3.5, "ASHRAE 62.1: Rp 3.8, Ra 0.6; Table 6.5 kitchens 3.5 L/s·m² exhaust.", 12, 40),
        new("Restaurant / café dining", ["caf", "dining", "restaurant", "bar"], true, 3.8, 0.9, 70, 8, 0, "ASHRAE 62.1: restaurant dining Rp 3.8, Ra 0.9, 70 /100 m².", 10, 5),
        new("Retail", ["retail", "shop", "store", "commercial"], true, 3.8, 0.6, 15, 6, 0, "ASHRAE 62.1: sales Rp 3.8, Ra 0.6, 15 /100 m².", 12, 5),
        new("Office", ["office", "meeting", "conference"], true, 2.5, 0.3, 5, 5, 0, "ASHRAE 62.1: office Rp 2.5, Ra 0.3, 5 /100 m².", 10, 10.8),
        new("Residential unit", ["unit", "apartment", "loft", "residence", "bedroom", "living"], true, 2.5, 0.3, 4, 4, 0, "ASHRAE 62.1 dwelling unit rates Rp 2.5, Ra 0.3 (62.2 governs dwellings in the US).", 6, 5, OwnUnit: true),
        new("Lobby", ["lobby", "entry", "reception"], true, 2.5, 0.3, 10, 4, 0, "ASHRAE 62.1: main entry lobby Rp 2.5, Ra 0.3, 10 /100 m².", 10, 2),
        new("Corridor", ["corridor", "hall", "circulation"], true, 0, 0.3, 0, 3, 0, "ASHRAE 62.1: corridors Ra 0.3.", 5, 0),
        new("Storage", ["storage", "store room", "closet"], true, 0, 0.6, 0, 2, 0, "ASHRAE 62.1: storage Ra 0.6.", 5, 0),
        new("Toilet", ["toilet", "wc", "restroom", "bath", "shower"], true, 0, 0, 0, 0, 5.0, "ASHRAE 62.1 Table 6.5: toilets about 25 L/s per fixture; 5 L/s·m² used here.", 7, 0),
    ];

    /// <summary>Rooms that match no rule are designed as offices and say so.</summary>
    public static RoomTypeRule Unmatched { get; } = new("Unmatched (designed as office)", [], true, 2.5, 0.3, 5, 5, 0, "No rule matched the room name.", 10, 10.8);

    public static RoomTypeRule Classify(string roomName, IReadOnlyList<RoomTypeRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var name = (roomName ?? string.Empty).ToUpperInvariant();
        return rules.FirstOrDefault(r => r.Keywords.Any(k => name.Contains(k.ToUpperInvariant(), StringComparison.Ordinal))) ?? Unmatched;
    }

    /// <summary>
    /// Defaults from what the model has loaded: the first family whose name suggests a supply diffuser, return
    /// diffuser, exhaust grille and air handling unit. Returns null with the reason when something is missing.
    /// </summary>
    public static (HvacDesignSettings? Settings, string? Missing) FromCatalog(ModelCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var terminals = catalog.FamilyTypes.Where(t => t.Category == "Air Terminals").ToList();
        var equipment = catalog.FamilyTypes.Where(t => t.Category == "Mechanical Equipment").ToList();
        static CatalogFamilyType? Find(IEnumerable<CatalogFamilyType> types, params string[] words) =>
            types.FirstOrDefault(t => words.All(w => t.FamilyName.Contains(w, StringComparison.OrdinalIgnoreCase)));
        var supply = Find(terminals, "supply", "diffuser") ?? Find(terminals, "supply");
        var ret = Find(terminals, "return", "diffuser") ?? Find(terminals, "return");
        var exhaust = Find(terminals, "exhaust") ?? ret;
        var units = equipment.Where(t => t.FamilyName.Contains("air handling", StringComparison.OrdinalIgnoreCase)
                || t.FamilyName.Contains("fan coil", StringComparison.OrdinalIgnoreCase)
                || t.FamilyName.Contains("heat recovery", StringComparison.OrdinalIgnoreCase))
            .Select(t => new EquipmentChoice(t.FamilyName, t.TypeName, NominalCapacityLps(t.TypeName)))
            .Where(e => e.CapacityLps > 0)
            .OrderBy(e => e.CapacityLps)
            .ToList();
        var duct = catalog.DuctTypes.FirstOrDefault(d => d.Shape == "Rectangular" && d.Name.Contains("Tees", StringComparison.OrdinalIgnoreCase))
            ?? catalog.DuctTypes.FirstOrDefault(d => d.Shape == "Rectangular");
        string? System(string word) => catalog.DuctSystemTypes.FirstOrDefault(s => s.Contains(word, StringComparison.OrdinalIgnoreCase));
        var missing = new List<string>();
        if (supply is null) missing.Add("a supply air terminal family");
        if (ret is null) missing.Add("a return air terminal family");
        if (units.Count == 0) missing.Add("an air handling unit, fan coil or heat recovery unit family");
        if (duct is null) missing.Add("a rectangular duct type");
        if (System("supply") is null || System("return") is null) missing.Add("supply and return duct systems");
        if (missing.Count > 0)
        {
            return (null, $"The model needs {string.Join(", ", missing)} loaded.");
        }

        return (new HvacDesignSettings(
            AshraeDefaults,
            new TerminalChoice(supply!.FamilyName, supply.TypeName, 180),
            new TerminalChoice(ret!.FamilyName, ret.TypeName, 250),
            new TerminalChoice(exhaust!.FamilyName, exhaust.TypeName, 200),
            units,
            duct!.Name,
            System("supply")!,
            System("return")!,
            System("exhaust") ?? System("return")!,
            DuctHeightMm: 400,
            TrunkVelocityMps: 7.5,
            BranchVelocityMps: 5,
            FrictionPaPerM: 0.8,
            DefaultCeilingMm: 2700,
            MinTerminalSpacingMm: 1800,
            MaxTerminalSpacingMm: 4500,
            WallClearanceMm: 600)
        {
            ExhaustFan = equipment
                .Where(t => t.FamilyName.Contains("fan", StringComparison.OrdinalIgnoreCase)
                    && !NotFans.Any(w => t.FamilyName.Contains(w, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(t => t.FamilyName.Contains("exhaust", StringComparison.OrdinalIgnoreCase))
                .Select(t => new EquipmentChoice(t.FamilyName, t.TypeName, NominalCapacityLps(t.TypeName)))
                .FirstOrDefault(),
        }, null);
    }

    /// <summary>
    /// Supply air an equipment type is taken to handle: the first number in its type name read as nominal tons of
    /// cooling at 400 cfm per ton (189 L/s). An assumption for families that carry no airflow; edit it per project.
    /// </summary>
    public static double NominalCapacityLps(string typeName)
    {
        var digits = new string((typeName ?? string.Empty).SkipWhile(c => !char.IsDigit(c)).TakeWhile(char.IsDigit).ToArray());
        return int.TryParse(digits, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var tons) && tons is > 0 and <= 200
            ? Math.Round(tons * 188.8, 0)
            : 0;
    }
}
