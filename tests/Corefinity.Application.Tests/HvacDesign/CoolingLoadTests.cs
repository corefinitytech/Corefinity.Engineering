using Corefinity.Application.HvacDesign;

namespace Corefinity.Application.Tests.HvacDesign;

public sealed class CoolingLoadTests
{
    /// <summary>A complete basis for a hot, humid site. Test values, not a real station's design data.</summary>
    internal static DesignBasisDocument CompleteBasis(LoadBasis? loads = null) => DesignBasisDocument.Default with
    {
        Climate = DesignBasisDocument.Default.Climate with
        {
            Location = "Test site",
            LatitudeDeg = 25.3,
            LongitudeDeg = 51.5,
            UtcOffsetHours = 3,
            ElevationM = 10,
            CoolingDryBulbC = 46,
            CoolingCoincidentWetBulbC = 24,
            DailyRangeK = 10,
            HeatingDryBulbC = 10,
            TauB = 0.6,
            TauD = 1.8,
        },
        Envelope = new EnvelopeBasis(0.45, 0.3, 2.0, 0.25, 40, "Test values"),
        Loads = loads ?? LoadBasis.Default,
    };

    [Fact]
    public void Psychrometrics_MatchTheAshraeTables()
    {
        // ASHRAE Fundamentals, thermodynamic properties of water: saturation pressure at 25 °C is 3.1699 kPa
        // (Hyland–Wexler gives 3.1692, within 0.03 %).
        Assert.InRange(Psychrometrics.SaturationPressureKpa(25), 3.168, 3.171);
        Assert.Equal(101.325, Psychrometrics.PressureKpa(0), 3);

        // Psychrometric chart: 35 °C dry bulb, 24 °C wet bulb ≈ 14.3 g/kg; 24 °C at 50 % ≈ 9.3 g/kg.
        Assert.InRange(Psychrometrics.HumidityRatio(35, 24, 101.325), 0.0140, 0.0146);
        Assert.InRange(Psychrometrics.HumidityRatioFromRh(24, 50, 101.325), 0.0091, 0.0095);
    }

    [Fact]
    public void Sun_IsHighestAtSolarNoon_AndClearSkyBeamIsPlausible()
    {
        // 21 June, latitude 25.3: declination 23.45°, noon altitude 90 − (25.3 − 23.45) = 88.15°.
        var hours = Enumerable.Range(1, 24).Select(h => Solar.At(25.3, 51.5, 3, 172, h, 0.6, 1.8)).ToList();
        var noon = Enumerable.Range(0, 24).Select(h => Solar.At(25.3, 51.5, 3, 172, 9 + (h / 8.0), 0.6, 1.8)).Max(s => s.AltitudeDeg);

        Assert.InRange(noon, 87.5, 88.2);
        Assert.All(hours.Take(4), s => Assert.Equal(0, s.BeamNormal));
        Assert.InRange(hours.Max(s => s.BeamNormal), 700, 1000);
        Assert.InRange(hours.Max(s => s.OnHorizontal()), 850, 1150);

        // Morning sun is in the east: an east wall gets beam, a west wall none.
        var morning = hours[7];
        Assert.True(morning.OnVertical(90, 0.2).Beam > 300);
        Assert.Equal(0, morning.OnVertical(270, 0.2).Beam);
    }

    [Fact]
    public void ClearSkyIrradiance_MatchesThePublishedNoonValues_ForDoha()
    {
        // ASHRAE 2021 climatic design conditions, Doha Intl (WMO 411700), July: τb 0.686, τd 1.592; beam normal at
        // noon 666 W/m², diffuse horizontal at noon 269 W/m². 25.261 N, 51.565 E, UTC+3; 21 July is day 202.
        var noon = Enumerable.Range(0, 121).Select(i => Solar.At(25.261, 51.565, 3, 202, 11 + (i / 60.0), 0.686, 1.592)).MaxBy(s => s.AltitudeDeg);

        Assert.InRange(noon.BeamNormal, 656, 676);
        Assert.InRange(noon.DiffuseHorizontal, 262, 276);
    }

