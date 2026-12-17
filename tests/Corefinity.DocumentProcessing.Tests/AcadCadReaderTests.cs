using Corefinity.Contracts.Cad;
using Corefinity.DocumentProcessing.Cad;

namespace Corefinity.DocumentProcessing.Tests;

public sealed class AcadCadReaderTests
{
    private static CadLayout ReadSample() =>
        new AcadCadReader().Read(RepositoryPaths.Sample("drawings", "hvac-level1-plan.dwg"), TestContext.Current.CancellationToken);

    [Fact]
    public void SamplePlan_HasItsBlocks_WithPositionsInMillimetres_AndTagAttributes()
    {
        var layout = ReadSample();

        Assert.Equal("millimetres", layout.Units);
        var ahu = Assert.Single(layout.Blocks, b => b.Name == "AHU");
        Assert.Equal(("M-EQPM", 3000d, 10000d), (ahu.Layer, ahu.Position.X, ahu.Position.Y));
        Assert.Equal("AHU-01", ahu.Attributes["TAG"]);
        Assert.Equal(8, layout.Blocks.Count(b => b.Name == "SUPPLY DIFFUSER 600x600"));
        Assert.Equal(3, layout.Blocks.Count(b => b.Name == "RETURN GRILLE 600x300"));
        Assert.All(layout.Blocks.Where(b => b.Name == "FCU"), f => Assert.Equal(90, f.RotationDegrees, 6));
    }

    [Fact]
    public void SamplePlan_HasDuctLines_AndTexts()
    {
        var layout = ReadSample();

        Assert.Equal(9, layout.Polylines.Count(p => p.Layer == "M-DUCT-SUPPLY"));
        var back = Assert.Single(layout.Polylines, p => p.Layer == "M-DUCT-RETURN");
        Assert.Equal(3, back.Points.Count);
        Assert.Contains(layout.Labels, l => l.Text == "FCU-01" && l.Layer == "M-TAG");
    }

    [Fact]
    public void NotADrawing_IsRefused()
    {
        var path = Path.Combine(Path.GetTempPath(), $"not-a-drawing-{Guid.NewGuid():N}.dwg");
        File.WriteAllText(path, "hello");
        try
        {
            Assert.Throws<CadReadException>(() => new AcadCadReader().Read(path, TestContext.Current.CancellationToken));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
