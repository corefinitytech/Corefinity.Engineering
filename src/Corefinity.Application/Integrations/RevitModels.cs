using Corefinity.Domain.Common;
using Corefinity.Domain.Models;

namespace Corefinity.Application.Integrations;

public sealed record RevitModelView(
    RevitModelId Id,
    string Title,
    string? PathName,
    Guid DocumentCreationGuid,
    bool IsWorkshared,
    DateTimeOffset RegisteredAtUtc,
    ModelSnapshotId? LatestSnapshotId,
    DateTimeOffset? LatestSnapshotAtUtc,
    int? LatestNumberOfSaves,
    int LinkedCount)
{
    public string Identity => $"{DocumentCreationGuid}{(LatestNumberOfSaves is { } saves ? $" (saves: {saves})" : string.Empty)}";
}

/// <summary>An element of a model's latest snapshot, with its link and any suggested link.</summary>
public sealed record ModelElementView(
    string UniqueId,
    long ElementId,
    string Category,
    string? FamilyName,
    string? TypeName,
    string? Mark,
    ModelReferenceId? ReferenceId,
    string? LinkedTag,
    ModelReferenceStatus? LinkStatus,
    string? SuggestedTag,
    string? SuggestionNote,
    IReadOnlyList<string> WritableTextParameters)
{
    public string Family => string.Join(" : ", new[] { FamilyName, TypeName }.Where(s => !string.IsNullOrEmpty(s)));

    public string LinkText => LinkedTag is null ? string.Empty : $"{LinkedTag} ({LinkStatus})";

    public bool CanLinkSuggested => ReferenceId is null && SuggestedTag is not null && SuggestionNote is null;
}

/// <summary>A link from an entity to an element, for listing and for operation planning.</summary>
public sealed record ModelReferenceView(
    ModelReferenceId Id,
    string EntityTag,
    RevitModelId ModelId,
    string ModelTitle,
    string ElementUniqueId,
    long ElementId,
    ModelReferenceStatus Status,
    ModelMatchMethod MatchMethod,
    string LinkedBy,
    DateTimeOffset LinkedAtUtc);

public sealed record ExchangeOutcome(IReadOnlyList<string> Lines)
{
    public string Summary => Lines.Count == 0 ? "Nothing new from Revit." : string.Join(Environment.NewLine, Lines);
}

public static class RevitDefaults
{
    /// <summary>Generic HVAC default; the engineer can request other categories.</summary>
    public static IReadOnlyList<string> SnapshotCategories { get; } = ["OST_MechanicalEquipment"];

    public const int MaxResponseBytes = 64 * 1024 * 1024;
}
