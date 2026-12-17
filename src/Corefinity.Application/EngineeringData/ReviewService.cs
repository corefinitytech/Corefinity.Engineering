using Corefinity.Application.Common.Abstractions;
using Corefinity.Application.Common.Errors;
using Corefinity.Domain.Audit;
using Corefinity.Domain.Common;
using Corefinity.Domain.Conflicts;
using Corefinity.Domain.EngineeringEntities;
using Corefinity.Domain.Observations;
using Corefinity.OperationEngine.Validation;

using Microsoft.Extensions.Logging;

namespace Corefinity.Application.EngineeringData;

/// <summary>
/// Engineer review (master specification §15, step 6): confirm a value, reject an interpretation, or leave a
/// conflict unresolved with a note. Confirming is the only path by which a value reaches an engineering entity.
/// </summary>
public interface IReviewService
{
    Task<IReadOnlyList<ConflictView>> ListConflictsAsync(ProjectId projectId, CancellationToken cancellationToken);

    Task<ReviewOutcome> AcceptAsync(InterpretationId interpretationId, string? comment, CancellationToken cancellationToken);

    Task<ReviewOutcome> RejectAsync(InterpretationId interpretationId, string? comment, CancellationToken cancellationToken);

    Task<ReviewOutcome> AddConflictNoteAsync(ConflictId conflictId, string note, CancellationToken cancellationToken);

    Task<IReadOnlyList<EngineeringEntityView>> ListEntitiesAsync(ProjectId projectId, CancellationToken cancellationToken);

    /// <summary>Attributes most items of a category have and some do not, from proposed and accepted values.</summary>
    Task<IReadOnlyList<MissingInformationView>> ListMissingInformationAsync(ProjectId projectId, CancellationToken cancellationToken);
}

