using Corefinity.Application.HvacBuild;
using Corefinity.Contracts.Cad;
using Corefinity.Domain.Common;
using Corefinity.Domain.HvacBuild;

namespace Corefinity.Application.Tests.HvacBuild;

public sealed class BuildPlannerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 18, 0, 0, TimeSpan.Zero);
    private static readonly ProjectId Project = ProjectId.New();

    private static BuildRule Equipment(string block, string? prefix = null) =>
        BuildRule.Create(Project, new BuildRuleSpec(BuildElementKind.Equipment, block, "M_AHU", "Type 1", null, 0, null, null, null, prefix), "me", Now);

    private static BuildRule Terminal(string block) =>
        BuildRule.Create(Project, new BuildRuleSpec(BuildElementKind.AirTerminal, block, "M_Supply Diffuser", "600x600", null, 2700, null, null, null, null), "me", Now);

    private static BuildRule Duct(string layer) =>
        BuildRule.Create(Project, new BuildRuleSpec(BuildElementKind.Duct, layer, null, "Radius Elbows / Tees", "Supply Air", 3000, 400, 300, null, null), "me", Now);

    private static CadLayout Layout(IReadOnlyList<CadBlock>? blocks = null, IReadOnlyList<CadPolyline>? lines = null, IReadOnlyList<CadLabel>? labels = null) =>
        new("plan.dwg", "millimetres", 1, blocks ?? [], lines ?? [], labels ?? [], []);

    private static CadBlock Block(string name, double x, double y, string? tag = null) =>
        new(name, "M-EQPM", new CadPoint(x, y), 0, tag is null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["TAG"] = tag });

    [Fact]
    public void Blocks_Match_RulesByName_IgnoringCase_AndTakeTheirTagAttribute()
    {
        var draft = BuildPlanner.Plan(Layout([Block("ahu", 1000, 2000, "AHU-01"), Block("CHAIR", 0, 0)]), [Equipment("AHU")], 500, -500);

        var item = Assert.Single(draft.Items);
        Assert.Equal(("AHU-01", 1500d, 1500d, BuildElementKind.Equipment), (item.Tag, item.X, item.Y, item.Kind));
        Assert.Contains(draft.Notes, n => n.Contains("'CHAIR'", StringComparison.Ordinal));
    }

    [Fact]
    public void Tag_ComesFromTheNearestTagText_OrIsNumbered()
    {
        var labels = new[] { new CadLabel("M-TAG", new CadPoint(1100, 1000), "FCU-07"), new CadLabel("M-TAG", new CadPoint(1050, 1000), "Room 3 office") };
        var draft = BuildPlanner.Plan(Layout([Block("FCU", 1000, 1000), Block("FCU", 9000, 9000)], labels: labels), [Equipment("FCU")], 0, 0);

        Assert.Equal(["FCU-07", "FCU-01"], draft.Items.Select(i => i.Tag));
    }

    [Fact]
    public void AirTerminals_WithoutPrefix_HaveNoTag_AndTheRuleHeight()
    {
        var draft = BuildPlanner.Plan(Layout([Block("Diffuser", 0, 0)]), [Terminal("DIFFUSER")], 0, 0);

        var item = Assert.Single(draft.Items);
        Assert.Null(item.Tag);
        Assert.Equal(2700, item.OffsetMm);
    }

    [Fact]
    public void DuctMain_IsSplit_WhereBranchesStart()
    {
        var lines = new[]
        {
            new CadPolyline("M-DUCT-SUPPLY", [new CadPoint(0, 0), new CadPoint(10000, 0)]),
            new CadPolyline("M-DUCT-SUPPLY", [new CadPoint(4000, 0), new CadPoint(4000, 3000)]),
            new CadPolyline("M-DUCT-SUPPLY", [new CadPoint(7000, 0), new CadPoint(7000, -3000)]),
            new CadPolyline("A-WALL", [new CadPoint(0, 0), new CadPoint(5000, 0)]),
        };

        var draft = BuildPlanner.Plan(Layout(lines: lines), [Duct("m-duct-supply")], 0, 0);

        Assert.Equal(5, draft.Items.Count);
        Assert.Equal([3000d, 3000, 3000, 3000, 4000], draft.Items.Select(i => Math.Round(i.LengthMm!.Value)).Order());
        Assert.All(draft.Items, i => Assert.Equal(("Supply Air", 400d, 300d), (i.SystemTypeName, i.WidthMm!.Value, i.HeightMm!.Value)));
    }

    [Fact]
    public void Polyline_BecomesOneDuctPerSegment()
    {
        var lines = new[] { new CadPolyline("RET", [new CadPoint(0, 0), new CadPoint(5000, 0), new CadPoint(5000, 4000)]) };

        var draft = BuildPlanner.Plan(Layout(lines: lines), [Duct("RET")], 0, 0);

        Assert.Equal([5000d, 4000], draft.Items.Select(i => Math.Round(i.LengthMm!.Value)));
    }

    [Fact]
    public void DuctRule_NeedsEitherRectangularOrRoundSize()
    {
        Assert.Throws<DomainException>(() => BuildRule.Create(Project,
            new BuildRuleSpec(BuildElementKind.Duct, "L", null, "T", "Supply Air", 0, 400, null, null, null), "me", Now));
        Assert.Throws<DomainException>(() => BuildRule.Create(Project,
            new BuildRuleSpec(BuildElementKind.Duct, "L", null, "T", "Supply Air", 0, 400, 300, 250, null), "me", Now));
        Assert.NotNull(BuildRule.Create(Project, new BuildRuleSpec(BuildElementKind.Duct, "L", null, "T", "Supply Air", 0, null, null, 250, null), "me", Now));
    }
}
