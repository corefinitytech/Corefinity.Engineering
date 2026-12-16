using Corefinity.Domain.Observations;

namespace Corefinity.Domain.Conflicts;

/// <summary>
/// Finds disagreements: for each (item, attribute), the "live" interpretations (proposed or accepted) state more than
/// one distinct value. Values compare exactly, units included and never converted (D-020).
/// </summary>
public static class ConflictDetector
{
    public static bool IsLive(Interpretation interpretation)
    {
        ArgumentNullException.ThrowIfNull(interpretation);
        return interpretation.Status is InterpretationStatus.Proposed or InterpretationStatus.Accepted;
    }

    /// <summary>
    /// Opens conflicts for new disagreements and adds new competing values to open ones. Returns the conflicts it
    /// opened; changes to <paramref name="openConflicts"/> are made in place.
    /// </summary>
    public static IReadOnlyList<Conflict> Update(
        IReadOnlyCollection<Interpretation> interpretations,
        IReadOnlyCollection<Conflict> openConflicts,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(interpretations);
        ArgumentNullException.ThrowIfNull(openConflicts);
        var opened = new List<Conflict>();
        foreach (var group in interpretations.Where(IsLive).GroupBy(i => (i.ProjectId, i.NormalizedTag, Key: i.AttributeKey.Value)))
        {
            var live = group.ToList();
            if (live.Select(i => i.ProposedValue).Distinct().Count() < 2)
            {
                continue;
            }

            var existing = openConflicts.FirstOrDefault(c => c.Status == ConflictStatus.Open && c.ProjectId == group.Key.ProjectId
                && c.NormalizedTag == group.Key.NormalizedTag && c.AttributeKey.Value == group.Key.Key);
            if (existing is null)
            {
                opened.Add(Conflict.Open(live, nowUtc));
            }
            else
            {
                existing.Include(live);
            }
        }

        return opened;
    }
}
