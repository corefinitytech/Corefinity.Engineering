namespace Corefinity.Application.HvacDesign;

/// <summary>
/// The time series and gain splits of the Radiant Time Series method. A series is 24 values (fractions, summing to
/// 1): the share of an input that appears in this hour, one hour later, and so on. The defaults have no thermal
/// storage (all in the same hour), which overstates the peak: replace them with the ASHRAE Handbook—Fundamentals
/// (Chapter 18) series for the project's constructions and zone type.
/// </summary>
public sealed record LoadBasis(
    double SupplyAirC,
    double PeopleSensibleW,
    double PeopleLatentW,
    double PeopleRadiantFraction,
    double LightingRadiantFraction,
    double EquipmentRadiantFraction,
    double SurfaceAbsorptanceOverHo,
    double GroundReflectance,
    IReadOnlyList<double> WallCts,
    IReadOnlyList<double> RoofCts,
    IReadOnlyList<double> NonsolarRts,
    IReadOnlyList<double> SolarRts,
    string Source)
{
    /// <summary>All in the hour it happens: no storage, a conservative stand-in until the engineer enters series.</summary>
    public static IReadOnlyList<double> Instantaneous { get; } = [1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    /// <summary>
    /// Conduction series of a heavy wall: 100 mm face brick, 25 mm insulation, 100 mm lightweight concrete block,
    /// 20 mm drywall (U about 0.35 W/m²·K): periodic response factors from Spitler, Fisher and Pedersen (1997),
    /// "The Radiant Time Series Cooling Load Calculation Procedure", ASHRAE Transactions 103(2), wall type 10, Table 2,
    /// each divided by U.
    /// </summary>
    public static IReadOnlyList<double> BrickInsulatedBlockWall { get; } =
        [0.0038, 0.0051, 0.0253, 0.0635, 0.0916, 0.1031, 0.1030, 0.0963, 0.0864, 0.0754, 0.0646, 0.0545,
         0.0455, 0.0376, 0.0310, 0.0253, 0.0206, 0.0167, 0.0135, 0.0109, 0.0088, 0.0071, 0.0057, 0.0046];

    public static LoadBasis Default { get; } = new(
        SupplyAirC: 13,
        PeopleSensibleW: 75,
        PeopleLatentW: 55,
        PeopleRadiantFraction: 0.7,
        LightingRadiantFraction: 0.59,
        EquipmentRadiantFraction: 0.5,
        SurfaceAbsorptanceOverHo: 0.052,
        GroundReflectance: 0.2,
        WallCts: Instantaneous,
        RoofCts: Instantaneous,
        NonsolarRts: Instantaneous,
        SolarRts: Instantaneous,
        Source: "People 75 W sensible and 55 W latent each (moderately active office work, ASHRAE Fundamentals). Radiant fractions from Spitler, Fisher and Pedersen (1997) Table 1 (people 0.7, recessed lights vented to return 0.59, equipment 0.2 to 0.8: 0.5 used). α/ho 0.052 m²·K/W (dark surface). Series: none entered, no thermal storage assumed (conservative).");

    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();
        void Series(IReadOnlyList<double> s, string what)
        {
            if (s.Count != 24 || s.Any(v => v < 0 || !double.IsFinite(v)) || Math.Abs(s.Sum() - 1) > 0.02)
            {
                problems.Add($"{what} must be 24 non-negative fractions adding up to 1 (or 24 percentages adding up to 100).");
            }
        }

        Series(WallCts, "Wall conduction time series");
        Series(RoofCts, "Roof conduction time series");
        Series(NonsolarRts, "Nonsolar radiant time series");
        Series(SolarRts, "Solar radiant time series");
        if (SupplyAirC is < 5 or > 20) problems.Add("Supply air temperature must be between 5 and 20 °C.");
        if (PeopleSensibleW is < 0 or > 300 || PeopleLatentW is < 0 or > 400) problems.Add("Heat per person must be between 0 and 300 W sensible, 400 W latent.");
        foreach (var f in new[] { PeopleRadiantFraction, LightingRadiantFraction, EquipmentRadiantFraction, GroundReflectance })
        {
            if (f is < 0 or > 1) problems.Add("Radiant fractions and ground reflectance must be between 0 and 1.");
        }

        if (SurfaceAbsorptanceOverHo is < 0 or > 0.1) problems.Add("α/ho must be between 0 and 0.1.");
        return problems.Distinct().ToList();
    }
}

