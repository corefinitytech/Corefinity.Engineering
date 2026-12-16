namespace Corefinity.OperationEngine.Validation;

/// <summary>One observed fact: an item, its category as the source called it, and an attribute that has a value.</summary>
public sealed record ObservedFact(string Tag, string NormalizedTag, string? Category, string AttributeKey);

/// <summary>An attribute most items of the same category have and this item does not.</summary>
public sealed record MissingItem(string Tag, string Category, string AttributeKey, IReadOnlyList<string> PeersWithValue)
{
    public string Explanation =>
        $"{Tag} has no {AttributeKey}, while {PeersWithValue.Count} other {Category} item(s) do ({string.Join(", ", PeersWithValue)}).";
}

/// <summary>
/// Missing information detection (master specification Layer 4). Deliberately simple and explainable: within a
/// category of at least <see cref="MinimumCategorySize"/> items, an attribute that more than half of the items have is
/// expected of all of them. It flags gaps for an engineer; it never fills them (D-028).
/// </summary>
public static class MissingInformationDetector
{
    public const int MinimumCategorySize = 3;

    public static IReadOnlyList<MissingItem> Detect(IEnumerable<ObservedFact> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var byTag = facts.GroupBy(f => f.NormalizedTag, StringComparer.Ordinal)
            .Select(g => new
            {
                Tag = g.First().Tag,
                Category = g.Where(f => !string.IsNullOrWhiteSpace(f.Category))
                    .GroupBy(f => f.Category!.Trim(), StringComparer.OrdinalIgnoreCase)
                    .OrderByDescending(c => c.Count()).ThenBy(c => c.Key, StringComparer.Ordinal)
                    .Select(c => c.Key).FirstOrDefault(),
                Keys = g.Select(f => f.AttributeKey).ToHashSet(StringComparer.Ordinal),
            })
            .Where(t => t.Category is not null)
            .ToList();

        var missing = new List<MissingItem>();
        foreach (var category in byTag.GroupBy(t => t.Category!, StringComparer.OrdinalIgnoreCase).Where(c => c.Count() >= MinimumCategorySize))
        {
            var items = category.OrderBy(t => t.Tag, StringComparer.Ordinal).ToList();
            foreach (var key in items.SelectMany(t => t.Keys).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
            {
                var having = items.Where(t => t.Keys.Contains(key)).Select(t => t.Tag).ToList();
                if (having.Count * 2 <= items.Count || having.Count == items.Count)
                {
                    continue;
                }

                missing.AddRange(items.Where(t => !t.Keys.Contains(key)).Select(t => new MissingItem(t.Tag, category.Key, key, having)));
            }
        }

        return [.. missing.OrderBy(m => m.Tag, StringComparer.Ordinal).ThenBy(m => m.AttributeKey, StringComparer.Ordinal)];
    }
}