internal sealed partial class ReviewService(
    IProjectRepository projects,
    IInterpretationRepository interpretations,
    IObservationRepository observations,
    IConflictRepository conflicts,
    IEngineeringEntityRepository entities,
    InterpretationViewBuilder views,
    IAuditLog auditLog,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock,
    ILogger<ReviewService> logger) : IReviewService
{
    /// <summary>Used when no observation suggested a category. Free text, changeable later.</summary>
    internal const string UnclassifiedCategory = "Unclassified";

    public async Task<IReadOnlyList<ConflictView>> ListConflictsAsync(ProjectId projectId, CancellationToken cancellationToken)
    {
        var list = await conflicts.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        var all = (await views.ListAsync(projectId, cancellationToken).ConfigureAwait(false)).ToDictionary(v => v.Id);
        return
        [
            .. list
                .OrderBy(c => c.Status)
                .ThenByDescending(c => c.DetectedAtUtc)
                .Select(c => new ConflictView(c.Id, c.EntityTag.Value, c.AttributeKey.Value, c.Status, c.Resolution, c.DetectedAtUtc,
                    c.ResolvedBy, c.ResolvedAtUtc, c.Note, c.NoteBy,
                    [.. c.InterpretationIds.Select(id => all[id]).OrderBy(v => v.CreatedAtUtc).ThenBy(v => v.Value, StringComparer.Ordinal).ThenBy(v => v.Id.ToString(), StringComparer.Ordinal)])),
        ];
    }

    public async Task<ReviewOutcome> AcceptAsync(InterpretationId interpretationId, string? comment, CancellationToken cancellationToken)
    {
        var (target, group) = await LoadAsync(interpretationId, cancellationToken).ConfigureAwait(false);
        var reviewer = currentUser.Name;
        var now = clock.GetUtcNow();

        target.Accept(reviewer, comment, now);
        var superseded = new List<string>();
        var agreeing = 0;
        foreach (var other in group.Where(i => i.Id != target.Id))
        {
            if (other.ProposedValue == target.ProposedValue && other.Status == InterpretationStatus.Proposed)
            {
                other.Accept(reviewer, $"Agrees with the value confirmed by {reviewer}.", now);
                agreeing++;
            }
            else if (other.ProposedValue != target.ProposedValue && ConflictDetector.IsLive(other))
            {
                other.Supersede(reviewer, $"{target.ProposedValue} was confirmed instead.", now);
                superseded.Add(other.ProposedValue.ToString());
            }
        }

        var openConflicts = await conflicts.ListOpenAsync(target.ProjectId, cancellationToken).ConfigureAwait(false);
        var conflict = openConflicts.FirstOrDefault(c => c.NormalizedTag == target.NormalizedTag && c.AttributeKey == target.AttributeKey);
        conflict?.ResolveByConfirmation(target.Id, reviewer, comment, now);

        // The confirmed value is written to the entity; this is the only place that happens.
        var entity = await entities.FindByTagAsync(target.ProjectId, target.NormalizedTag, cancellationToken).ConfigureAwait(false);
        var created = false;
        if (entity is null)
        {
            var supporting = await observations.GetManyAsync([.. target.ObservationIds], cancellationToken).ConfigureAwait(false);
            var category = supporting.Select(o => o.EntityCategory).FirstOrDefault(c => c is not null) ?? UnclassifiedCategory;
            var typeName = supporting.Select(o => o.EntityTypeName).FirstOrDefault(t => t is not null);
            entity = EngineeringEntity.Create(target.ProjectId, target.EntityTag, category, typeName, null, now);
            entities.Add(entity);
            created = true;
        }

        var previous = entity.FindAttribute(target.AttributeKey)?.Value;
        entity.SetAttribute(target.AttributeKey, target.ProposedValue, now);

        var summary = $"Confirmed {target.EntityTag} {target.AttributeKey} = {target.ProposedValue}"
            + (previous is not null && previous != target.ProposedValue ? $" (was {previous})" : string.Empty)
            + (superseded.Count > 0 ? $"; superseded {string.Join(", ", superseded)}" : string.Empty)
            + (agreeing > 0 ? $"; {agreeing} agreeing proposal(s) accepted" : string.Empty)
            + (conflict is not null ? "; conflict resolved" : string.Empty)
            + (created ? $"; entity {target.EntityTag} created" : string.Empty)
            + ".";
        auditLog.Record(AuditEvent.Record(target.ProjectId, now, reviewer, "review.interpretation-accepted", "interpretation", target.Id.Value,
            Truncate(summary + (string.IsNullOrWhiteSpace(comment) ? string.Empty : $" Comment: {comment.Trim()}"))));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        LogReview(logger, "accepted", target.EntityTag.Value, target.AttributeKey.Value);
        return new ReviewOutcome(summary);
    }

    public async Task<ReviewOutcome> RejectAsync(InterpretationId interpretationId, string? comment, CancellationToken cancellationToken)
    {
        var (target, group) = await LoadAsync(interpretationId, cancellationToken).ConfigureAwait(false);
        var reviewer = currentUser.Name;
        var now = clock.GetUtcNow();

        target.Reject(reviewer, comment, now);

        var openConflicts = await conflicts.ListOpenAsync(target.ProjectId, cancellationToken).ConfigureAwait(false);
        var conflict = openConflicts.FirstOrDefault(c => c.NormalizedTag == target.NormalizedTag && c.AttributeKey == target.AttributeKey);
        var remaining = group.Where(ConflictDetector.IsLive).Select(i => i.ProposedValue).Distinct().ToList();
        var resolved = false;
        if (conflict is not null && remaining.Count < 2)
        {
            conflict.ResolveByRejection(reviewer, comment, now);
            resolved = true;
        }

        var summary = $"Rejected {target.EntityTag} {target.AttributeKey} = {target.ProposedValue}"
            + (resolved
                ? remaining.Count == 1
                    ? $"; conflict closed, {remaining[0]} remains and still needs confirmation"
                    : "; conflict closed, no value remains"
                : string.Empty)
            + ".";
        auditLog.Record(AuditEvent.Record(target.ProjectId, now, reviewer, "review.interpretation-rejected", "interpretation", target.Id.Value,
            Truncate(summary + (string.IsNullOrWhiteSpace(comment) ? string.Empty : $" Comment: {comment.Trim()}"))));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        LogReview(logger, "rejected", target.EntityTag.Value, target.AttributeKey.Value);
        return new ReviewOutcome(summary);
    }

    public async Task<ReviewOutcome> AddConflictNoteAsync(ConflictId conflictId, string note, CancellationToken cancellationToken)
    {
        var conflict = await conflicts.FindAsync(conflictId, cancellationToken).ConfigureAwait(false)
            ?? throw NotFoundException.For("Conflict", conflictId);
        await EnsureActiveAsync(conflict.ProjectId, cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        conflict.AddNote(currentUser.Name, note, now);
        var summary = $"Left the {conflict.EntityTag} {conflict.AttributeKey} conflict unresolved: {conflict.Note}";
        auditLog.Record(AuditEvent.Record(conflict.ProjectId, now, currentUser.Name, "review.conflict-noted", "conflict", conflict.Id.Value, Truncate(summary)));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new ReviewOutcome(summary);
    }

    public async Task<IReadOnlyList<MissingInformationView>> ListMissingInformationAsync(ProjectId projectId, CancellationToken cancellationToken)
    {
        var live = (await interpretations.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false)).Where(ConflictDetector.IsLive).ToList();
        var observationList = await observations.GetManyAsync([.. live.SelectMany(i => i.ObservationIds).Distinct()], cancellationToken).ConfigureAwait(false);
        return
        [
            .. MissingInformationDetector.Detect(observationList.Select(o => new ObservedFact(o.EntityTag.Value, o.NormalizedTag, o.EntityCategory, o.AttributeKey.Value)))
                .Select(m => new MissingInformationView(m.Tag, m.Category, m.AttributeKey, m.Explanation)),
        ];
    }

    public async Task<IReadOnlyList<EngineeringEntityView>> ListEntitiesAsync(ProjectId projectId, CancellationToken cancellationToken)
    {
        var list = await entities.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        var accepted = (await views.ListAsync(projectId, cancellationToken).ConfigureAwait(false))
            .Where(v => v.Status == InterpretationStatus.Accepted)
            .ToList();
        return
        [
            .. list
                .OrderBy(e => e.NormalizedTag, StringComparer.Ordinal)
                .Select(e => new EngineeringEntityView(e.Id, e.Tag.Value, e.Category, e.TypeName, e.UpdatedAtUtc,
                [
                    .. e.Attributes
                        .OrderBy(a => a.Key.Value, StringComparer.Ordinal)
                        .Select(a => new ConfirmedAttributeView(a.Key.Value, a.Value.ToString(), a.UpdatedAtUtc,
                            accepted.Where(v => v.NormalizedTag == e.NormalizedTag && v.AttributeKey == a.Key.Value && v.Value == a.Value.ToString())
                                .OrderByDescending(v => v.ReviewedAtUtc)
                                .FirstOrDefault())),
                ])),
        ];
    }

    private async Task<(Interpretation Target, IReadOnlyList<Interpretation> Group)> LoadAsync(InterpretationId id, CancellationToken cancellationToken)
    {
        var target = await interpretations.FindAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw NotFoundException.For("Interpretation", id);
        await EnsureActiveAsync(target.ProjectId, cancellationToken).ConfigureAwait(false);
        var group = await interpretations.ListForAttributeAsync(target.ProjectId, target.NormalizedTag, target.AttributeKey, cancellationToken).ConfigureAwait(false);
        return (target, group);
    }

    private async Task EnsureActiveAsync(ProjectId projectId, CancellationToken cancellationToken)
    {
        var project = await projects.FindAsync(projectId, cancellationToken).ConfigureAwait(false)
            ?? throw NotFoundException.For("Project", projectId);
        project.EnsureActive();
    }

    private static string Truncate(string text) =>
        text.Length <= AuditEvent.SummaryMaxLength ? text : text[..(AuditEvent.SummaryMaxLength - 1)] + "…";

    [LoggerMessage(EventId = 1400, Level = LogLevel.Information, Message = "Interpretation {Action}: {Tag} {Key}")]
    private static partial void LogReview(ILogger logger, string action, string tag, string key);
}
