using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Corefinity.Application.Common.Abstractions;
using Corefinity.Application.Integrations;
using Corefinity.Contracts.Common;
using Corefinity.Contracts.Revit;
using Corefinity.Domain.Audit;
using Corefinity.Domain.Common;
using Corefinity.Domain.Operations;

namespace Corefinity.Application.Operations;

/// <summary>
/// Reconciles an execution result from Revit with the operations that were sent (§12 "Postconditions", §15 step 11):
/// records what happened, and completes an operation only when Revit read back exactly the requested value.
/// </summary>
internal sealed class ExecutionResultHandler(
    IModelOperationRepository operations,
    IExecutionRecordRepository executions,
    IJsonSchemaValidator schemaValidator,
    IAuditLog auditLog,
    ICurrentUser currentUser,
    TimeProvider clock) : IRevitResponseHandler
{
    public string ContractType => RevitContractTypes.ExecutionResult;

    public async Task<(string Line, bool Accepted)> HandleAsync(ProjectId projectId, string fileName, byte[] bytes, CancellationToken cancellationToken)
    {
        var json = Encoding.UTF8.GetString(bytes);
        var errors = schemaValidator.Validate(RevitContractSchemas.Get(RevitContractTypes.ExecutionResult), json, 5);
        ExecutionResult? result = null;
        if (errors.Count == 0)
        {
            try
            {
                result = JsonSerializer.Deserialize<ExecutionResult>(json, ContractJson.Options);
            }
            catch (JsonException ex)
            {
                return Reject(projectId, fileName, ex.Message);
            }
        }

        if (result is null)
        {
            return Reject(projectId, fileName, string.Join(" ", errors.Select(e => $"{e.Path}: {e.Message}")));
        }

        if (await executions.ResultExistsAsync(projectId, result.Header.PackageId, cancellationToken).ConfigureAwait(false))
        {
            return ($"{fileName}: already imported.", true);
        }

        var sent = await operations.ListByPackageAsync(projectId, result.OperationPackageId, cancellationToken).ConfigureAwait(false);
        if (sent.Count == 0)
        {
            return Reject(projectId, fileName, $"No operations were sent in package {result.OperationPackageId}.");
        }

        var byId = sent.ToDictionary(o => o.Id.Value);
        if (result.Operations.Any(r => !byId.ContainsKey(r.OperationId)) || result.Operations.Select(r => r.OperationId).Distinct().Count() != result.Operations.Count)
        {
            return Reject(projectId, fileName, "The result lists operations that were not in the package, or lists one twice.");
        }

        var now = clock.GetUtcNow();
        var items = new List<ExecutionItem>();
        foreach (var item in result.Operations)
        {
            var operation = byId[item.OperationId];
            var kind = (OperationResultKind)(int)item.Outcome;
            items.Add(new ExecutionItem(operation.Id, kind, item.ValueBefore, item.ValueAfter, item.Message));
            if (operation.Status == OperationStatus.Executing)
            {
                operation.RecordResult(kind, item.ValueBefore, item.ValueAfter, item.Message, now);
            }
        }

        foreach (var missing in sent.Where(o => o.Status == OperationStatus.Executing && result.Operations.All(r => r.OperationId != o.Id.Value)))
        {
            missing.RecordResult(OperationResultKind.Failed, null, null, "Revit's result did not mention this operation.", now);
        }

        var record = ExecutionRecord.Record(projectId, sent[0].RevitModelId, result.OperationPackageId, result.Header.PackageId, (ExecutionOutcome)(int)result.Outcome,
            string.IsNullOrWhiteSpace(result.Message) ? result.Outcome.ToString() : result.Message,
            $"Revit {result.Host.VersionNumber} ({result.Host.VersionBuild}), add-in {result.Host.AddinVersion}",
            Convert.ToHexStringLower(SHA256.HashData(bytes)), result.Model?.NumberOfSaves, result.Header.CreatedAtUtc, now, currentUser.Name, items);
        executions.Add(record);

        var completed = sent.Count(o => o.Status == OperationStatus.Completed);
        var line = $"{fileName}: execution {result.Outcome}. {completed} of {sent.Count} operation(s) completed and verified. {result.Message}";
        auditLog.Record(AuditEvent.Record(projectId, now, currentUser.Name, "operation.execution-recorded", "execution-record", record.Id.Value, OperationService.Truncate(line)));
        return (line, true);
    }

    private (string, bool) Reject(ProjectId projectId, string fileName, string reason)
    {
        var line = $"{fileName}: rejected. {reason}";
        auditLog.Record(AuditEvent.Record(projectId, clock.GetUtcNow(), currentUser.Name, "revit.response-rejected", "project", projectId.Value, OperationService.Truncate(line)));
        return (line, false);
    }
}
