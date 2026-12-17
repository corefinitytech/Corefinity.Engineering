using Corefinity.Application.Common.Abstractions;
using Corefinity.Application.Common.Errors;
using Corefinity.Domain.Audit;
using Corefinity.Domain.Common;
using Corefinity.Domain.Conflicts;
using Corefinity.Domain.EngineeringEntities;
using Corefinity.Domain.Observations;
using Corefinity.Domain.Reviews;

using Microsoft.Extensions.Logging;

namespace Corefinity.Application.EngineeringData;

/// <summary>
/// The "Review changes" screen (D-029): every pending change to one attribute of one tagged item, shown as
/// current → proposed with Approve, Deny and Mark. Where documents disagree, every competing value is listed with its
/// sources, and the engineer chooses or types the final value. A typed value that no document states needs a reason.
/// </summary>
public interface IChangeReviewService
{
    Task<IReadOnlyList<ChangeView>> ListChangesAsync(ProjectId projectId, CancellationToken cancellationToken);

    /// <summary>
    /// Approves <paramref name="finalValue"/>. When a document states it, that value is confirmed with its sources;
    /// otherwise <paramref name="reason"/> is required and the value is recorded as the engineer's.
    /// </summary>
    Task<ReviewOutcome> ApproveAsync(ProjectId projectId, string tag, string attributeKey, string finalValue, string? reason, CancellationToken cancellationToken);

    /// <summary>Rejects every proposed value of the change; the attribute keeps its current value.</summary>
    Task<ReviewOutcome> DenyAsync(ProjectId projectId, string tag, string attributeKey, string? comment, CancellationToken cancellationToken);

    /// <summary>Puts or removes a mark to come back to the change later. Changes no value.</summary>
    Task<ReviewOutcome> SetMarkAsync(ProjectId projectId, string tag, string attributeKey, bool marked, string? note, CancellationToken cancellationToken);
}

