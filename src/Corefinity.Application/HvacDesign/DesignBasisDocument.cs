using System.Globalization;

namespace Corefinity.Application.HvacDesign;

/// <summary>A code or standard the design follows, and what it governs.</summary>
public sealed record StandardReference(string Topic, string Reference);

/// <summary>
/// Outdoor design conditions for the site, from the ASHRAE Handbook—Fundamentals climatic design conditions (or the
/// local code). Nothing is assumed: a value the engineer has not entered stays null and the design says so.
/// Longitude is east positive and the time zone is the standard-time offset from UTC; τb and τd are the clear-sky
/// optical depths for the design month from the same climatic data; the design month defaults to July (north) or
/// January (south).
/// </summary>
public sealed record SiteClimate(
    string Location,
    double? LatitudeDeg,
    double? ElevationM,
    double? CoolingDryBulbC,
    double? CoolingCoincidentWetBulbC,
    double? DailyRangeK,
    double? HeatingDryBulbC,
    string Source,
    double? LongitudeDeg = null,
    double? UtcOffsetHours = null,
    int? DesignMonth = null,
    double? TauB = null,
    double? TauD = null);

/// <summary>Indoor design conditions (ASHRAE 55 comfort range; the project's values).</summary>
public sealed record IndoorConditions(double CoolingC, double CoolingRhPercent, double HeatingC, string Basis);

/// <summary>
/// Envelope performance used for loads when the model does not carry it: thermal transmittance of walls, roof and
/// glazing, the glass solar heat gain coefficient and the window-to-wall ratio. Null until the engineer enters it.
/// </summary>
public sealed record EnvelopeBasis(double? WallU, double? RoofU, double? GlassU, double? GlassShgc, double? WindowToWallPercent, string Source);

/// <summary>The air system and how terminals are selected.</summary>
public sealed record SystemBasis(
    string SystemType,
    double ReturnAirPercent,
    double SupplyTerminalLps,
    double ReturnTerminalLps,
    double ExhaustTerminalLps,
    double MinUnitRoomM2);

/// <summary>Duct design criteria (ASHRAE Fundamentals, Duct Design; SMACNA).</summary>
public sealed record DuctBasis(
    double FrictionPaPerM,
    double TrunkMaxVelocityMps,
    double BranchMaxVelocityMps,
    double MaxDuctHeightMm,
    double DefaultCeilingMm,
    double? CeilingVoidMm,
    string Material,
    string Construction);