/// <summary>One exterior surface of a room for the load: facing (degrees from north, clockwise), opaque and glazed area.</summary>
public sealed record LoadSurface(double AzimuthDeg, double OpaqueAreaM2, double GlassAreaM2);

/// <summary>What a room brings to its load calculation.</summary>
public sealed record RoomLoadInput(double AreaM2, double People, double LightingWM2, double EquipmentWM2, IReadOnlyList<LoadSurface> Walls, double RoofAreaM2, double OutdoorAirLps);

/// <summary>
/// The room's design cooling load at its peak hour (local standard time, hour ending) on the design day, by
/// component, and the load on the cooling coil once the outdoor air is added.
/// </summary>
public sealed record RoomLoad(
    int PeakHour,
    double SensibleW,
    double LatentW,
    double WallsW,
    double RoofW,
    double GlassConductionW,
    double GlassSolarW,
    double PeopleW,
    double LightingW,
    double EquipmentW,
    double OutdoorAirSensibleW,
    double OutdoorAirLatentW)
{
    public double CoilW => SensibleW + LatentW + OutdoorAirSensibleW + OutdoorAirLatentW;

    /// <summary>Supply air that removes the room's sensible load at the supply-to-room temperature difference.</summary>
    public double SupplyLps(double roomC, double supplyC) => SensibleW / (AirDensityCp * Math.Max(1, roomC - supplyC));

    /// <summary>ρ·cp of air, W per (L/s·K): 1.2 kg/m³ × 1.006 kJ/kg·K.</summary>
    public const double AirDensityCp = 1.2072;
}

/// <summary>
/// Cooling loads by the Radiant Time Series method (ASHRAE Handbook—Fundamentals, Nonresidential Cooling and Heating
/// Load Calculations): hourly outdoor temperature from the design dry bulb and daily range, clear-sky solar on each
/// surface (ASHRAE clear-sky model with the site's τb and τd), sol-air temperatures, conduction through walls and roof
/// spread by conduction time series, and the radiant part of every gain spread by radiant time series. Pure and
/// deterministic. Infiltration is not included (pressurized building); gains are taken at full value every hour.
/// </summary>
public static class CoolingLoadCalculator
{
    /// <summary>ASHRAE fraction of the daily range below the design dry bulb, hours 1 to 24.</summary>
    public static IReadOnlyList<double> DailyRangeFraction { get; } =
        [0.87, 0.92, 0.96, 0.99, 1.00, 0.98, 0.93, 0.84, 0.71, 0.56, 0.39, 0.23, 0.11, 0.03, 0.00, 0.03, 0.10, 0.21, 0.34, 0.47, 0.58, 0.68, 0.76, 0.82];

    /// <summary>Wall and roof conduction radiant fractions (Spitler, Fisher and Pedersen 1997, Table 1).</summary>
    public const double WallRadiantFraction = 0.63;

    public const double RoofRadiantFraction = 0.84;

    /// <summary>Glass conduction is split as for walls (absorbed fenestration gain, same source).</summary>
    public const double GlassRadiantFraction = 0.63;

    /// <summary>Long-wave correction of a horizontal surface, ε·ΔR/ho (K).</summary>
    public const double HorizontalLongWaveK = 3.9;

    /// <summary>What the design basis still lacks for this calculation; empty when it can run.</summary>
    public static IReadOnlyList<string> Missing(DesignBasisDocument basis)
    {
        ArgumentNullException.ThrowIfNull(basis);
        return basis.MissingForLoads();
    }