internal sealed partial class ChangeReviewService(
    IProjectRepository projects,
    IInterpretationRepository interpretations,
    IObservationRepository observations,
    IConflictRepository conflicts,
    IEngineeringEntityRepository entities,
    IReviewMarkRepository marks,
    IReviewService reviews,
    InterpretationViewBuilder views,
    IAuditLog auditLog,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock,
    ILogger<ChangeReviewService> logger) : IChangeReviewService
{
    public async Task<IReadOnlyList<ChangeView>> ListChangesAsync(ProjectId projectId, CancellationToken cancellationToken)
    {
        var all = await views.ListAsync(projectId, cancellationToken).ConfigureAwait(false);
        var entityList = await entities.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        var markList = await marks.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false);

        var changes = new List<ChangeView>();
        foreach (var group in all.GroupBy(v => (v.NormalizedTag, v.AttributeKey)))
        {
            if (!group.Any(v => v.Status == InterpretationStatus.Proposed))
            {
                continue;
            }

            var live = group.Where(v => v.Status is InterpretationStatus.Proposed or InterpretationStatus.Accepted).ToList();
            var candidates = live
                .GroupBy(v => v.Value, StringComparer.Ordinal)
                .Select(byValue => new ChangeCandidate(
                    byValue.Key,
                    byValue.Any(v => v.Status == InterpretationStatus.Accepted),
                    [.. byValue.Select(v => v.Producer).Distinct(StringComparer.Ordinal)],
                    [.. byValue.SelectMany(v => v.Sources).DistinctBy(s => s.Id)]))
                .OrderByDescending(c => c.IsConfirmed)
                .ThenBy(c => c.Value, StringComparer.Ordinal)
                .ToList();
            var entity = entityList.FirstOrDefault(e => e.NormalizedTag == group.Key.NormalizedTag);
            var current = entity?.FindAttribute(AttributeKey.Create(group.Key.AttributeKey));
            var mark = markList.FirstOrDefault(m => m.NormalizedTag == group.Key.NormalizedTag && m.AttributeKey.Value == group.Key.AttributeKey);
            changes.Add(new ChangeView(
                group.First().EntityTag,
                group.Key.AttributeKey,
                current?.Value.ToString(),
                candidates,
                mark?.MarkedBy,
                mark?.MarkedAtUtc,
                mark?.Note));
        }

        return [.. changes.OrderByDescending(c => c.IsConflict).ThenBy(c => c.Tag, StringComparer.Ordinal).ThenBy(c => c.AttributeKey, StringComparer.Ordinal)];
    }

    public async Task<ReviewOutcome> ApproveAsync(ProjectId projectId, string tag, string attributeKey, string finalValue, string? reason, CancellationToken cancellationToken)
    {
        var (entityTag, key, group) = await LoadAsync(projectId, tag, attributeKey, cancellationToken).ConfigureAwait(false);
        var value = AttributeValue.Parse(finalValue);

        // A value a document states is confirmed through the normal path, so it keeps its sources.
        var stated = group.FirstOrDefault(i => i.Status == InterpretationStatus.Proposed && i.ProposedValue == value);
        if (stated is not null)
        {
            var outcome = await reviews.AcceptAsync(stated.Id, reason, cancellationToken).ConfigureAwait(false);
            await RemoveMarkAsync(projectId, entityTag, key, cancellationToken).ConfigureAwait(false);
            return outcome;
        }

        if (group.Any(i => i.Status == InterpretationStatus.Accepted && i.ProposedValue == value)
            && !group.Any(i => i.Status == InterpretationStatus.Proposed && i.ProposedValue != value))
        {
            throw new DomainException($"{entityTag} {key} is already confirmed as {value}.");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException(
                $"No document states {value} for {entityTag} {key}. Give a reason to set it as the final value, or pick one of the values from the documents.");
        }

        var reviewer = currentUser.Name;
        var now = clock.GetUtcNow();
        var decision = new EngineerDecision(reviewer, reason);
        foreach (var other in group.Where(ConflictDetector.IsLive))
        {
            other.Supersede(reviewer, $"Final value {value} set by {reviewer}: {decision.Reason}", now);
        }

        var openConflicts = await conflicts.ListOpenAsync(projectId, cancellationToken).ConfigureAwait(false);
        var conflict = openConflicts.FirstOrDefault(c => c.NormalizedTag == entityTag.Normalized && c.AttributeKey == key);
        conflict?.ResolveByEngineerValue(reviewer, decision.Reason, now);

        var entity = await entities.FindByTagAsync(projectId, entityTag.Normalized, cancellationToken).ConfigureAwait(false);
        var created = false;
        if (entity is null)
        {
            var supporting = await observations.GetManyAsync([.. group.SelectMany(i => i.ObservationIds).Distinct()], cancellationToken).ConfigureAwait(false);
            var category = supporting.Select(o => o.EntityCategory).FirstOrDefault(c => c is not null) ?? ReviewService.UnclassifiedCategory;
            var typeName = supporting.Select(o => o.EntityTypeName).FirstOrDefault(t => t is not null);
            entity = EngineeringEntity.Create(projectId, entityTag, category, typeName, null, now);
            entities.Add(entity);
            created = true;
        }

        var previous = entity.FindAttribute(key)?.Value;
        entity.SetEngineerValue(key, value, decision, now);
        await RemoveMarkAsync(projectId, entityTag, key, cancellationToken, save: false).ConfigureAwait(false);

        var summary = $"Set final value {entityTag} {key} = {value} (typed by {reviewer}; no document states it)"
            + (previous is not null && previous != value ? $" (was {previous})" : string.Empty)
            + (conflict is not null ? "; conflict resolved" : string.Empty)
            + (created ? $"; entity {entityTag} created" : string.Empty)
            + $". Reason: {decision.Reason}";
        Record(projectId, now, "review.final-value-set", entity.Id.Value, summary);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        LogChange(logger, "final value set", entityTag.Value, key.Value);
        return new ReviewOutcome(summary);
    }

    public async Task<ReviewOutcome> DenyAsync(ProjectId projectId, string tag, string attributeKey, string? comment, CancellationToken cancellationToken)
    {
        var (entityTag, key, group) = await LoadAsync(projectId, tag, attributeKey, cancellationToken).ConfigureAwait(false);
        var proposed = group.Where(i => i.Status == InterpretationStatus.Proposed).ToList();
        if (proposed.Count == 0)
        {
            throw new DomainException($"{entityTag} {key} has no pending change to deny.");
        }

        var reviewer = currentUser.Name;
        var now = clock.GetUtcNow();
        foreach (var interpretation in proposed)
        {
            interpretation.Reject(reviewer, comment, now);
        }

        var openConflicts = await conflicts.ListOpenAsync(projectId, cancellationToken).ConfigureAwait(false);
        var conflict = openConflicts.FirstOrDefault(c => c.NormalizedTag == entityTag.Normalized && c.AttributeKey == key);
        var stillLive = group.Where(ConflictDetector.IsLive).Select(i => i.ProposedValue).Distinct().Count();
        if (conflict is not null && stillLive < 2)
        {
            conflict.ResolveByDenial(reviewer, comment, now);
        }

        await RemoveMarkAsync(projectId, entityTag, key, cancellationToken, save: false).ConfigureAwait(false);
        var summary = $"Denied the change to {entityTag} {key}: rejected {string.Join(", ", proposed.Select(i => i.ProposedValue.ToString()).Distinct())}"
            + (conflict is not null && stillLive < 2 ? "; conflict closed" : string.Empty)
            + "; the current value is kept."
            + (string.IsNullOrWhiteSpace(comment) ? string.Empty : $" Comment: {comment.Trim()}");
        Record(projectId, now, "review.change-denied", proposed[0].Id.Value, summary);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        LogChange(logger, "denied", entityTag.Value, key.Value);
        return new ReviewOutcome(summary);
    }

    public async Task<ReviewOutcome> SetMarkAsync(ProjectId projectId, string tag, string attributeKey, bool marked, string? note, CancellationToken cancellationToken)
    {
        var (entityTag, key, _) = await LoadAsync(projectId, tag, attributeKey, cancellationToken).ConfigureAwait(false);
        var existing = await marks.FindAsync(projectId, entityTag.Normalized, key, cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        string summary;
        if (marked)
        {
            if (existing is not null)
            {
                return new ReviewOutcome($"{entityTag} {key} is already marked.");
            }

            var mark = ReviewMark.Create(projectId, entityTag, key, currentUser.Name, note, now);
            marks.Add(mark);
            summary = $"Marked {entityTag} {key} to come back to" + (mark.Note is null ? "." : $": {mark.Note}");
            Record(projectId, now, "review.change-marked", mark.Id.Value, summary);
        }
        else
        {
            if (existing is null)
            {
                return new ReviewOutcome($"{entityTag} {key} is not marked.");
            }

            marks.Remove(existing);
            summary = $"Removed the mark from {entityTag} {key}.";
            Record(projectId, now, "review.change-unmarked", existing.Id.Value, summary);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new ReviewOutcome(summary);
    }

    private async Task<(EntityTag Tag, AttributeKey Key, IReadOnlyList<Interpretation> Group)> LoadAsync(
        ProjectId projectId, string tag, string attributeKey, CancellationToken cancellationToken)
    {
        var project = await projects.FindAsync(projectId, cancellationToken).ConfigureAwait(false)
            ?? throw NotFoundException.For("Project", projectId);
        project.EnsureActive();
        var entityTag = EntityTag.Create(tag);
        var key = AttributeKey.Create(attributeKey);
        var group = await interpretations.ListForAttributeAsync(projectId, entityTag.Normalized, key, cancellationToken).ConfigureAwait(false);
        if (group.Count == 0)
        {
            throw new NotFoundException($"No value of {key} for {entityTag} has been imported.");
        }

        return (entityTag, key, group);
    }

    private async Task RemoveMarkAsync(ProjectId projectId, EntityTag tag, AttributeKey key, CancellationToken cancellationToken, bool save = true)
    {
        var existing = await marks.FindAsync(projectId, tag.Normalized, key, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return;
        }

        marks.Remove(existing);
        if (save)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private void Record(ProjectId projectId, DateTimeOffset now, string eventType, Guid subjectId, string summary) =>
        auditLog.Record(AuditEvent.Record(projectId, now, currentUser.Name, eventType, "change", subjectId,
            summary.Length <= AuditEvent.SummaryMaxLength ? summary : summary[..(AuditEvent.SummaryMaxLength - 1)] + "…"));

    [LoggerMessage(EventId = 1410, Level = LogLevel.Information, Message = "Change {Action}: {Tag} {Key}")]
    private static partial void LogChange(ILogger logger, string action, string tag, string key);
}
