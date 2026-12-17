using Corefinity.Domain.Common;
using Corefinity.Domain.EngineeringEntities;
using Corefinity.Domain.Reviews;

namespace Corefinity.Domain.Tests;

/// <summary>D-029: typed final values, and marks on pending changes.</summary>
public class ReviewDecisionTests
{
    [Theory]
    [InlineData("5000 L/s", AttributeValueKind.Number, "5000 L/s")]
    [InlineData("5000.0 L/s", AttributeValueKind.Number, "5000 L/s")]
    [InlineData("-2.5", AttributeValueKind.Number, "-2.5")]
    [InlineData("  120 kW ", AttributeValueKind.Number, "120 kW")]
    [InlineData("Example Air Co", AttributeValueKind.Text, "Example Air Co")]
    [InlineData("5000 L / s", AttributeValueKind.Text, "5000 L / s")]
    [InlineData("1,000 L/s", AttributeValueKind.Text, "1,000 L/s")]
    public void Parse_ReadsNumbersWithAUnit_AndEverythingElseAsText(string typed, AttributeValueKind kind, string shown)
    {
        var value = AttributeValue.Parse(typed);

        Assert.Equal((kind, shown), (value.Kind, value.ToString()));
    }

    [Fact]
    public void Parse_EqualsTheValueADocumentStates() =>
        Assert.Equal(AttributeValue.FromNumber(5000m, "L/s"), AttributeValue.Parse("5000 L/s"));

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void Parse_RefusesEmpty(string? typed) => Assert.Throws<DomainException>(() => AttributeValue.Parse(typed));

    [Theory]
    [InlineData("", "reason")]
    [InlineData("engineer", " ")]
    public void EngineerDecision_NeedsWhoAndWhy(string by, string reason) =>
        Assert.Throws<DomainException>(() => new EngineerDecision(by, reason));

    [Fact]
    public void EngineerValue_IsRecordedWithWhoAndWhy_AndAConfirmedValueClearsIt()
    {
        var entity = EngineeringEntity.Create(ProjectId.New(), EntityTag.Create("AHU-01"), "Air Handling Unit", null, null, TestClock.T0);
        var key = AttributeKey.Create("airflow");

        var typed = entity.SetEngineerValue(key, AttributeValue.Parse("5200 L/s"), new EngineerDecision("engineer", "Designer email"), TestClock.At(1));
        Assert.Equal((true, "engineer", "Designer email"), (typed.IsEngineerValue, typed.SetBy, typed.Reason));

        var confirmed = entity.SetAttribute(key, AttributeValue.Parse("5000 L/s"), TestClock.At(2));
        Assert.Equal((false, null, null), (confirmed.IsEngineerValue, confirmed.SetBy, confirmed.Reason));
    }

    [Fact]
    public void ReviewMark_KeysOnTheNormalizedTag()
    {
        var mark = ReviewMark.Create(ProjectId.New(), EntityTag.Create(" ahu - 01 "), AttributeKey.Create("airflow"), "engineer", null, TestClock.T0);

        Assert.Equal(EntityTag.Create("AHU-01").Normalized, mark.NormalizedTag);
        Assert.Null(mark.Note);
    }
}
