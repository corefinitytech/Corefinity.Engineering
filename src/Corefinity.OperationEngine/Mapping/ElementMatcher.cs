using Corefinity.Domain.Models;

namespace Corefinity.OperationEngine.Mapping;

/// <summary>A suggested link, or the reason no link can be suggested for an element.</summary>
public sealed record MatchSuggestion(SnapshotElement Element, string? EntityTag, string? Reason)
{
    public bool IsUnambiguous => EntityTag is not null && Reason is null;
}

/// <summary>
/// Suggests entity ↔ element links by comparing an element's Mark with entity tags, both normalized (D-026).
/// A suggestion is never applied without an engineer's action. Two elements with one Mark are reported, not guessed.
/// </summary>
public static class ElementMatcher
{
    public static IReadOnlyList<MatchSuggestion> Suggest(IReadOnlyCollection<SnapshotElement> elements, IReadOnlyDictionary<string, string> entityTagsByNormalized)
    {
        ArgumentNullException.ThrowIfNull(elements);
        ArgumentNullException.ThrowIfNull(entityTagsByNormalized);
        var duplicates = elements
            .Where(e => e.NormalizedMark is not null)
            .GroupBy(e => e.NormalizedMark!, StringComparer.Ordinal)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToHashSet(StringComparer.Ordinal);

        return
        [
            .. elements.Select(element => element.NormalizedMark switch
            {
                null => new MatchSuggestion(element, null, "No Mark."),
                var mark when !entityTagsByNormalized.TryGetValue(mark, out _) => new MatchSuggestion(element, null, "No engineering entity has this tag."),
                var mark when duplicates.Contains(mark) => new MatchSuggestion(element, entityTagsByNormalized[mark], "Another element has the same Mark; link manually."),
                var mark => new MatchSuggestion(element, entityTagsByNormalized[mark], null),
            }),
        ];
    }
}
