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
public sealed record ConfirmedAttributeView(string Key, string Value, DateTimeOffset UpdatedAtUtc, InterpretationView? Basis)
{
    public string Provenance => Basis is null
        ? "No accepted interpretation recorded"
        : $"Accepted by {Basis.ReviewedBy}; {string.Join("; ", Basis.Sources)}";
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
