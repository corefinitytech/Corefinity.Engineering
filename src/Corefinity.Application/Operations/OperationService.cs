using System.Text.Json;

using Corefinity.Application.Common.Abstractions;
using Corefinity.Application.Common.Errors;
using Corefinity.Application.EngineeringData;
using Corefinity.Contracts.Common;
using Corefinity.Contracts.Revit;
using Corefinity.Domain.Audit;
using Corefinity.Domain.Common;
using Corefinity.Domain.EngineeringEntities;
using Corefinity.Domain.Models;
using Corefinity.Domain.Observations;
using Corefinity.Domain.Operations;
using Corefinity.OperationEngine.Planning;

using Microsoft.Extensions.Logging;

using ModelSnapshot = Corefinity.Domain.Models.ModelSnapshot;

namespace Corefinity.Application.Operations;

/// <summary>
/// Prepare, approve and send model operations (master specification §12, §15 steps 8–10). Results come back through
/// <see cref="ExecutionResultHandler"/> when the engineer receives responses from Revit.
/// </summary>
public interface IOperationService
{
    Task<IReadOnlyList<ParameterMappingView>> ListMappingsAsync(ProjectId projectId, CancellationToken cancellationToken);

    Task<string> SetMappingAsync(ProjectId projectId, string attributeKey, string parameterName, CancellationToken cancellationToken);

    Task<string> RemoveMappingAsync(ParameterMappingId mappingId, CancellationToken cancellationToken);

    Task<PlanOutcome> PrepareAsync(ProjectId projectId, CancellationToken cancellationToken);

    Task<IReadOnlyList<OperationView>> ListOperationsAsync(ProjectId projectId, CancellationToken cancellationToken);

    Task<string> ApproveAsync(ModelOperationId operationId, string? comment, CancellationToken cancellationToken);

    Task<string> RejectAsync(ModelOperationId operationId, string? comment, CancellationToken cancellationToken);

    /// <summary>Re-checks every approved operation and writes one package per model to the exchange folder.</summary>
    Task<string> SendApprovedAsync(ProjectId projectId, CancellationToken cancellationToken);

    Task<string> SetAsideAsync(ModelOperationId operationId, string reason, CancellationToken cancellationToken);

    Task<IReadOnlyList<ExecutionRecordView>> ListExecutionsAsync(ProjectId projectId, CancellationToken cancellationToken);
}

