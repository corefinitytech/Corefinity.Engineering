using Corefinity.Domain.Common;
using Corefinity.OperationEngine.Mapping;

using static Corefinity.OperationEngine.Tests.TestModels;

namespace Corefinity.OperationEngine.Tests;

public class ElementMatcherTests
{
    private static readonly Dictionary<string, string> Entities = new(StringComparer.Ordinal) { ["AHU-01"] = "AHU-01", ["AHU-02"] = "AHU-02" };

    [Fact]
    public void MarkEqualToTag_IsSuggested_IgnoringCaseAndSpaces()
    {
        var (_, snapshot) = Snapshot(ProjectId.New(), Element("e1", "ahu - 01"));

        var suggestion = Assert.Single(ElementMatcher.Suggest(snapshot.Elements, Entities));

        Assert.True(suggestion.IsUnambiguous);
        Assert.Equal("AHU-01", suggestion.EntityTag);
    }

    [Fact]
    public void DuplicateMarks_AreReported_NotGuessed()
    {
        var (_, snapshot) = Snapshot(ProjectId.New(), Element("e1", "AHU-02"), Element("e2", "AHU-02"));

        var suggestions = ElementMatcher.Suggest(snapshot.Elements, Entities);

        Assert.All(suggestions, s => Assert.False(s.IsUnambiguous));
        Assert.All(suggestions, s => Assert.Contains("same Mark", s.Reason, StringComparison.Ordinal));
    }

    [Fact]
    public void ElementsWithoutMarkOrEntity_HaveNoSuggestion()
    {
        var (_, snapshot) = Snapshot(ProjectId.New(), Element("e1", null), Element("e2", "FCU-99"));

        var suggestions = ElementMatcher.Suggest(snapshot.Elements, Entities);

        Assert.All(suggestions, s => Assert.Null(s.EntityTag));
    }
}
