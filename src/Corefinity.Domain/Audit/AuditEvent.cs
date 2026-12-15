using System.Text.RegularExpressions;

using Corefinity.Domain.Common;

namespace Corefinity.Domain.Audit;

/// <summary>
/// An immutable record that something important happened: who, when, what, and to which object.
/// Audit events are append-only; persistence rejects changes and deletions.
/// </summary>
public sealed partial class AuditEvent : Entity<AuditEventId>
{
    public const int ActorMaxLength = 200;
    public const int EventTypeMaxLength = 64;
    public const int SubjectTypeMaxLength = 64;
    public const int SummaryMaxLength = 2000;

    private AuditEvent(
        AuditEventId id,
        ProjectId? projectId,
        DateTimeOffset occurredAtUtc,
        string actor,
        string eventType,
        string subjectType,
        Guid subjectId,
        string summary)
        : base(id)
    {
        ProjectId = projectId;
        OccurredAtUtc = occurredAtUtc;
        Actor = actor;
        EventType = eventType;
        SubjectType = subjectType;
        SubjectId = subjectId;
        Summary = summary;
    }

    /// <summary>The project the event belongs to; null for installation-wide events.</summary>
    public ProjectId? ProjectId { get; private set; }

    public DateTimeOffset OccurredAtUtc { get; private set; }

    /// <summary>Who caused the event (Windows account for user actions, or a component name).</summary>
    public string Actor { get; private set; }

    /// <summary>Stable dotted identifier such as <c>document.revision-imported</c>.</summary>
    public string EventType { get; private set; }

    /// <summary>Kind of object affected, such as <c>document-revision</c>.</summary>
    public string SubjectType { get; private set; }

    public Guid SubjectId { get; private set; }

    /// <summary>Human-readable description including the relevant values.</summary>
    public string Summary { get; private set; }

    public static AuditEvent Record(
        ProjectId? projectId,
        DateTimeOffset occurredAtUtc,
        string actor,
        string eventType,
        string subjectType,
        Guid subjectId,
        string summary)
    {
        var type = Guard.RequiredText(eventType, "Event type", EventTypeMaxLength);
        var subject = Guard.RequiredText(subjectType, "Subject type", SubjectTypeMaxLength);
        if (!Identifier().IsMatch(type) || !Identifier().IsMatch(subject))
        {
            throw new DomainException("Audit event and subject types must be lower-case dotted identifiers.");
        }

        return new AuditEvent(
            AuditEventId.New(),
            projectId,
            Guard.Utc(occurredAtUtc, "Event time"),
            Guard.RequiredText(actor, "Actor", ActorMaxLength),
            type,
            subject,
            subjectId == Guid.Empty ? throw new DomainException("Subject id is required.") : subjectId,
            Guard.RequiredText(summary, "Summary", SummaryMaxLength));
    }

    [GeneratedRegex("^[a-z][a-z0-9]*(?:[.-][a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex Identifier();
}
