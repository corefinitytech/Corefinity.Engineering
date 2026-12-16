using Corefinity.Domain.Common;
using Corefinity.Domain.EngineeringEntities;

namespace Corefinity.Domain.Observations;

/// <summary>Review state of an interpretation. Only an engineer moves it out of <see cref="Proposed"/>.</summary>
public enum InterpretationStatus
{
    /// <summary>Waiting for review. Has no effect on engineering entities.</summary>
    Proposed = 1,

    /// <summary>An engineer accepted it; its value was applied to the entity attribute.</summary>
    Accepted = 2,

    /// <summary>An engineer rejected it. Kept for history.</summary>
    Rejected = 3,

    /// <summary>Another value was accepted for the same attribute after this one; kept for history.</summary>
    Superseded = 4,
}

/// <summary>
/// A proposed reading of observations: "entity AHU-01 has airflow 5000 L/s" (master specification §8).
/// It never becomes a confirmed value automatically. Identical claims from one package are merged into a single
/// interpretation supported by several observations.
/// </summary>
public sealed class Interpretation : Entity<InterpretationId>
{
    public const int ReviewerMaxLength = 200;
    public const int CommentMaxLength = 2000;

    private readonly List<InterpretationSupport> _support = [];

    private Interpretation(
        InterpretationId id,
        ProjectId projectId,
        EntityTag entityTag,
        AttributeKey attributeKey,
        AttributeValue proposedValue,
        ProducerKind producerKind,
        DateTimeOffset createdAtUtc)
        : base(id)
    {
        ProjectId = projectId;
        EntityTag = entityTag;
        NormalizedTag = entityTag.Normalized;
        AttributeKey = attributeKey;
        ProposedValue = proposedValue;
        ProducerKind = producerKind;
        CreatedAtUtc = createdAtUtc;
        Status = InterpretationStatus.Proposed;
    }

    private Interpretation()
        : base(default)
    {
        EntityTag = null!;
        NormalizedTag = null!;
        AttributeKey = null!;
        ProposedValue = null!;
    }

    public ProjectId ProjectId { get; private set; }

    public EntityTag EntityTag { get; private set; }

    /// <summary>The tag as compared and indexed (see <see cref="EntityTag.Normalized"/>).</summary>
    public string NormalizedTag { get; private set; }

    public AttributeKey AttributeKey { get; private set; }

    public AttributeValue ProposedValue { get; private set; }

    public ProducerKind ProducerKind { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public InterpretationStatus Status { get; private set; }

    public string? ReviewedBy { get; private set; }

    public DateTimeOffset? ReviewedAtUtc { get; private set; }

    public string? ReviewComment { get; private set; }

    public IReadOnlyList<InterpretationSupport> Support => _support;

    public IReadOnlyList<ObservationId> ObservationIds => [.. _support.Select(s => s.ObservationId)];

    /// <summary>Creates one interpretation for observations that all state the same value for the same attribute.</summary>
    public static Interpretation Propose(IReadOnlyCollection<Observation> observations, ProducerKind producerKind, DateTimeOffset createdAtUtc)
    {
        ArgumentNullException.ThrowIfNull(observations);
        var first = observations.FirstOrDefault() ?? throw new DomainException("An interpretation needs at least one observation.");
        if (observations.Any(o => o.ProjectId != first.ProjectId || !o.EntityTag.Equals(first.EntityTag)
            || o.AttributeKey != first.AttributeKey || o.Value != first.Value))
        {
            throw new DomainException("All observations behind one interpretation must state the same value for the same attribute of the same item.");
        }

        var interpretation = new Interpretation(
            InterpretationId.New(), first.ProjectId, first.EntityTag, first.AttributeKey, first.Value,
            Guard.Defined(producerKind, "Producer kind"), Guard.Utc(createdAtUtc, "Creation time"));
        interpretation._support.AddRange(observations.Select(o => o.Id).Distinct().Select(id => new InterpretationSupport(id)));
        return interpretation;
    }

    public void Accept(string reviewer, string? comment, DateTimeOffset reviewedAtUtc) =>
        Review(InterpretationStatus.Accepted, reviewer, comment, reviewedAtUtc);

    public void Reject(string reviewer, string? comment, DateTimeOffset reviewedAtUtc) =>
        Review(InterpretationStatus.Rejected, reviewer, comment, reviewedAtUtc);

    /// <summary>Marks an accepted or proposed interpretation as replaced by another accepted value.</summary>
    public void Supersede(string reviewer, string comment, DateTimeOffset reviewedAtUtc)
    {
        if (Status is not (InterpretationStatus.Proposed or InterpretationStatus.Accepted))
        {
            throw new DomainException($"A {Status.ToString().ToLowerInvariant()} interpretation cannot be superseded.");
        }

        SetReview(InterpretationStatus.Superseded, reviewer, comment, reviewedAtUtc);
    }

    private void Review(InterpretationStatus status, string reviewer, string? comment, DateTimeOffset reviewedAtUtc)
    {
        if (Status != InterpretationStatus.Proposed)
        {
            throw new DomainException($"Only a proposed interpretation can be reviewed; this one is {Status.ToString().ToLowerInvariant()}.");
        }

        SetReview(status, reviewer, comment, reviewedAtUtc);
    }

    private void SetReview(InterpretationStatus status, string reviewer, string? comment, DateTimeOffset reviewedAtUtc)
    {
        var at = Guard.Utc(reviewedAtUtc, "Review time");
        if (at < CreatedAtUtc)
        {
            throw new DomainException("A review cannot be earlier than the interpretation it reviews.");
        }

        ReviewedBy = Guard.RequiredText(reviewer, "Reviewer", ReviewerMaxLength);
        ReviewComment = Guard.OptionalText(comment, "Comment", CommentMaxLength);
        ReviewedAtUtc = at;
        Status = status;
    }
}

/// <summary>One observation supporting an interpretation.</summary>
public sealed record InterpretationSupport(ObservationId ObservationId);
