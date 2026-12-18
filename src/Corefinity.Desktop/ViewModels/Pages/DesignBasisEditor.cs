using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;

using Corefinity.Application.HvacDesign;
using Corefinity.Domain.Common;

namespace Corefinity.Desktop.ViewModels.Pages;

/// <summary>A named 24-hour series to fill a series box with.</summary>
public sealed record SeriesPreset(string Name, IReadOnlyList<double> Values);

/// <summary>One editable row of the standards table.</summary>
public sealed partial class StandardRow : ObservableObject
{
    [ObservableProperty]
    private string _topic = string.Empty;

    [ObservableProperty]
    private string _reference = string.Empty;
}

/// <summary>One editable space type. Keywords are typed comma separated.</summary>
public sealed partial class SpaceTypeRow : ObservableObject
{
    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private string _keywords = string.Empty;

    [ObservableProperty]
    private bool _served = true;

    [ObservableProperty]
    private double _peopleRateLps;

    [ObservableProperty]
    private double _areaRateLpsM2;

    [ObservableProperty]
    private double _occupantsPer100M2;

    [ObservableProperty]
    private double _lightingWM2;

    [ObservableProperty]
    private double _equipmentWM2;

    [ObservableProperty]
    private double _coolingSupplyLpsM2;

    [ObservableProperty]
    private double _exhaustLpsM2;

    [ObservableProperty]
    private string _basis = string.Empty;

    [ObservableProperty]
    private bool _ownUnit;

    public static SpaceTypeRow From(RoomTypeRule rule) => new()
    {
        Name = rule.Name,
        Keywords = string.Join(", ", rule.Keywords),
        Served = rule.Served,
        PeopleRateLps = rule.PeopleRateLps,
        AreaRateLpsM2 = rule.AreaRateLpsM2,
        OccupantsPer100M2 = rule.OccupantsPer100M2,
        LightingWM2 = rule.LightingWM2,
        EquipmentWM2 = rule.EquipmentWM2,
        CoolingSupplyLpsM2 = rule.CoolingSupplyLpsM2,
        ExhaustLpsM2 = rule.ExhaustLpsM2,
        Basis = rule.Basis,
        OwnUnit = rule.OwnUnit,
    };

    public RoomTypeRule ToRule() => new(
        Name.Trim(),
        [.. Keywords.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)],
        Served,
        PeopleRateLps,
        AreaRateLpsM2,
        OccupantsPer100M2,
        CoolingSupplyLpsM2,
        ExhaustLpsM2,
        Basis.Trim(),
        LightingWM2,
        EquipmentWM2,
        OwnUnit);
}

/// <summary>
/// The design basis page (D-032): every input of the project's HVAC design, in the order a Basis of Design is written.
/// Numbers are edited as text so an empty box can mean "not entered yet".
/// </summary>
public sealed partial class DesignBasisEditor : ObservableObject
{
    public ObservableCollection<StandardRow> Standards { get; } = [];

    public ObservableCollection<SpaceTypeRow> SpaceTypes { get; } = [];

    public IReadOnlyList<string> SystemTypes { get; } = [DesignBasisDocument.AirHandlingUnitPerZone, DesignBasisDocument.AirHandlingUnitPerRoom];

    [ObservableProperty]
    private string _revisionInfo = "Default design basis, not yet saved for this project.";

    [ObservableProperty]
    private string _location = string.Empty;

    [ObservableProperty]
    private string _latitude = string.Empty;

    [ObservableProperty]
    private string _elevation = string.Empty;

    [ObservableProperty]
    private string _coolingDryBulb = string.Empty;

    [ObservableProperty]
    private string _coolingWetBulb = string.Empty;

    [ObservableProperty]
    private string _dailyRange = string.Empty;

    [ObservableProperty]
    private string _heatingDryBulb = string.Empty;

    [ObservableProperty]
    private string _climateSource = string.Empty;

    [ObservableProperty]
    private string _longitude = string.Empty;

    [ObservableProperty]
    private string _utcOffset = string.Empty;

    [ObservableProperty]
    private string _designMonth = string.Empty;

    [ObservableProperty]
    private string _tauB = string.Empty;

    [ObservableProperty]
    private string _tauD = string.Empty;