/// <summary>
/// A project's HVAC design basis (D-032), laid out like a consultant's Basis of Design: the standards, outdoor and
/// indoor design conditions, space types with their ventilation, occupancy and internal gains, envelope, system and
/// duct criteria. The designer works only from this and the building; every value is shown and editable.
/// </summary>
public sealed record DesignBasisDocument(
    IReadOnlyList<StandardReference> Standards,
    SiteClimate Climate,
    IndoorConditions Indoor,
    EnvelopeBasis Envelope,
    SystemBasis System,
    DuctBasis Ducts,
    IReadOnlyList<RoomTypeRule> SpaceTypes,
    LoadBasis? Loads = null)
{
    public const string AirHandlingUnitPerZone = "Air handling unit per zone";

    /// <summary>A system type with this in its name gives every supplied room a unit of its own.</summary>
    public const string PerRoomMarker = "per room";

    public const string AirHandlingUnitPerRoom = "Air handling unit per room";

    /// <summary>The starting basis of a new project: standards and criteria filled in, site and envelope left to the engineer.</summary>
    public static DesignBasisDocument Default { get; } = new(
        [
            new("Ventilation (outdoor air)", "ASHRAE 62.1, Ventilation Rate Procedure"),
            new("Cooling and heating loads", "ASHRAE Handbook—Fundamentals, Radiant Time Series method"),
            new("Duct sizing", "ASHRAE Handbook—Fundamentals, Duct Design (equal friction); SMACNA HVAC Systems Duct Design"),
            new("Duct construction", "SMACNA HVAC Duct Construction Standards"),
            new("Thermal comfort", "ASHRAE 55"),
            new("Energy", "ASHRAE 90.1"),
            new("Fire and smoke", "NFPA 90A and the local fire authority"),
            new("Local code", string.Empty),
        ],
        new SiteClimate(string.Empty, null, null, null, null, null, null, "ASHRAE Handbook—Fundamentals climatic design conditions for the site (0.4% cooling, 99.6% heating)"),
        new IndoorConditions(24, 50, 21, "ASHRAE 55 comfort range; confirm with the client"),
        new EnvelopeBasis(null, null, null, null, null, "Architect's specification, or the energy code's envelope limits for the climate zone"),
        new SystemBasis(AirHandlingUnitPerZone, 90, 180, 250, 200, 12),
        new DuctBasis(0.8, 7.5, 5, 400, 2700, null, "Galvanized steel", "SMACNA HVAC Duct Construction Standards"),
        DesignRules.AshraeDefaults,
        LoadBasis.Default);

    /// <summary>Problems that make the basis unusable; empty when it can be saved.</summary>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();
        void Range(double value, double min, double max, string what)
        {
            if (double.IsNaN(value) || value < min || value > max)
            {
                problems.Add(string.Create(CultureInfo.InvariantCulture, $"{what} must be between {min} and {max}."));
            }
        }

        void Optional(double? value, double min, double max, string what)
        {
            if (value is { } v)
            {
                Range(v, min, max, what);
            }
        }

        Range(Indoor.CoolingC, 15, 30, "Indoor cooling temperature (°C)");
        Range(Indoor.CoolingRhPercent, 20, 70, "Indoor relative humidity (%)");
        Range(Indoor.HeatingC, 10, 26, "Indoor heating temperature (°C)");
        Optional(Climate.LatitudeDeg, -90, 90, "Latitude (°)");
        Optional(Climate.ElevationM, -500, 5000, "Elevation (m)");
        Optional(Climate.CoolingDryBulbC, 10, 60, "Cooling design dry bulb (°C)");
        Optional(Climate.CoolingCoincidentWetBulbC, 0, 40, "Cooling coincident wet bulb (°C)");
        Optional(Climate.DailyRangeK, 0, 30, "Daily range (K)");
        Optional(Climate.HeatingDryBulbC, -50, 30, "Heating design dry bulb (°C)");
        Optional(Climate.LongitudeDeg, -180, 180, "Longitude (°, east +)");
        Optional(Climate.UtcOffsetHours, -12, 14, "Time zone (hours from UTC)");
        Optional(Climate.DesignMonth, 1, 12, "Design month");
        Optional(Climate.TauB, 0.1, 1.5, "Clear-sky τb");
        Optional(Climate.TauD, 1, 4, "Clear-sky τd");
        problems.AddRange((Loads ?? LoadBasis.Default).Validate());
        if (Climate.CoolingDryBulbC is { } db && Climate.CoolingCoincidentWetBulbC is { } wb && wb > db)
        {
            problems.Add("The wet bulb cannot be above the dry bulb.");
        }

        Optional(Envelope.WallU, 0.05, 6, "Wall U-value (W/m²·K)");
        Optional(Envelope.RoofU, 0.05, 6, "Roof U-value (W/m²·K)");
        Optional(Envelope.GlassU, 0.5, 7, "Glass U-value (W/m²·K)");
        Optional(Envelope.GlassShgc, 0.05, 0.9, "Glass SHGC");
        Optional(Envelope.WindowToWallPercent, 0, 100, "Window-to-wall ratio (%)");
        Range(System.ReturnAirPercent, 0, 100, "Return air (% of supply)");
        Range(System.SupplyTerminalLps, 20, 2000, "Supply terminal air (L/s)");
        Range(System.ReturnTerminalLps, 20, 2000, "Return terminal air (L/s)");
        Range(System.ExhaustTerminalLps, 20, 2000, "Exhaust terminal air (L/s)");
        Range(System.MinUnitRoomM2, 0, 500, "Smallest room with its own unit (m²)");
        Range(Ducts.FrictionPaPerM, 0.3, 3, "Duct friction rate (Pa/m)");
        Range(Ducts.TrunkMaxVelocityMps, 2, 15, "Trunk velocity limit (m/s)");
        Range(Ducts.BranchMaxVelocityMps, 1.5, 12, "Branch velocity limit (m/s)");
        Range(Ducts.MaxDuctHeightMm, 150, 1500, "Largest duct depth (mm)");
        Range(Ducts.DefaultCeilingMm, 2000, 10000, "Ceiling height when the room has none (mm)");
        Optional(Ducts.CeilingVoidMm, 150, 3000, "Ceiling void depth (mm)");
        if (SpaceTypes.Count == 0)
        {
            problems.Add("Add at least one space type.");
        }

        foreach (var t in SpaceTypes)
        {
            if (string.IsNullOrWhiteSpace(t.Name))
            {
                problems.Add("Every space type needs a name.");
            }

            if (t.Served && t.Keywords.Count == 0)
            {
                problems.Add($"Space type '{t.Name}' needs at least one keyword to match room names.");
            }

            if (new[] { t.PeopleRateLps, t.AreaRateLpsM2, t.OccupantsPer100M2, t.CoolingSupplyLpsM2, t.ExhaustLpsM2, t.LightingWM2, t.EquipmentWM2 }.Any(v => v < 0 || double.IsNaN(v)))
            {
                problems.Add($"Space type '{t.Name}' has a negative rate.");
            }
        }

        if (SpaceTypes.Select(t => t.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != SpaceTypes.Count)
        {
            problems.Add("Two space types have the same name.");
        }

        return problems;
    }

    /// <summary>What the basis still lacks for a load calculation, in words; empty when complete.</summary>
    public IReadOnlyList<string> MissingForLoads()
    {
        var missing = new List<string>();
        if (Climate.LatitudeDeg is null) missing.Add("site latitude");
        if (Climate.CoolingDryBulbC is null || Climate.CoolingCoincidentWetBulbC is null) missing.Add("cooling design dry and wet bulb");
        if (Climate.DailyRangeK is null) missing.Add("daily temperature range");
        if (Envelope.WallU is null || Envelope.RoofU is null) missing.Add("wall and roof U-values");
        if (Envelope.GlassU is null || Envelope.GlassShgc is null) missing.Add("glass U-value and SHGC");
        if (Climate.LongitudeDeg is null || Climate.UtcOffsetHours is null) missing.Add("site longitude and time zone");
        if (Climate.TauB is null || Climate.TauD is null) missing.Add("clear-sky optical depths τb and τd for the design month");
        return missing;
    }

    /// <summary>The designer settings: the model's families with this basis's space types, terminals and duct criteria.</summary>
    public HvacDesignSettings Apply(HvacDesignSettings fromCatalog)
    {
        ArgumentNullException.ThrowIfNull(fromCatalog);
        return fromCatalog with
        {
            RoomTypes = SpaceTypes,
            Supply = fromCatalog.Supply with { CapacityLps = System.SupplyTerminalLps },
            Return = fromCatalog.Return with { CapacityLps = System.ReturnTerminalLps },
            Exhaust = fromCatalog.Exhaust with { CapacityLps = System.ExhaustTerminalLps },
            DuctHeightMm = Ducts.MaxDuctHeightMm,
            TrunkVelocityMps = Ducts.TrunkMaxVelocityMps,
            BranchVelocityMps = Ducts.BranchMaxVelocityMps,
            FrictionPaPerM = Ducts.FrictionPaPerM,
            DefaultCeilingMm = Ducts.DefaultCeilingMm,
            ReturnAirFraction = System.ReturnAirPercent / 100,
            MinUnitRoomM2 = System.MinUnitRoomM2,
            Basis = this,
            Zoned = !System.SystemType.Contains(PerRoomMarker, StringComparison.OrdinalIgnoreCase),
        };
    }
}
