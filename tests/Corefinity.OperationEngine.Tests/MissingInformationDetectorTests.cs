using Corefinity.OperationEngine.Validation;

namespace Corefinity.OperationEngine.Tests;

public class MissingInformationDetectorTests
{
    private static ObservedFact Fact(string tag, string? category, string key) => new(tag, tag.ToUpperInvariant(), category, key);

    [Fact]
    public void AttributeMostPeersHave_IsReportedForTheOneWithout()
    {
        var missing = MissingInformationDetector.Detect(
        [
            Fact("FCU-01", "Fan Coil Unit", "airflow"), Fact("FCU-01", "Fan Coil Unit", "cooling-capacity"),
            Fact("FCU-02", "Fan Coil Unit", "airflow"), Fact("FCU-02", "Fan Coil Unit", "cooling-capacity"),
            Fact("FCU-03", "fan coil unit", "airflow"),
        ]);

        var item = Assert.Single(missing);
        Assert.Equal(("FCU-03", "cooling-capacity", 2), (item.Tag, item.AttributeKey, item.PeersWithValue.Count));
    }

    [Fact]
    public void SmallCategories_MinorityAttributes_AndUncategorisedItems_AreNotReported()
    {
        Assert.Empty(MissingInformationDetector.Detect(
        [
            Fact("AHU-01", "Air Handling Unit", "airflow"), Fact("AHU-02", "Air Handling Unit", "cooling-capacity"),
            Fact("P-01", "Pump", "flow"), Fact("P-02", "Pump", "flow"), Fact("P-03", "Pump", "flow"), Fact("P-01", "Pump", "head"),
            Fact("X-01", null, "airflow"), Fact("X-02", null, "airflow"), Fact("X-03", null, "noise"),
        ]));
    }
}
