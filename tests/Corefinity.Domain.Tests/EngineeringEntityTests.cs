using Corefinity.Domain.Common;
using Corefinity.Domain.EngineeringEntities;

namespace Corefinity.Domain.Tests;

public class EngineeringEntityTests
{
    [Theory]
    [InlineData("AHU-01", "ahu-01")]
    [InlineData("AHU-01", " AHU - 01 ")]
    public void EntityTag_ComparesByNormalizedForm(string a, string b)
    {
        Assert.Equal(EntityTag.Create(a), EntityTag.Create(b));
        Assert.Equal(EntityTag.Create(a).GetHashCode(), EntityTag.Create(b).GetHashCode());
    }

    [Fact]
    public void EntityTag_KeepsDisplaySpelling() =>
        Assert.Equal("ahu-01", EntityTag.Create(" ahu-01 ").Value);

    [Theory]
    [InlineData("Airflow")]
    [InlineData("1st")]
    [InlineData("air flow")]
    [InlineData("")]
    public void AttributeKey_RejectsNonIdentifiers(string key) =>
        Assert.Throws<DomainException>(() => AttributeKey.Create(key));

    [Fact]
    public void NumberValues_CompareIgnoringTrailingZeros_ButNotAcrossUnits()
    {
        Assert.Equal(AttributeValue.FromNumber(5000m, "L/s"), AttributeValue.FromNumber(5000.0m, "L/s"));
        Assert.NotEqual(AttributeValue.FromNumber(5000m, "L/s"), AttributeValue.FromNumber(5000m, "m3/h"));
        Assert.NotEqual(AttributeValue.FromNumber(5000m, null), AttributeValue.FromText("5000"));
        Assert.Equal("5000 L/s", AttributeValue.FromNumber(5000.00m, "L/s").ToString());
    }

    [Fact]
    public void Restore_RejectsInconsistentColumns()
    {
        Assert.Throws<DomainException>(() => AttributeValue.Restore(AttributeValueKind.Text, null, 1m, null, null));
        Assert.Throws<DomainException>(() => AttributeValue.Restore(AttributeValueKind.Boolean, "x", null, true, null));
        Assert.Equal(AttributeValue.FromBoolean(true), AttributeValue.Restore(AttributeValueKind.Boolean, null, null, true, null));
    }

    [Fact]
    public void SetAttribute_AddsThenReplaces()
    {
        var entity = EngineeringEntity.Create(ProjectId.New(), EntityTag.Create("AHU-01"), "Equipment", "Air Handling Unit", null, TestClock.T0);
        var key = AttributeKey.Create("airflow");

        entity.SetAttribute(key, AttributeValue.FromNumber(5000m, "L/s"), TestClock.At(1));
        entity.SetAttribute(key, AttributeValue.FromNumber(5500m, "L/s"), TestClock.At(2));

        var attribute = Assert.Single(entity.Attributes);
        Assert.Equal(AttributeValue.FromNumber(5500m, "L/s"), attribute.Value);
        Assert.Equal(TestClock.At(2), attribute.UpdatedAtUtc);
        Assert.Equal("AHU-01", entity.NormalizedTag);

        Assert.True(entity.RemoveAttribute(key, TestClock.At(3)));
        Assert.Empty(entity.Attributes);
        Assert.False(entity.RemoveAttribute(key, TestClock.At(4)));
    }

    [Fact]
    public void Create_RequiresCategory() =>
        Assert.Throws<DomainException>(() => EngineeringEntity.Create(ProjectId.New(), EntityTag.Create("X"), " ", null, null, TestClock.T0));
}
