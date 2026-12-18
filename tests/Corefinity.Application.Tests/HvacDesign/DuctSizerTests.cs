using Corefinity.Application.HvacDesign;

namespace Corefinity.Application.Tests.HvacDesign;

public sealed class DuctSizerTests
{
    [Fact]
    public void RoundFriction_MatchesTheAshraeFrictionChart()
    {
        // ASHRAE Fundamentals friction chart (galvanized, standard air): 1000 L/s in a 400 mm round duct is about
        // 8 m/s and 1.6 Pa/m.
        Assert.Equal(1.63, DuctSizer.RoundFriction(1000, 400), 2);
    }

    [Fact]
    public void EquivalentDiameter_FollowsHuebscher()
    {
        // ASHRAE Fundamentals table of equivalent diameters: 250 × 250 → 273 mm; 400 × 200 → 305 mm.
        Assert.Equal(273, DuctSizer.EquivalentDiameter(250, 250), 0);
        Assert.Equal(305, DuctSizer.EquivalentDiameter(400, 200), 0);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(500)]
    [InlineData(1500)]
    [InlineData(3000)]
    public void Size_KeepsFrictionAndVelocityWithinTheDesignLimits(double flow)
    {
        var size = DuctSizer.Size(flow, 0.8, 7.5, 600);

        Assert.InRange(size.FrictionPaPerM, 0, 0.8);
        Assert.InRange(size.VelocityMps, 0, 7.5);
        Assert.Equal(0, size.WidthMm % 50);
        Assert.InRange(size.WidthMm / size.HeightMm, 1, 4);
        Assert.Equal("equal friction", size.Basis);
    }

    [Fact]
    public void Size_IsTheSmallestThatWorks_SoMoreAirNeverGetsASmallerDuct()
    {
        double[] flows = [200, 400, 800, 1600];
        var sizes = flows.Select(q => DuctSizer.Size(q, 0.8, 7.5, 600)).ToList();

        Assert.True(sizes.Zip(sizes.Skip(1), (a, b) => b.WidthMm * b.HeightMm >= a.WidthMm * a.HeightMm).All(x => x));

        // 50 mm narrower at the same height would break a limit.
        var size = sizes[2];
        var narrower = size.WidthMm - 50;
        Assert.True(narrower < size.HeightMm
            || DuctSizer.RoundFriction(800, DuctSizer.EquivalentDiameter(narrower, size.HeightMm)) > 0.8
            || 0.8 / (narrower / 1000 * size.HeightMm / 1000) > 7.5);
    }

    [Fact]
    public void Size_ReportsWhenTheCeilingVoidIsTooShallow()
    {
        var size = DuctSizer.Size(6000, 0.8, 7.5, 200);

        Assert.Equal(200, size.HeightMm);
        Assert.Contains("ceiling void", size.Basis, StringComparison.Ordinal);
    }
}