    public static RoomLoad Calculate(DesignBasisDocument basis, RoomLoadInput room)
    {
        ArgumentNullException.ThrowIfNull(basis);
        ArgumentNullException.ThrowIfNull(room);
        var c = basis.Climate;
        var e = basis.Envelope;
        var b = basis.Loads ?? LoadBasis.Default;
        if (Missing(basis).Count > 0)
        {
            throw new InvalidOperationException("The design basis is not complete for a load calculation.");
        }

        var ti = basis.Indoor.CoolingC;
        var month = c.DesignMonth ?? (c.LatitudeDeg >= 0 ? 7 : 1);
        var day = new DateTime(2025, month, 21, 0, 0, 0, DateTimeKind.Unspecified).DayOfYear;
        var outdoor = Enumerable.Range(1, 24).Select(h => c.CoolingDryBulbC!.Value - (c.DailyRangeK!.Value * DailyRangeFraction[h - 1])).ToArray();
        var sun = Enumerable.Range(1, 24).Select(h => Solar.At(c.LatitudeDeg!.Value, c.LongitudeDeg!.Value, c.UtcOffsetHours!.Value, day, h, c.TauB!.Value, c.TauD!.Value)).ToArray();

        var walls = new double[24];
        var glassConduction = new double[24];
        var glassBeam = new double[24];
        var glassDiffuse = new double[24];
        foreach (var w in room.Walls)
        {
            var input = new double[24];
            for (var h = 0; h < 24; h++)
            {
                var (beam, diffuse) = sun[h].OnVertical(w.AzimuthDeg, b.GroundReflectance);
                input[h] = e.WallU!.Value * w.OpaqueAreaM2 * (outdoor[h] + (b.SurfaceAbsorptanceOverHo * (beam + diffuse)) - ti);
                glassConduction[h] += e.GlassU!.Value * w.GlassAreaM2 * (outdoor[h] - ti);
                glassBeam[h] += e.GlassShgc!.Value * w.GlassAreaM2 * beam;
                glassDiffuse[h] += e.GlassShgc!.Value * w.GlassAreaM2 * diffuse;
            }

            Add(walls, Convolve(input, b.WallCts));
        }

        var roofInput = new double[24];
        for (var h = 0; h < 24; h++)
        {
            var global = sun[h].OnHorizontal();
            roofInput[h] = e.RoofU!.Value * room.RoofAreaM2 * (outdoor[h] + (b.SurfaceAbsorptanceOverHo * global) - HorizontalLongWaveK - ti);
        }

        var roof = Convolve(roofInput, b.RoofCts);
        var people = Constant(room.People * b.PeopleSensibleW);
        var lighting = Constant(room.LightingWM2 * room.AreaM2);
        var equipment = Constant(room.EquipmentWM2 * room.AreaM2);

        var load = new Dictionary<string, double[]>
        {
            ["walls"] = Split(walls, WallRadiantFraction, b.NonsolarRts),
            ["roof"] = Split(roof, RoofRadiantFraction, b.NonsolarRts),
            ["glassConduction"] = Split(glassConduction, GlassRadiantFraction, b.NonsolarRts),
            ["glassSolar"] = Sum(Convolve(glassBeam, b.SolarRts), Convolve(glassDiffuse, b.NonsolarRts)),
            ["people"] = Split(people, b.PeopleRadiantFraction, b.NonsolarRts),
            ["lighting"] = Split(lighting, b.LightingRadiantFraction, b.NonsolarRts),
            ["equipment"] = Split(equipment, b.EquipmentRadiantFraction, b.NonsolarRts),
        };
        var total = Enumerable.Range(0, 24).Select(h => load.Values.Sum(v => v[h])).ToArray();
        var peak = Array.IndexOf(total, total.Max());

        var pressure = Psychrometrics.PressureKpa(c.ElevationM ?? 0);
        var wo = Psychrometrics.HumidityRatio(c.CoolingDryBulbC!.Value, c.CoolingCoincidentWetBulbC!.Value, pressure);
        var wi = Psychrometrics.HumidityRatioFromRh(ti, basis.Indoor.CoolingRhPercent, pressure);
        var oaM3s = room.OutdoorAirLps / 1000;
        return new RoomLoad(
            peak + 1,
            Math.Round(total[peak]),
            Math.Round(room.People * b.PeopleLatentW),
            Math.Round(load["walls"][peak]),
            Math.Round(load["roof"][peak]),
            Math.Round(load["glassConduction"][peak]),
            Math.Round(load["glassSolar"][peak]),
            Math.Round(load["people"][peak]),
            Math.Round(load["lighting"][peak]),
            Math.Round(load["equipment"][peak]),
            Math.Round(RoomLoad.AirDensityCp * room.OutdoorAirLps * (c.CoolingDryBulbC!.Value - ti)),
            Math.Round(Math.Max(0, 3010 * oaM3s * (wo - wi) * 1000)));
    }