    [ObservableProperty]
    private string _supplyAirTemperature = string.Empty;

    [ObservableProperty]
    private string _peopleSensible = string.Empty;

    [ObservableProperty]
    private string _peopleLatent = string.Empty;

    [ObservableProperty]
    private string _peopleRadiant = string.Empty;

    [ObservableProperty]
    private string _lightingRadiant = string.Empty;

    [ObservableProperty]
    private string _equipmentRadiant = string.Empty;

    [ObservableProperty]
    private string _absorptanceOverHo = string.Empty;

    [ObservableProperty]
    private string _groundReflectance = string.Empty;

    [ObservableProperty]
    private string _wallCts = string.Empty;

    [ObservableProperty]
    private string _roofCts = string.Empty;

    [ObservableProperty]
    private string _nonsolarRts = string.Empty;

    [ObservableProperty]
    private string _solarRts = string.Empty;

    [ObservableProperty]
    private string _loadSource = string.Empty;

    [ObservableProperty]
    private SeriesPreset? _wallPreset;

    [ObservableProperty]
    private SeriesPreset? _roofPreset;

    [ObservableProperty]
    private SeriesPreset? _nonsolarPreset;

    [ObservableProperty]
    private SeriesPreset? _solarPreset;

    partial void OnWallPresetChanged(SeriesPreset? value) => ApplyPreset("wall", value);

    partial void OnRoofPresetChanged(SeriesPreset? value) => ApplyPreset("roof", value);

    partial void OnNonsolarPresetChanged(SeriesPreset? value) => ApplyPreset("nonsolar", value);

    partial void OnSolarPresetChanged(SeriesPreset? value) => ApplyPreset("solar", value);

    [ObservableProperty]
    private string _indoorCooling = string.Empty;

    [ObservableProperty]
    private string _indoorHumidity = string.Empty;

    [ObservableProperty]
    private string _indoorHeating = string.Empty;

    [ObservableProperty]
    private string _indoorBasis = string.Empty;

    [ObservableProperty]
    private string _wallU = string.Empty;

    [ObservableProperty]
    private string _roofU = string.Empty;

    [ObservableProperty]
    private string _glassU = string.Empty;

    [ObservableProperty]
    private string _glassShgc = string.Empty;

    [ObservableProperty]
    private string _windowToWall = string.Empty;

    [ObservableProperty]
    private string _envelopeSource = string.Empty;

    [ObservableProperty]
    private string _systemType = DesignBasisDocument.AirHandlingUnitPerZone;

    [ObservableProperty]
    private string _returnAir = string.Empty;

    [ObservableProperty]
    private string _supplyTerminal = string.Empty;

    [ObservableProperty]
    private string _returnTerminal = string.Empty;

    [ObservableProperty]
    private string _exhaustTerminal = string.Empty;

    [ObservableProperty]
    private string _minUnitRoom = string.Empty;

    [ObservableProperty]
    private string _friction = string.Empty;

    [ObservableProperty]
    private string _trunkVelocity = string.Empty;

    [ObservableProperty]
    private string _branchVelocity = string.Empty;

    [ObservableProperty]
    private string _maxDuctHeight = string.Empty;

    [ObservableProperty]
    private string _defaultCeiling = string.Empty;

    [ObservableProperty]
    private string _ceilingVoid = string.Empty;

    [ObservableProperty]
    private string _ductMaterial = string.Empty;

    [ObservableProperty]
    private string _ductConstruction = string.Empty;

