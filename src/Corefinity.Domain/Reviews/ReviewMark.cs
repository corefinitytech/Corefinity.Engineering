using Corefinity.Domain.Common;
using Corefinity.Domain.EngineeringEntities;

namespace Corefinity.Domain.Reviews;

/// <summary>
/// A flag an engineer puts on a pending change (one attribute of one tagged item) to come back to it later (D-029).
/// It changes no value. Removing the mark deletes it; the audit trail keeps both actions.
/// </summary>
public sealed class ReviewMark : Entity<ReviewMarkId>
{
    public const int ByMaxLength = 200;
    public const int NoteMaxLength = 1000;

    private ReviewMark(ReviewMarkId id)
        : base(id)
    {
        NormalizedTag = null!;
        AttributeKey = null!;
        MarkedBy = null!;
    }

    public ProjectId ProjectId { get; private set; }

    public string NormalizedTag { get; private set; }

    public AttributeKey AttributeKey { get; private set; }

    public string MarkedBy { get; private set; }

    public DateTimeOffset MarkedAtUtc { get; private set; }

    public string? Note { get; private set; }

    public static ReviewMark Create(ProjectId projectId, EntityTag tag, AttributeKey attributeKey, string markedBy, string? note, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(tag);
        ArgumentNullException.ThrowIfNull(attributeKey);
        return new ReviewMark(ReviewMarkId.New())
        {
            ProjectId = projectId,
            NormalizedTag = tag.Normalized,
            AttributeKey = attributeKey,
            MarkedBy = Guard.RequiredText(markedBy, "Marked by", ByMaxLength),
            MarkedAtUtc = Guard.Utc(at, "Mark time"),
            Note = Guard.OptionalText(note, "Mark note", NoteMaxLength),
        };
    }
}