    /// <summary>q(h) = Σ series[j] · input(h − j), the 24 hours repeating (steady periodic).</summary>
    public static double[] Convolve(IReadOnlyList<double> input, IReadOnlyList<double> series)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(series);
        var output = new double[24];
        for (var h = 0; h < 24; h++)
        {
            for (var j = 0; j < 24; j++)
            {
                output[h] += series[j] * input[((h - j) % 24 + 24) % 24];
            }
        }

        return output;
    }

    private static double[] Split(double[] gain, double radiantFraction, IReadOnlyList<double> rts) =>
        Sum(gain.Select(g => g * (1 - radiantFraction)).ToArray(), Convolve(gain.Select(g => g * radiantFraction).ToArray(), rts));

    private static double[] Constant(double value) => Enumerable.Repeat(value, 24).ToArray();

    private static double[] Sum(double[] a, double[] b) => a.Zip(b, (x, y) => x + y).ToArray();

    private static void Add(double[] into, double[] from)
    {
        for (var i = 0; i < 24; i++)
        {
            into[i] += from[i];
        }
    }
}

/// <summary>Sun position and clear-sky irradiance for one hour (ASHRAE Handbook—Fundamentals, Climatic Design Information).</summary>
public readonly record struct Solar(double AltitudeDeg, double AzimuthFromSouthDeg, double BeamNormal, double DiffuseHorizontal)
{
    private const double Rad = Math.PI / 180;

    /// <param name="latitudeDeg">North positive.</param>
    /// <param name="longitudeDeg">East positive.</param>
    /// <param name="utcOffsetHours">The site's standard time zone, east positive (Qatar +3).</param>
    /// <param name="dayOfYear">1 to 365.</param>
    /// <param name="hour">Local standard time, 1 to 24.</param>
    /// <param name="tauB">Clear-sky beam optical depth.</param>
    /// <param name="tauD">Clear-sky diffuse optical depth.</param>
    public static Solar At(double latitudeDeg, double longitudeDeg, double utcOffsetHours, int dayOfYear, double hour, double tauB, double tauD)
    {
        var gamma = 360.0 * (dayOfYear - 1) / 365 * Rad;
        var equationOfTime = 2.2918 * (0.0075 + (0.1868 * Math.Cos(gamma)) - (3.2077 * Math.Sin(gamma)) - (1.4615 * Math.Cos(2 * gamma)) - (4.089 * Math.Sin(2 * gamma)));
        var apparentSolarTime = hour + (equationOfTime / 60) + ((longitudeDeg - (15 * utcOffsetHours)) / 15);
        var hourAngle = 15 * (apparentSolarTime - 12) * Rad;
        var declination = 23.45 * Math.Sin(360.0 * (dayOfYear + 284) / 365 * Rad) * Rad;
        var latitude = latitudeDeg * Rad;
        var sinAltitude = (Math.Cos(latitude) * Math.Cos(declination) * Math.Cos(hourAngle)) + (Math.Sin(latitude) * Math.Sin(declination));
        var altitude = Math.Asin(Math.Clamp(sinAltitude, -1, 1));
        var cosAltitude = Math.Cos(altitude);
        var sinAzimuth = Math.Sin(hourAngle) * Math.Cos(declination) / Math.Max(cosAltitude, 1e-9);
        var cosAzimuth = ((Math.Cos(hourAngle) * Math.Cos(declination) * Math.Sin(latitude)) - (Math.Sin(declination) * Math.Cos(latitude))) / Math.Max(cosAltitude, 1e-9);
        var azimuth = Math.Atan2(sinAzimuth, cosAzimuth) / Rad;
        var altitudeDeg = altitude / Rad;
        if (altitudeDeg <= 0)
        {
            return new Solar(altitudeDeg, azimuth, 0, 0);
        }

        var extraterrestrial = 1367 * (1 + (0.033 * Math.Cos(360.0 * (dayOfYear - 3) / 365 * Rad)));
        var airMass = 1 / (sinAltitude + (0.50572 * Math.Pow(6.07995 + altitudeDeg, -1.6364)));
        var ab = 1.454 - (0.406 * tauB) - (0.268 * tauD) + (0.021 * tauB * tauD);
        var ad = 0.507 + (0.205 * tauB) - (0.080 * tauD) - (0.190 * tauB * tauD);
        return new Solar(altitudeDeg, azimuth, extraterrestrial * Math.Exp(-tauB * Math.Pow(airMass, ab)), extraterrestrial * Math.Exp(-tauD * Math.Pow(airMass, ad)));
    }

    /// <summary>Beam, and diffuse plus ground-reflected, irradiance on a vertical surface facing the azimuth (from north, clockwise).</summary>
    public (double Beam, double Diffuse) OnVertical(double surfaceAzimuthFromNorthDeg, double groundReflectance)
    {
        if (AltitudeDeg <= 0)
        {
            return (0, 0);
        }

        var surfaceFromSouth = surfaceAzimuthFromNorthDeg - 180;
        var cosIncidence = Math.Cos(AltitudeDeg * Rad) * Math.Cos((AzimuthFromSouthDeg - surfaceFromSouth) * Rad);
        var beam = BeamNormal * Math.Max(0, cosIncidence);
        var y = Math.Max(0.45, 0.55 + (0.437 * cosIncidence) + (0.313 * cosIncidence * cosIncidence));
        var ground = ((BeamNormal * Math.Sin(AltitudeDeg * Rad)) + DiffuseHorizontal) * groundReflectance * 0.5;
        return (beam, (DiffuseHorizontal * y) + ground);
    }

    /// <summary>Global irradiance on a horizontal surface.</summary>
    public double OnHorizontal() => AltitudeDeg <= 0 ? 0 : (BeamNormal * Math.Sin(AltitudeDeg * Rad)) + DiffuseHorizontal;
}