    public void Load(DesignBasisDocument basis, int revision, string? by, DateTimeOffset? at)
    {
        ArgumentNullException.ThrowIfNull(basis);
        RevisionInfo = revision == 0
            ? "Default design basis, not yet saved for this project. Enter the site and envelope, check every value, then Save."
            : string.Create(CultureInfo.CurrentCulture, $"Revision {revision}, saved by {by} on {at?.ToLocalTime():g}.");
        Standards.Clear();
        foreach (var s in basis.Standards)
        {
            Standards.Add(new StandardRow { Topic = s.Topic, Reference = s.Reference });
        }

        Location = basis.Climate.Location;
        Latitude = Text(basis.Climate.LatitudeDeg);
        Elevation = Text(basis.Climate.ElevationM);
        CoolingDryBulb = Text(basis.Climate.CoolingDryBulbC);
        CoolingWetBulb = Text(basis.Climate.CoolingCoincidentWetBulbC);
        DailyRange = Text(basis.Climate.DailyRangeK);
        HeatingDryBulb = Text(basis.Climate.HeatingDryBulbC);
        ClimateSource = basis.Climate.Source;
        Longitude = Text(basis.Climate.LongitudeDeg);
        UtcOffset = Text(basis.Climate.UtcOffsetHours);
        DesignMonth = Text(basis.Climate.DesignMonth);
        TauB = Text(basis.Climate.TauB);
        TauD = Text(basis.Climate.TauD);
        var loads = basis.Loads ?? LoadBasis.Default;
        SupplyAirTemperature = Text(loads.SupplyAirC);
        PeopleSensible = Text(loads.PeopleSensibleW);
        PeopleLatent = Text(loads.PeopleLatentW);
        PeopleRadiant = Text(loads.PeopleRadiantFraction);
        LightingRadiant = Text(loads.LightingRadiantFraction);
        EquipmentRadiant = Text(loads.EquipmentRadiantFraction);
        AbsorptanceOverHo = Text(loads.SurfaceAbsorptanceOverHo);
        GroundReflectance = Text(loads.GroundReflectance);
        WallCts = SeriesText(loads.WallCts);
        RoofCts = SeriesText(loads.RoofCts);
        NonsolarRts = SeriesText(loads.NonsolarRts);
        SolarRts = SeriesText(loads.SolarRts);
        LoadSource = loads.Source;
        IndoorCooling = Text(basis.Indoor.CoolingC);
        IndoorHumidity = Text(basis.Indoor.CoolingRhPercent);
        IndoorHeating = Text(basis.Indoor.HeatingC);
        IndoorBasis = basis.Indoor.Basis;
        WallU = Text(basis.Envelope.WallU);
        RoofU = Text(basis.Envelope.RoofU);
        GlassU = Text(basis.Envelope.GlassU);
        GlassShgc = Text(basis.Envelope.GlassShgc);
        WindowToWall = Text(basis.Envelope.WindowToWallPercent);
        EnvelopeSource = basis.Envelope.Source;
        SystemType = basis.System.SystemType;
        ReturnAir = Text(basis.System.ReturnAirPercent);
        SupplyTerminal = Text(basis.System.SupplyTerminalLps);
        ReturnTerminal = Text(basis.System.ReturnTerminalLps);
        ExhaustTerminal = Text(basis.System.ExhaustTerminalLps);
        MinUnitRoom = Text(basis.System.MinUnitRoomM2);
        Friction = Text(basis.Ducts.FrictionPaPerM);
        TrunkVelocity = Text(basis.Ducts.TrunkMaxVelocityMps);
        BranchVelocity = Text(basis.Ducts.BranchMaxVelocityMps);
        MaxDuctHeight = Text(basis.Ducts.MaxDuctHeightMm);
        DefaultCeiling = Text(basis.Ducts.DefaultCeilingMm);
        CeilingVoid = Text(basis.Ducts.CeilingVoidMm);
        DuctMaterial = basis.Ducts.Material;
        DuctConstruction = basis.Ducts.Construction;
        SpaceTypes.Clear();
        foreach (var t in basis.SpaceTypes)
        {
            SpaceTypes.Add(SpaceTypeRow.From(t));
        }
    }

