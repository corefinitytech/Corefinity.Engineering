using Corefinity.Domain.Common;
using Corefinity.Domain.EngineeringEntities;
using Corefinity.Domain.Observations;

namespace Corefinity.Domain.Conflicts;

public enum ConflictStatus
{
    /// <summary>Two or more different values are live (proposed or accepted). Needs an engineer.</summary>
    Open = 1,

    /// <summary>Closed. The competing values and their provenance are kept.</summary>
    Resolved = 2,
}

public enum ConflictResolution
{
    /// <summary>An engineer confirmed one value.</summary>
    ValueConfirmed = 1,

    /// <summary>Engineers rejected values until at most one remained; that one still needs its own review.</summary>
    RejectedToOneValue = 2,

    /// <summary>An engineer typed a final value, with a reason, instead of confirming one of the competing values (D-029).</summary>
    EngineerValue = 3,

    /// <summary>An engineer denied the change: every competing value was rejected and the attribute was left as it was.</summary>
    Denied = 4,
}

/// <summary>
/// Different values for the same attribute of the same tagged item (master specification §8). The conflict keeps every
/// competing interpretation; resolving it never deletes or edits one. A conflict that is resolved stays resolved;
/// a new disagreement later opens a new conflict, so history reads in order.
/// </summary>
public sealed class Conflict : Entity<ConflictId>
{
    public const int NoteMaxLength = 2000;
    public const int ReviewerMaxLength = 200;

    private readonly List<ConflictMember> _members = [];

    private Conflict(ConflictId id, ProjectId projectId, EntityTag entityTag, AttributeKey attributeKey, DateTimeOffset detectedAtUtc)
        : base(id)
    {
        ProjectId = projectId;
        EntityTag = entityTag;
        NormalizedTag = entityTag.Normalized;
        AttributeKey = attributeKey;
        DetectedAtUtc = detectedAtUtc;
        Status = ConflictStatus.Open;
    }

    private Conflict()
        : base(default)
    {
        EntityTag = null!;
        NormalizedTag = null!;
        AttributeKey = null!;
    }

    public ProjectId ProjectId { get; private set; }

    public EntityTag EntityTag { get; private set; }

    public string NormalizedTag { get; private set; }

    public AttributeKey AttributeKey { get; private set; }

    public ConflictStatus Status { get; private set; }

    public DateTimeOffset DetectedAtUtc { get; private set; }

    /// <summary>The competing interpretations, including ones rejected or superseded during review.</summary>
    public IReadOnlyList<ConflictMember> Members => _members;

    public IReadOnlyList<InterpretationId> InterpretationIds => [.. _members.Select(m => m.InterpretationId)];

    public ConflictResolution? Resolution { get; private set; }

    public InterpretationId? ConfirmedInterpretationId { get; private set; }

    public string? ResolvedBy { get; private set; }

    public DateTimeOffset? ResolvedAtUtc { get; private set; }

    /// <summary>The latest engineer note, for example why the issue is left unresolved for now.</summary>
    public string? Note { get; private set; }

    public string? NoteBy { get; private set; }

    public DateTimeOffset? NoteAtUtc { get; private set; }

    /// <summary>Opens a conflict over interpretations that state different values for one attribute of one item.</summary>
    public static Conflict Open(IReadOnlyCollection<Interpretation> competing, DateTimeOffset detectedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(competing);
        var first = competing.FirstOrDefault() ?? throw new DomainException("A conflict needs interpretations.");
        if (competing.Any(i => i.ProjectId != first.ProjectId || i.NormalizedTag != first.NormalizedTag || i.AttributeKey != first.AttributeKey))
        {
            throw new DomainException("A conflict covers one attribute of one item.");
        }

        if (competing.Select(i => i.ProposedValue).Distinct().Count() < 2)
        {
            throw new DomainException("A conflict needs at least two different values.");
        }

        var conflict = new Conflict(ConflictId.New(), first.ProjectId, first.EntityTag, first.AttributeKey, Guard.Utc(detectedAtUtc, "Detection time"));
        conflict._members.AddRange(competing.Select(i => new ConflictMember(i.Id)).Distinct());
        return conflict;
    }

    /// <summary>Adds newly arrived competing interpretations to an open conflict.</summary>
    public bool Include(IEnumerable<Interpretation> interpretations)
    {
        ArgumentNullException.ThrowIfNull(interpretations);
        EnsureOpen();
        var added = false;
        foreach (var interpretation in interpretations)
        {
            if (interpretation.NormalizedTag != NormalizedTag || interpretation.AttributeKey != AttributeKey)
            {
                throw new DomainException("A conflict covers one attribute of one item.");
            }

            if (_members.All(m => m.InterpretationId != interpretation.Id))
            {
                _members.Add(new ConflictMember(interpretation.Id));
                added = true;
            }
        }

        return added;
    }

    public void ResolveByConfirmation(InterpretationId confirmed, string reviewer, string? comment, DateTimeOffset at)
    {
        EnsureOpen();
        if (_members.All(m => m.InterpretationId != confirmed))
        {
            throw new DomainException("The confirmed value is not one of the conflicting values.");
        }

        Close(ConflictResolution.ValueConfirmed, reviewer, comment, at);
        ConfirmedInterpretationId = confirmed;
    }

    public void ResolveByRejection(string reviewer, string? comment, DateTimeOffset at)
    {
        EnsureOpen();
        Close(ConflictResolution.RejectedToOneValue, reviewer, comment, at);
    }

    /// <summary>Closes the conflict with a value the engineer typed; the reason is required and kept as the note.</summary>
    public void ResolveByEngineerValue(string reviewer, string reason, DateTimeOffset at)
    {
        EnsureOpen();
        Close(ConflictResolution.EngineerValue, reviewer, Guard.RequiredText(reason, "Reason", NoteMaxLength), at);
    }

    /// <summary>Closes the conflict because the engineer denied the change.</summary>
    public void ResolveByDenial(string reviewer, string? comment, DateTimeOffset at)
    {
        EnsureOpen();
        Close(ConflictResolution.Denied, reviewer, comment, at);
    }

    /// <summary>Records why the engineer leaves the conflict open (master specification §15, step 6).</summary>
    public void AddNote(string reviewer, string note, DateTimeOffset at)
    {
        EnsureOpen();
        NoteBy = Guard.RequiredText(reviewer, "Reviewer", ReviewerMaxLength);
        Note = Guard.RequiredText(note, "Note", NoteMaxLength);
        NoteAtUtc = Guard.Utc(at, "Note time");
    }

    private void Close(ConflictResolution resolution, string reviewer, string? comment, DateTimeOffset at)
    {
        var time = Guard.Utc(at, "Resolution time");
        if (time < DetectedAtUtc)
        {
            throw new DomainException("A conflict cannot be resolved before it was detected.");
        }

        ResolvedBy = Guard.RequiredText(reviewer, "Reviewer", ReviewerMaxLength);
        ResolvedAtUtc = time;
        Resolution = resolution;
        Status = ConflictStatus.Resolved;
        if (Guard.OptionalText(comment, "Comment", NoteMaxLength) is { } text)
        {
            Note = text;
            NoteBy = ResolvedBy;
            NoteAtUtc = time;
        }
    }

    private void EnsureOpen()
    {
        if (Status != ConflictStatus.Open)
        {
            throw new DomainException("This conflict is already resolved.");
        }
    }
}

public sealed record ConflictMember(InterpretationId InterpretationId);