    [Fact]
    public void Convolution_KeepsTheDailyTotal_AndTheInstantaneousSeriesChangesNothing()
    {
        var input = Enumerable.Range(0, 24).Select(h => (double)(h * h)).ToArray();

        Assert.Equal(input, CoolingLoadCalculator.Convolve(input, LoadBasis.Instantaneous));
        Assert.Equal(input.Sum() * LoadBasis.BrickInsulatedBlockWall.Sum(), CoolingLoadCalculator.Convolve(input, LoadBasis.BrickInsulatedBlockWall).Sum(), 6);
        Assert.Equal(1, LoadBasis.BrickInsulatedBlockWall.Sum(), 2);
    }

    [Fact]
    public void InternalGains_OfAnInteriorRoom_AreTheLoad_WhenThereIsNoStorage()
    {
        var load = CoolingLoadCalculator.Calculate(CompleteBasis(), new RoomLoadInput(100, 10, 10, 10.8, [], 0, 0));

        // 10 people × 75 W + 100 m² × (10 + 10.8) W/m².
        Assert.Equal(750 + 1000 + 1080, load.SensibleW, 0);
        Assert.Equal(550, load.LatentW);
        Assert.Equal(0, load.WallsW + load.RoofW + load.GlassSolarW + load.GlassConductionW);
    }

    [Fact]
    public void AWestWindow_PeaksInTheAfternoon_AndAHeavyWallDelaysItsConduction()
    {
        var west = CoolingLoadCalculator.Calculate(CompleteBasis(), new RoomLoadInput(30, 0, 0, 0, [new LoadSurface(270, 0, 10)], 0, 0));
        Assert.InRange(west.PeakHour, 14, 18);
        Assert.True(west.GlassSolarW > 1000, $"{west.GlassSolarW} W through 10 m² of west glass");

        var east = new RoomLoadInput(30, 0, 0, 0, [new LoadSurface(90, 20, 0)], 0, 0);
        var light = CoolingLoadCalculator.Calculate(CompleteBasis(), east);
        var heavy = CoolingLoadCalculator.Calculate(CompleteBasis(LoadBasis.Default with { WallCts = LoadBasis.BrickInsulatedBlockWall }), east);
        Assert.True(heavy.PeakHour > light.PeakHour, $"heavy wall peaks at {heavy.PeakHour}, no storage at {light.PeakHour}");
        Assert.True(heavy.SensibleW < light.SensibleW);
    }

    [Fact]
    public void OutdoorAir_AddsSensibleAndLatentLoad_OnTheCoil()
    {
        var load = CoolingLoadCalculator.Calculate(CompleteBasis(), new RoomLoadInput(100, 10, 10, 10, [], 0, 85));

        // 85 L/s × 1.2072 × (46 − 24) K.
        Assert.Equal(85 * 1.2072 * 22, load.OutdoorAirSensibleW, 0);
        Assert.True(load.OutdoorAirLatentW > 0);
        Assert.Equal(load.SensibleW + load.LatentW + load.OutdoorAirSensibleW + load.OutdoorAirLatentW, load.CoilW);
        Assert.Equal(load.SensibleW / (1.2072 * 11), load.SupplyLps(24, 13), 6);
    }

    [Fact]
    public void TheBasis_SaysWhatALoadCalculationStillNeeds()
    {
        Assert.Contains("site latitude", DesignBasisDocument.Default.MissingForLoads());
        Assert.Contains(DesignBasisDocument.Default.MissingForLoads(), m => m.Contains("τb", StringComparison.Ordinal));
        Assert.Empty(CompleteBasis().MissingForLoads());
        Assert.Empty(CompleteBasis().Validate());
        Assert.NotEmpty((CompleteBasis() with { Loads = LoadBasis.Default with { WallCts = [0.5, 0.5] } }).Validate());
    }
}