internal sealed partial class OperationService(
    IProjectRepository projects,
    IParameterMappingRepository mappings,
    IModelOperationRepository operations,
    IExecutionRecordRepository executions,
    IEngineeringEntityRepository entities,
    IModelReferenceRepository references,
    IRevitModelRepository models,
    IModelSnapshotRepository snapshots,
    InterpretationViewBuilder interpretationViews,
    IRevitExchange exchange,
    IAuditLog auditLog,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock,
    ILogger<OperationService> logger) : IOperationService
{
    public async Task<IReadOnlyList<ParameterMappingView>> ListMappingsAsync(ProjectId projectId, CancellationToken cancellationToken) =>
    [
        .. (await mappings.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false))
            .OrderBy(m => m.AttributeKey.Value, StringComparer.Ordinal)
            .Select(m => new ParameterMappingView(m.Id, m.AttributeKey.Value, m.ParameterName, m.CreatedBy, m.CreatedAtUtc)),
    ];

    public async Task<string> SetMappingAsync(ProjectId projectId, string attributeKey, string parameterName, CancellationToken cancellationToken)
    {
        await RequireActiveProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        var key = AttributeKey.Create(attributeKey);
        if ((await mappings.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false)).Any(m => m.AttributeKey == key))
        {
            throw new DomainException($"'{key}' is already mapped. Remove that mapping first.");
        }

        var now = clock.GetUtcNow();
        var mapping = ParameterMapping.Create(projectId, key, parameterName, currentUser.Name, now);
        mappings.Add(mapping);
        var line = $"Confirmed values of '{key}' will be proposed for the Revit text parameter '{mapping.ParameterName}'.";
        auditLog.Record(AuditEvent.Record(projectId, now, currentUser.Name, "operation.mapping-added", "parameter-mapping", mapping.Id.Value, line));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return line;
    }

    public async Task<string> RemoveMappingAsync(ParameterMappingId mappingId, CancellationToken cancellationToken)
    {
        var mapping = await mappings.FindAsync(mappingId, cancellationToken).ConfigureAwait(false) ?? throw NotFoundException.For("Mapping", mappingId);
        await RequireActiveProjectAsync(mapping.ProjectId, cancellationToken).ConfigureAwait(false);
        mappings.Remove(mapping);
        var line = $"Removed the mapping of '{mapping.AttributeKey}' to '{mapping.ParameterName}'. Existing operations are unchanged.";
        auditLog.Record(AuditEvent.Record(mapping.ProjectId, clock.GetUtcNow(), currentUser.Name, "operation.mapping-removed", "parameter-mapping", mapping.Id.Value, line));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return line;
    }

    public async Task<PlanOutcome> PrepareAsync(ProjectId projectId, CancellationToken cancellationToken)
    {
        await RequireActiveProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        var mappingList = await mappings.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        if (mappingList.Count == 0)
        {
            throw new DomainException("Map at least one attribute to a Revit text parameter first.");
        }

        var referenceList = await references.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        if (!referenceList.Any(r => r.IsLinked))
        {
            throw new DomainException("No engineering entity is linked to a Revit element yet. Link them on the Revit Model page.");
        }

        var latest = new Dictionary<RevitModelId, ModelSnapshot>();
        foreach (var model in await models.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false))
        {
            if (model.LatestSnapshotId is { } id && await snapshots.GetAsync(id, cancellationToken).ConfigureAwait(false) is { } snapshot)
            {
                latest[model.Id] = snapshot;
            }
        }

        var accepted = (await interpretationViews.ListAsync(projectId, cancellationToken).ConfigureAwait(false)).Where(v => v.Status == InterpretationStatus.Accepted).ToList();
        ValueBasis Basis(EngineeringEntity entity, AttributeKey key)
        {
            var attribute = entity.FindAttribute(key)!;
            if (attribute.IsEngineerValue)
            {
                return new ValueBasis(null, $"Final value typed by {attribute.SetBy} (no document states it): {attribute.Reason}");
            }

            var value = attribute.Value.ToString();
            var basis = accepted.Where(v => v.NormalizedTag == entity.NormalizedTag && v.AttributeKey == key.Value && v.Value == value)
                .OrderByDescending(v => v.ReviewedAtUtc).FirstOrDefault();
            return basis is null
                ? new ValueBasis(null, "Confirmed value without a recorded interpretation.")
                : new ValueBasis(basis.Id, $"Confirmed by {basis.ReviewedBy}. {basis.SourcesText}");
        }

        var existing = await operations.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        var plan = OperationPlanner.Plan(new PlanningInput(
            await entities.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false), referenceList, mappingList, latest, existing, Basis));

        var now = clock.GetUtcNow();
        var proposed = plan.Where(p => p.Proposal is not null).Select(p => ModelOperation.Propose(p.Proposal!, currentUser.Name, now)).ToList();
        operations.AddRange(proposed);
        foreach (var operation in proposed)
        {
            auditLog.Record(AuditEvent.Record(projectId, now, currentUser.Name, "operation.proposed", "model-operation", operation.Id.Value,
                Truncate($"Proposed {operation.EntityTag} '{operation.ParameterName}': '{operation.ExpectedPreviousValue}' → '{operation.NewValue}' (element {operation.ElementId}).")));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new PlanOutcome(proposed.Count, [.. plan.Select(p => $"{p.EntityTag} {p.AttributeKey} → {p.ParameterName}: {p.Note}")]);
    }

    public async Task<IReadOnlyList<OperationView>> ListOperationsAsync(ProjectId projectId, CancellationToken cancellationToken)
    {
        var titles = (await models.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false)).ToDictionary(m => m.Id, m => m.Title);
        return
        [
            .. (await operations.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false))
                .OrderBy(o => !o.IsOpen)
                .ThenByDescending(o => o.CreatedAtUtc)
                .Select(o => new OperationView(o.Id, o.Status, o.EntityTag, titles.GetValueOrDefault(o.RevitModelId, "?"), o.ElementUniqueId, o.ElementId, o.ElementMark,
                    o.AttributeKey.Value, o.ParameterName, o.ExpectedPreviousValue, o.NewValue, o.SupportingSources, o.CreatedBy, o.CreatedAtUtc,
                    o.ApprovedBy, o.ApprovedAtUtc, o.ReviewComment, o.SentAtUtc, o.ObservedBefore, o.ObservedAfter, o.CompletedAtUtc, o.Message)),
        ];
    }

    public Task<string> ApproveAsync(ModelOperationId operationId, string? comment, CancellationToken cancellationToken) =>
        ChangeAsync(operationId, "operation.approved", (o, now) =>
        {
            o.Approve(currentUser.Name, comment, now);
            return $"Approved {o.EntityTag} '{o.ParameterName}': '{o.ExpectedPreviousValue}' → '{o.NewValue}' (fingerprint {o.ApprovedFingerprint![..12]}).";
        }, cancellationToken);

    public Task<string> RejectAsync(ModelOperationId operationId, string? comment, CancellationToken cancellationToken) =>
        ChangeAsync(operationId, "operation.rejected", (o, now) =>
        {
            o.Reject(currentUser.Name, comment, now);
            return $"Rejected {o.EntityTag} '{o.ParameterName}' → '{o.NewValue}'. Nothing will be sent.";
        }, cancellationToken);

    public Task<string> SetAsideAsync(ModelOperationId operationId, string reason, CancellationToken cancellationToken) =>
        ChangeAsync(operationId, "operation.set-aside", (o, now) =>
        {
            o.SetAsideWithoutResult(currentUser.Name, reason, now);
            return $"Set aside {o.EntityTag} '{o.ParameterName}' without a result: {reason}";
        }, cancellationToken);

    public async Task<string> SendApprovedAsync(ProjectId projectId, CancellationToken cancellationToken)
    {
        await RequireActiveProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        var approved = await operations.ListByStatusAsync(projectId, OperationStatus.Approved, cancellationToken).ConfigureAwait(false);
        if (approved.Count == 0)
        {
            return "No approved operations to send.";
        }

        var now = clock.GetUtcNow();
        var referenceList = (await references.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false)).ToDictionary(r => r.Id);
        var lines = new List<string>();
        foreach (var group in approved.GroupBy(o => o.RevitModelId))
        {
            var model = await models.FindAsync(group.Key, cancellationToken).ConfigureAwait(false) ?? throw NotFoundException.For("Revit model", group.Key);
            var latest = model.LatestSnapshotId is { } id ? await snapshots.GetAsync(id, cancellationToken).ConfigureAwait(false) : null;
            var current = new List<ModelOperation>();
            foreach (var operation in group)
            {
                if (OperationPlanner.CheckStillCurrent(operation, referenceList.GetValueOrDefault(operation.ModelReferenceId), latest) is { } stale)
                {
                    operation.MarkStaleBeforeSending(stale, now);
                    lines.Add($"{operation.EntityTag} '{operation.ParameterName}': not sent. {stale}");
                    auditLog.Record(AuditEvent.Record(projectId, now, currentUser.Name, "operation.stale", "model-operation", operation.Id.Value, Truncate(stale)));
                }
                else
                {
                    current.Add(operation);
                }
            }

            if (current.Count == 0)
            {
                continue;
            }

            var package = new OperationPackage(
                new ContractHeader(RevitContractTypes.OperationPackage, RevitContractTypes.Version, Guid.NewGuid(), projectId.Value, now),
                new RevitModelIdentity(model.DocumentCreationGuid, model.Title, model.PathName, model.IsWorkshared, model.LatestVersionGuid, model.LatestNumberOfSaves),
                [.. current.Select(o => new ParameterOperation(o.Id.Value, o.ElementUniqueId, o.ElementMark, o.ParameterName, o.ExpectedPreviousValue, o.NewValue))]);
            foreach (var operation in current)
            {
                operation.MarkExecuting(package.Header.PackageId, now);
            }

            // Saved as Executing before the file exists: if writing fails the operations stay visibly unsent-for-review
            // rather than a package reaching Revit that the database does not know about.
            auditLog.Record(AuditEvent.Record(projectId, now, currentUser.Name, "operation.sent", "revit-model", model.Id.Value,
                $"Sent {current.Count} approved operation(s) to '{model.Title}' in package {package.Header.PackageId}."));
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            exchange.Send(RevitExchangeFolder.FileName(package.Header.ContractType, package.Header.PackageId), JsonSerializer.Serialize(package, ContractJson.Options));
            LogSent(logger, current.Count, model.Title);
            lines.Add($"Sent {current.Count} operation(s) to '{model.Title}'. Revit applies them only if the model is open and every precondition still holds; then press Receive from Revit.");
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return string.Join(Environment.NewLine, lines);
    }

    public async Task<IReadOnlyList<ExecutionRecordView>> ListExecutionsAsync(ProjectId projectId, CancellationToken cancellationToken)
    {
        var titles = (await models.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false)).ToDictionary(m => m.Id, m => m.Title);
        return
        [
            .. (await executions.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false))
                .OrderByDescending(e => e.ReceivedAtUtc)
                .Select(e => new ExecutionRecordView(e.Id, titles.GetValueOrDefault(e.RevitModelId, "?"), e.Outcome, e.Message, e.ExecutedAtUtc, e.ReceivedAtUtc, e.HostVersion, e.Items.Count)),
        ];
    }

    private async Task<string> ChangeAsync(ModelOperationId operationId, string action, Func<ModelOperation, DateTimeOffset, string> change, CancellationToken cancellationToken)
    {
        var operation = await operations.FindAsync(operationId, cancellationToken).ConfigureAwait(false) ?? throw NotFoundException.For("Operation", operationId);
        await RequireActiveProjectAsync(operation.ProjectId, cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        var line = change(operation, now);
        auditLog.Record(AuditEvent.Record(operation.ProjectId, now, currentUser.Name, action, "model-operation", operation.Id.Value, Truncate(line)));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return line;
    }

    private async Task RequireActiveProjectAsync(ProjectId projectId, CancellationToken cancellationToken)
    {
        var project = await projects.FindAsync(projectId, cancellationToken).ConfigureAwait(false) ?? throw NotFoundException.For("Project", projectId);
        project.EnsureActive();
    }

    internal static string Truncate(string text) =>
        text.Length <= AuditEvent.SummaryMaxLength ? text : text[..(AuditEvent.SummaryMaxLength - 1)] + "…";

    [LoggerMessage(EventId = 1600, Level = LogLevel.Information, Message = "Sent {Count} operation(s) to {Model}")]
    private static partial void LogSent(ILogger logger, int count, string model);
}
