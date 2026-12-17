using System.Text;
using System.Text.Json;

using Corefinity.Application.Common.Abstractions;
using Corefinity.Application.Integrations;
using Corefinity.Contracts.Common;
using Corefinity.Contracts.Revit;
using Corefinity.Domain.Audit;
using Corefinity.Domain.Common;
using Corefinity.Domain.HvacBuild;

namespace Corefinity.Application.HvacBuild;

/// <summary>Records what Revit built for a build package (D-030).</summary>
internal sealed class BuildResultHandler(
    IBuildPlanRepository plans,
    IJsonSchemaValidator schemaValidator,
    IAuditLog auditLog,
    ICurrentUser currentUser,
    TimeProvider clock) : IRevitResponseHandler
{
    public string ContractType => BuildContractTypes.BuildResult;

    public async Task<(string Line, bool Accepted)> HandleAsync(ProjectId projectId, string fileName, byte[] bytes, CancellationToken cancellationToken)
    {
        var (result, error) = ResponseReader.Read<BuildResult>(schemaValidator, ContractType, bytes);
        if (result is null)
        {
            return Reject(projectId, fileName, error!);
        }

        var plan = await plans.FindByPackageAsync(projectId, result.BuildPackageId, cancellationToken).ConfigureAwait(false);
        if (plan is null)
        {
            return Reject(projectId, fileName, $"No build plan was sent as package {result.BuildPackageId}.");
        }

        if (plan.Status != BuildPlanStatus.Sent)
        {
            return ($"{fileName}: already recorded (the plan is {plan.Status}).", true);
        }

        var ids = plan.Items.Select(i => i.ItemId).ToHashSet();
        if (result.Items.Any(i => !ids.Contains(i.ItemId)) || result.Items.Select(i => i.ItemId).Distinct().Count() != result.Items.Count)
        {
            return Reject(projectId, fileName, "The result lists items that were not in the plan, or lists one twice.");
        }

        var status = result.Outcome switch
        {
            PackageOutcome.Completed => BuildPlanStatus.Completed,
            PackageOutcome.PartiallyCompleted => BuildPlanStatus.PartiallyCompleted,
            PackageOutcome.Rejected => BuildPlanStatus.Rejected,
            _ => BuildPlanStatus.Failed,
        };
        var now = clock.GetUtcNow();
        plan.ApplyResult(status, string.IsNullOrWhiteSpace(result.Message) ? result.Outcome.ToString() : result.Message,
            result.Items.ToDictionary(i => i.ItemId, i => (i.Built, i.ElementUniqueId, (string?)i.Message)), now);
        var built = plan.Items.Count(i => i.Status == BuildItemStatus.Built);
        var line = $"{fileName}: build {result.Outcome}. {built} of {plan.Items.Count} item(s) built in Revit. {result.Message}";
        auditLog.Record(AuditEvent.Record(projectId, now, currentUser.Name, "build.result-recorded", "build", plan.Id.Value, Truncate(line)));
        return (line, true);
    }

    private (string, bool) Reject(ProjectId projectId, string fileName, string reason)
    {
        var line = $"{fileName}: rejected. {reason}";
        auditLog.Record(AuditEvent.Record(projectId, clock.GetUtcNow(), currentUser.Name, "revit.response-rejected", "project", projectId.Value, Truncate(line)));
        return (line, false);
    }

    internal static string Truncate(string text) => text.Length > AuditEvent.SummaryMaxLength ? text[..AuditEvent.SummaryMaxLength] : text;
}

/// <summary>Keeps the catalog Revit reported for a registered model (D-030).</summary>
internal sealed class ModelCatalogHandler(
    IRevitModelRepository models,
    IModelCatalogRepository catalogs,
    IJsonSchemaValidator schemaValidator,
    IAuditLog auditLog,
    ICurrentUser currentUser,
    TimeProvider clock) : IRevitResponseHandler
{
    public string ContractType => BuildContractTypes.ModelCatalog;

    public async Task<(string Line, bool Accepted)> HandleAsync(ProjectId projectId, string fileName, byte[] bytes, CancellationToken cancellationToken)
    {
        var (catalog, error) = ResponseReader.Read<ModelCatalog>(schemaValidator, ContractType, bytes);
        if (catalog is null)
        {
            return Reject(projectId, fileName, error!);
        }

        if (await catalogs.PackageExistsAsync(projectId, catalog.Header.PackageId, cancellationToken).ConfigureAwait(false))
        {
            return ($"{fileName}: already imported.", true);
        }

        var model = await models.FindByCreationGuidAsync(projectId, catalog.Model.DocumentCreationGuid, cancellationToken).ConfigureAwait(false);
        if (model is null)
        {
            return Reject(projectId, fileName, $"'{catalog.Model.Title}' is not registered in this project. Request a model snapshot first (Revit Model page), then the catalog again.");
        }

        var now = clock.GetUtcNow();
        catalogs.Add(ModelCatalogRecord.Record(projectId, model.Id, catalog.Header.PackageId, catalog.Header.CreatedAtUtc, now, Encoding.UTF8.GetString(bytes)));
        var line = $"{fileName}: catalog of '{model.Title}': {catalog.Levels.Count} level(s), {catalog.FamilyTypes.Count} equipment and air terminal type(s), " +
            $"{catalog.DuctTypes.Count} duct type(s), {catalog.DuctSystemTypes.Count} duct system(s).";
        auditLog.Record(AuditEvent.Record(projectId, now, currentUser.Name, "build.catalog-received", "revit-model", model.Id.Value, BuildResultHandler.Truncate(line)));
        return (line, true);
    }

    private (string, bool) Reject(ProjectId projectId, string fileName, string reason)
    {
        var line = $"{fileName}: rejected. {reason}";
        auditLog.Record(AuditEvent.Record(projectId, clock.GetUtcNow(), currentUser.Name, "revit.response-rejected", "project", projectId.Value, BuildResultHandler.Truncate(line)));
        return (line, false);
    }
}

internal static class ResponseReader
{
    public static (T? Value, string? Error) Read<T>(IJsonSchemaValidator validator, string contractType, byte[] bytes)
        where T : class
    {
        var json = Encoding.UTF8.GetString(bytes);
        var errors = validator.Validate(RevitContractSchemas.Get(contractType), json, 5);
        if (errors.Count > 0)
        {
            return (null, string.Join(" ", errors.Select(e => $"{e.Path}: {e.Message}")));
        }

        try
        {
            return (JsonSerializer.Deserialize<T>(json, ContractJson.Options), null);
        }
        catch (JsonException ex)
        {
            return (null, ex.Message);
        }
    }
}
