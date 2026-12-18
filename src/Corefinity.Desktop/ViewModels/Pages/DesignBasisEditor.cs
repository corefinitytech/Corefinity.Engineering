using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;

using Corefinity.Application.HvacDesign;
using Corefinity.Domain.Common;

namespace Corefinity.Desktop.ViewModels.Pages;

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
        EquipmentWM2);
}

/// <summary>
/// The design basis page (D-032): every input of the project's HVAC design, in the order a Basis of Design is written.
/// Numbers are edited as text so an empty box can mean "not entered yet".
/// </summary>
public sealed partial class DesignBasisEditor : ObservableObject
{
    public ObservableCollection<StandardRow> Standards { get; } = [];

    public ObservableCollection<SpaceTypeRow> SpaceTypes { get; } = [];

    public IReadOnlyList<string> SystemTypes { get; } = [DesignBasisDocument.AirHandlingUnitPerZone];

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
            Optional(CoolingWetBulb, "Cooling wet bulb"), Optional(DailyRange, "Daily range"), Optional(HeatingDryBulb, "Heating dry bulb"), ClimateSource.Trim()),
        new IndoorConditions(Required(IndoorCooling, "Indoor cooling"), Required(IndoorHumidity, "Indoor humidity"), Required(IndoorHeating, "Indoor heating"), IndoorBasis.Trim()),
        new EnvelopeBasis(Optional(WallU, "Wall U"), Optional(RoofU, "Roof U"), Optional(GlassU, "Glass U"), Optional(GlassShgc, "Glass SHGC"), Optional(WindowToWall, "Window-to-wall"), EnvelopeSource.Trim()),
        new SystemBasis(SystemType, Required(ReturnAir, "Return air"), Required(SupplyTerminal, "Supply terminal"), Required(ReturnTerminal, "Return terminal"),
            Required(ExhaustTerminal, "Exhaust terminal"), Required(MinUnitRoom, "Smallest room with a unit")),
        new DuctBasis(Required(Friction, "Friction rate"), Required(TrunkVelocity, "Trunk velocity"), Required(BranchVelocity, "Branch velocity"), Required(MaxDuctHeight, "Largest duct depth"),
            Required(DefaultCeiling, "Default ceiling"), Optional(CeilingVoid, "Ceiling void"), DuctMaterial.Trim(), DuctConstruction.Trim()),
        [.. SpaceTypes.Where(t => !string.IsNullOrWhiteSpace(t.Name)).Select(t => t.ToRule())]);

    private static string Text(double? value) => value?.ToString("0.###", CultureInfo.CurrentCulture) ?? string.Empty;

    private static double? Optional(string text, string what) =>
        string.IsNullOrWhiteSpace(text) ? null : Required(text, what);

    private static double Required(string text, string what) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out var value) && double.IsFinite(value)
            ? value
            : throw new DomainException($"{what}: enter a number.");
}