    /// <summary>The basis as entered. Throws <see cref="DomainException"/> naming a box that is not a number.</summary>
    public DesignBasisDocument ToDocument() => new(
        [.. Standards.Where(s => !string.IsNullOrWhiteSpace(s.Topic)).Select(s => new StandardReference(s.Topic.Trim(), s.Reference?.Trim() ?? string.Empty))],
        new SiteClimate(Location.Trim(), Optional(Latitude, "Latitude"), Optional(Elevation, "Elevation"), Optional(CoolingDryBulb, "Cooling dry bulb"),
            Optional(CoolingWetBulb, "Cooling wet bulb"), Optional(DailyRange, "Daily range"), Optional(HeatingDryBulb, "Heating dry bulb"), ClimateSource.Trim(),
            Optional(Longitude, "Longitude"), Optional(UtcOffset, "Time zone"), Optional(DesignMonth, "Design month") is { } m ? (int)Math.Round(m) : null,
            Optional(TauB, "τb"), Optional(TauD, "τd")),
        new IndoorConditions(Required(IndoorCooling, "Indoor cooling"), Required(IndoorHumidity, "Indoor humidity"), Required(IndoorHeating, "Indoor heating"), IndoorBasis.Trim()),
        new EnvelopeBasis(Optional(WallU, "Wall U"), Optional(RoofU, "Roof U"), Optional(GlassU, "Glass U"), Optional(GlassShgc, "Glass SHGC"), Optional(WindowToWall, "Window-to-wall"), EnvelopeSource.Trim()),
        new SystemBasis(SystemType, Required(ReturnAir, "Return air"), Required(SupplyTerminal, "Supply terminal"), Required(ReturnTerminal, "Return terminal"),
            Required(ExhaustTerminal, "Exhaust terminal"), Required(MinUnitRoom, "Smallest room with a unit")),
        new DuctBasis(Required(Friction, "Friction rate"), Required(TrunkVelocity, "Trunk velocity"), Required(BranchVelocity, "Branch velocity"), Required(MaxDuctHeight, "Largest duct depth"),
            Required(DefaultCeiling, "Default ceiling"), Optional(CeilingVoid, "Ceiling void"), DuctMaterial.Trim(), DuctConstruction.Trim()),
        [.. SpaceTypes.Where(t => !string.IsNullOrWhiteSpace(t.Name)).Select(t => t.ToRule())],
        new LoadBasis(Required(SupplyAirTemperature, "Supply air temperature"), Required(PeopleSensible, "Sensible heat per person"), Required(PeopleLatent, "Latent heat per person"),
            Required(PeopleRadiant, "People radiant fraction"), Required(LightingRadiant, "Lighting radiant fraction"), Required(EquipmentRadiant, "Equipment radiant fraction"),
            Required(AbsorptanceOverHo, "α/ho"), Required(GroundReflectance, "Ground reflectance"),
            Series(WallCts, "Wall conduction time series"), Series(RoofCts, "Roof conduction time series"), Series(NonsolarRts, "Nonsolar radiant time series"), Series(SolarRts, "Solar radiant time series"),
            LoadSource.Trim()));

    /// <summary>Presets for a conduction or radiant series box.</summary>
    public IReadOnlyList<SeriesPreset> SeriesPresets { get; } =
    [
        new("No storage (conservative)", LoadBasis.Instantaneous),
        new("Heavy wall: brick, 25 mm insulation, block (Spitler et al. 1997)", LoadBasis.BrickInsulatedBlockWall),
    ];

    public void ApplyPreset(string target, SeriesPreset? preset)
    {
        if (preset is null)
        {
            return;
        }

        var text = SeriesText(preset.Values);
        switch (target)
        {
            case "wall": WallCts = text; break;
            case "roof": RoofCts = text; break;
            case "nonsolar": NonsolarRts = text; break;
            case "solar": SolarRts = text; break;
        }
    }

    /// <summary>Percentages, the way the ASHRAE tables print them.</summary>
    private static string SeriesText(IReadOnlyList<double> series) => string.Join(" ", series.Select(v => (v * 100).ToString("0.##", CultureInfo.InvariantCulture)));

    /// <summary>24 numbers separated by spaces, commas or semicolons; percentages (summing to about 100) or fractions.</summary>
    private static double[] Series(string text, string what)
    {
        var parts = text.Split([' ', ',', ';', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        var values = new double[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]))
            {
                throw new DomainException($"{what}: '{parts[i]}' is not a number.");
            }
        }

        if (values.Length != 24)
        {
            throw new DomainException($"{what}: enter 24 values (found {values.Length}).");
        }

        return values.Sum() > 1.5 ? [.. values.Select(v => v / 100)] : values;
    }

    private static string Text(double? value) => value?.ToString("0.###", CultureInfo.CurrentCulture) ?? string.Empty;

    private static double? Optional(string text, string what) =>
        string.IsNullOrWhiteSpace(text) ? null : Required(text, what);

    private static double Required(string text, string what) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out var value) && double.IsFinite(value)
            ? value
            : throw new DomainException($"{what}: enter a number.");
}
