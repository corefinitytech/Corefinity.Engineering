using Corefinity.Domain.Common;
using Corefinity.Domain.Conflicts;

namespace Corefinity.Application.EngineeringData;

/// <summary>A conflict with every competing value and its provenance.</summary>
public sealed record ConflictView(
    ConflictId Id,
    string EntityTag,
    string AttributeKey,
    ConflictStatus Status,
    ConflictResolution? Resolution,
    DateTimeOffset DetectedAtUtc,
    string? ResolvedBy,
    DateTimeOffset? ResolvedAtUtc,
    string? Note,
    string? NoteBy,
    IReadOnlyList<InterpretationView> Values)
{
    public string ValuesSummary => string.Join(" vs ", Values.Select(v => v.Value).Distinct());
}

/// <summary>A confirmed attribute value and the accepted interpretation it came from.</summary>
public sealed record ConfirmedAttributeView(string Key, string Value, DateTimeOffset UpdatedAtUtc, InterpretationView? Basis, string? EngineerProvenance = null)
{
    public string Provenance => EngineerProvenance
        ?? (Basis is null
            ? "No accepted interpretation recorded"
            : $"Accepted by {Basis.ReviewedBy}; {string.Join("; ", Basis.Sources)}");
}

public sealed record EngineeringEntityView(
    EngineeringEntityId Id,
    string Tag,
    string Category,
    string? TypeName,
    DateTimeOffset UpdatedAtUtc,
    IReadOnlyList<ConfirmedAttributeView> Attributes)
{
    public string AttributesSummary => string.Join(", ", Attributes.Select(a => $"{a.Key} = {a.Value}"));
}

/// <summary>What a review action changed, in words an engineer can check.</summary>
public sealed record ReviewOutcome(string Summary);

/// <summary>An attribute most items of a category have and this one does not. Shown for follow-up, never filled in.</summary>
public sealed record MissingInformationView(string Tag, string Category, string AttributeKey, string Explanation);

/// <summary>One value proposed for a change, with every source that states it (D-029).</summary>
public sealed record ChangeCandidate(string Value, bool IsConfirmed, IReadOnlyList<string> Producers, IReadOnlyList<SourceView> Sources)
{
    public string SourcesText => Sources.Count == 0 ? "(no source)" : string.Join(Environment.NewLine, Sources);
}

/// <summary>A pending change to one attribute of one tagged item: current → proposed, or competing values (D-029).</summary>
public sealed record ChangeView(
    string Tag,
    string AttributeKey,
    string? CurrentValue,
    IReadOnlyList<ChangeCandidate> Candidates,
    string? MarkedBy,
    DateTimeOffset? MarkedAtUtc,
    string? MarkNote)
{
    public bool IsConflict => Candidates.Count > 1;

    public bool IsMarked => MarkedBy is not null;

    /// <summary>The value approval writes unless the engineer picks or types another.</summary>
    public string SuggestedFinalValue => Candidates.Count == 0 ? string.Empty : Candidates[0].Value;

    /// <summary>What the documents propose: the value, or how many different values they state.</summary>
    public string ProposedText => IsConflict ? $"{Candidates.Count} different values (choose below)" : SuggestedFinalValue;
}