/// <summary>Moist air properties (ASHRAE Handbook—Fundamentals, Psychrometrics; SI).</summary>
public static class Psychrometrics
{
    /// <summary>Standard atmospheric pressure at an elevation, kPa.</summary>
    public static double PressureKpa(double elevationM) => 101.325 * Math.Pow(1 - (2.25577e-5 * elevationM), 5.2559);

    /// <summary>Saturation pressure over liquid water (Hyland and Wexler), kPa, for 0 to 200 °C.</summary>
    public static double SaturationPressureKpa(double tC)
    {
        var t = tC + 273.15;
        var ln = (-5.8002206e3 / t) + 1.3914993 - (4.8640239e-2 * t) + (4.1764768e-5 * t * t) - (1.4452093e-8 * t * t * t) + (6.5459673 * Math.Log(t));
        return Math.Exp(ln) / 1000;
    }

    /// <summary>Humidity ratio (kg/kg) from dry bulb and thermodynamic wet bulb.</summary>
    public static double HumidityRatio(double dryBulbC, double wetBulbC, double pressureKpa)
    {
        var pws = SaturationPressureKpa(wetBulbC);
        var wsStar = 0.621945 * pws / (pressureKpa - pws);
        return (((2501 - (2.326 * wetBulbC)) * wsStar) - (1.006 * (dryBulbC - wetBulbC))) / (2501 + (1.86 * dryBulbC) - (4.186 * wetBulbC));
    }

    public static double HumidityRatioFromRh(double dryBulbC, double rhPercent, double pressureKpa)
    {
        var pw = rhPercent / 100 * SaturationPressureKpa(dryBulbC);
        return 0.621945 * pw / (pressureKpa - pw);
    }
}
