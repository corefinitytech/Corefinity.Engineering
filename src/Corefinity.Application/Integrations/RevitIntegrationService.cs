using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

using Corefinity.Application.Common.Abstractions;
using Corefinity.Application.Common.Errors;
using Corefinity.Contracts.Common;
using Corefinity.Contracts.Revit;
using Corefinity.Domain.Audit;
using Corefinity.Domain.Common;
using Corefinity.Domain.EngineeringEntities;
using Corefinity.Domain.Models;
using Corefinity.OperationEngine.Mapping;

using Microsoft.Extensions.Logging;

using ModelSnapshot = Corefinity.Domain.Models.ModelSnapshot;

namespace Corefinity.Application.Integrations;

/// <summary>
/// Revit model identity, snapshots and element mapping (master specification §11, §15 step 7). Communication with
/// the add-in is only through versioned JSON packages in the exchange folder (D-026).
/// </summary>
public interface IRevitIntegrationService
{
    string ExchangeFolder { get; }

    Task<string> RequestSnapshotAsync(ProjectId projectId, IReadOnlyList<string> categories, CancellationToken cancellationToken);

    /// <summary>Imports every response from Revit that belongs to this project.</summary>
    Task<ExchangeOutcome> ReceiveAsync(ProjectId projectId, CancellationToken cancellationToken);

    Task<IReadOnlyList<RevitModelView>> ListModelsAsync(ProjectId projectId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ModelElementView>> ListElementsAsync(RevitModelId modelId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ModelReferenceView>> ListReferencesAsync(ProjectId projectId, CancellationToken cancellationToken);

    Task<string> LinkAsync(RevitModelId modelId, string elementUniqueId, string entityTag, CancellationToken cancellationToken);

    Task<string> LinkSuggestedAsync(RevitModelId modelId, CancellationToken cancellationToken);

    Task<string> UnlinkAsync(ModelReferenceId referenceId, CancellationToken cancellationToken);

    /// <summary>
    /// Asks Revit to select and zoom to the element(s) of this tag: the linked element if the tag is linked, otherwise
    /// elements of the latest snapshots whose Mark is the tag. Read-only in Revit. Returns what was requested.
    /// </summary>
    Task<string> ShowInRevitAsync(ProjectId projectId, string tag, string label, CancellationToken cancellationToken);
}

internal sealed partial class RevitIntegrationService(
    IProjectRepository projects,
    IRevitModelRepository models,
    IModelSnapshotRepository snapshots,
    IModelReferenceRepository references,
    IEngineeringEntityRepository entities,
    IEnumerable<IRevitResponseHandler> responseHandlers,
    IRevitExchange exchange,
    IJsonSchemaValidator schemaValidator,
    IAuditLog auditLog,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock,
    ILogger<RevitIntegrationService> logger) : IRevitIntegrationService
{
    private const int MaxReportedErrors = 5;

    public string ExchangeFolder => exchange.RootPath;

    public async Task<string> RequestSnapshotAsync(ProjectId projectId, IReadOnlyList<string> categories, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(categories);
        await RequireActiveProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        var list = categories.Select(c => c.Trim()).Where(c => c.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        if (list.Count is 0 or > 50 || list.Any(c => !CategoryPattern().IsMatch(c)))
        {
            throw new DomainException("Give 1 to 50 Revit category names such as OST_MechanicalEquipment.");
        }

        var now = clock.GetUtcNow();
        var request = new SnapshotRequest(new ContractHeader(RevitContractTypes.SnapshotRequest, RevitContractTypes.Version, Guid.NewGuid(), projectId.Value, now), list);
        var path = exchange.Send(RevitExchangeFolder.FileName(request.Header.ContractType, request.Header.PackageId), JsonSerializer.Serialize(request, ContractJson.Options));
        auditLog.Record(AuditEvent.Record(projectId, now, currentUser.Name, "revit.snapshot-requested", "project", projectId.Value,
            $"Requested a Revit model snapshot of {string.Join(", ", list)}."));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return path;
    }

    public async Task<ExchangeOutcome> ReceiveAsync(ProjectId projectId, CancellationToken cancellationToken)
    {
        await RequireActiveProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        var lines = new List<string>();
        foreach (var file in exchange.ListIncoming())
        {
            var bytes = exchange.Read(file.FileName, RevitDefaults.MaxResponseBytes);
            if (bytes is null)
            {
                lines.Add($"{file.FileName}: rejected, larger than {RevitDefaults.MaxResponseBytes / (1024 * 1024)} MB.");
                exchange.Archive(file.FileName, rejected: true);
                continue;
            }

            if (!TryReadHeader(bytes, out var contractType, out var packageProject))
            {
                lines.Add($"{file.FileName}: rejected, not a Corefinity package.");
                exchange.Archive(file.FileName, rejected: true);
                continue;
            }

            if (packageProject != projectId.Value)
            {
                continue; // Belongs to another project; it stays for that project.
            }

            var (line, accepted) = contractType switch
            {
                RevitContractTypes.ModelSnapshot => await ImportSnapshotAsync(projectId, file.FileName, bytes, cancellationToken).ConfigureAwait(false),
                _ when responseHandlers.FirstOrDefault(h => h.ContractType == contractType) is { } handler =>
                    await handler.HandleAsync(projectId, file.FileName, bytes, cancellationToken).ConfigureAwait(false),
                _ => ($"{file.FileName}: rejected, unexpected contract type '{contractType}'.", false),
            };
            lines.Add(line);
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false); // also keeps the audit of a rejection
            exchange.Archive(file.FileName, rejected: !accepted);
        }

        return new ExchangeOutcome(lines);
    }

    public async Task<IReadOnlyList<RevitModelView>> ListModelsAsync(ProjectId projectId, CancellationToken cancellationToken)
    {
        var list = await models.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        var links = await references.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        return
        [
            .. list.OrderBy(m => m.Title, StringComparer.CurrentCultureIgnoreCase).Select(m => new RevitModelView(m.Id, m.Title, m.PathName, m.DocumentCreationGuid,
                m.IsWorkshared, m.RegisteredAtUtc, m.LatestSnapshotId, m.LatestSnapshotAtUtc, m.LatestNumberOfSaves,
                links.Count(l => l.RevitModelId == m.Id && l.IsLinked))),
        ];
    }

    public async Task<IReadOnlyList<ModelElementView>> ListElementsAsync(RevitModelId modelId, CancellationToken cancellationToken)
    {
        var model = await models.FindAsync(modelId, cancellationToken).ConfigureAwait(false) ?? throw NotFoundException.For("Revit model", modelId);
        if (model.LatestSnapshotId is not { } snapshotId)
        {
            return [];
        }

        var snapshot = await snapshots.GetAsync(snapshotId, cancellationToken).ConfigureAwait(false) ?? throw NotFoundException.For("Snapshot", snapshotId);
        var entityList = await entities.ListByProjectAsync(model.ProjectId, cancellationToken).ConfigureAwait(false);
        var tagById = entityList.ToDictionary(e => e.Id, e => e.Tag.Value);
        var links = (await references.ListLinkedAsync(modelId, cancellationToken).ConfigureAwait(false)).ToDictionary(r => r.ElementUniqueId, StringComparer.Ordinal);
        var linkedEntities = links.Values.Select(r => r.EngineeringEntityId).ToHashSet();
        var suggestions = ElementMatcher.Suggest(snapshot.Elements, entityList.Where(e => !linkedEntities.Contains(e.Id)).ToDictionary(e => e.NormalizedTag, e => e.Tag.Value, StringComparer.Ordinal))
            .ToDictionary(s => s.Element.UniqueId, StringComparer.Ordinal);

        return
        [
            .. snapshot.Elements
                .OrderBy(e => e.Mark is null)
                .ThenBy(e => e.NormalizedMark, StringComparer.Ordinal)
                .ThenBy(e => e.ElementId)
                .Select(e =>
                {
                    links.TryGetValue(e.UniqueId, out var link);
                    var suggestion = link is null ? suggestions[e.UniqueId] : null;
                    return new ModelElementView(e.UniqueId, e.ElementId, e.Category, e.FamilyName, e.TypeName, e.Mark,
                        link?.Id, link is null ? null : tagById.GetValueOrDefault(link.EngineeringEntityId, "?"), link?.Status,
                        suggestion?.EntityTag, suggestion?.EntityTag is null ? null : suggestion.Reason,
                        [.. e.Parameters.Where(p => p.IsWritableText).Select(p => p.Name)]);
                }),
        ];
    }

    public async Task<IReadOnlyList<ModelReferenceView>> ListReferencesAsync(ProjectId projectId, CancellationToken cancellationToken)
    {
        var list = await references.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        var tagById = (await entities.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false)).ToDictionary(e => e.Id, e => e.Tag.Value);
        var titleById = (await models.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false)).ToDictionary(m => m.Id, m => m.Title);
        return
        [
            .. list.Where(r => r.IsLinked)
                .Select(r => new ModelReferenceView(r.Id, tagById.GetValueOrDefault(r.EngineeringEntityId, "?"), r.RevitModelId, titleById.GetValueOrDefault(r.RevitModelId, "?"),
                    r.ElementUniqueId, r.ElementId, r.Status, r.MatchMethod, r.LinkedBy, r.LinkedAtUtc))
                .OrderBy(r => r.EntityTag, StringComparer.Ordinal),
        ];
    }

    public async Task<string> LinkAsync(RevitModelId modelId, string elementUniqueId, string entityTag, CancellationToken cancellationToken)
    {
        var (model, snapshot) = await LoadLatestAsync(modelId, cancellationToken).ConfigureAwait(false);
        var element = snapshot.FindElement(elementUniqueId) ?? throw new DomainException("The element is not in the model's latest snapshot.");
        var entity = await entities.FindByTagAsync(model.ProjectId, EntityTag.Create(entityTag).Normalized, cancellationToken).ConfigureAwait(false)
            ?? throw new DomainException($"There is no engineering entity '{entityTag}'. Confirm at least one of its values first.");
        var method = element.NormalizedMark == entity.NormalizedTag ? ModelMatchMethod.MarkEqualsTag : ModelMatchMethod.Manual;
        var line = await CreateLinkAsync(model, snapshot, element, entity, method, cancellationToken).ConfigureAwait(false);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return line;
    }

    public async Task<string> LinkSuggestedAsync(RevitModelId modelId, CancellationToken cancellationToken)
    {
        var (model, snapshot) = await LoadLatestAsync(modelId, cancellationToken).ConfigureAwait(false);
        var linked = await references.ListLinkedAsync(modelId, cancellationToken).ConfigureAwait(false);
        var entityList = await entities.ListByProjectAsync(model.ProjectId, cancellationToken).ConfigureAwait(false);
        var linkedEntities = linked.Select(r => r.EngineeringEntityId).ToHashSet();
        var linkedElements = linked.Select(r => r.ElementUniqueId).ToHashSet(StringComparer.Ordinal);
        var candidates = entityList.Where(e => !linkedEntities.Contains(e.Id)).ToDictionary(e => e.NormalizedTag, StringComparer.Ordinal);
        var suggestions = ElementMatcher.Suggest(snapshot.Elements, candidates.ToDictionary(c => c.Key, c => c.Value.Tag.Value, StringComparer.Ordinal))
            .Where(s => s.IsUnambiguous && !linkedElements.Contains(s.Element.UniqueId))
            .ToList();
        if (suggestions.Count == 0)
        {
            return "No unambiguous Mark = tag matches to link.";
        }

        foreach (var suggestion in suggestions)
        {
            var tracked = await entities.FindByTagAsync(model.ProjectId, suggestion.Element.NormalizedMark!, cancellationToken).ConfigureAwait(false);
            await CreateLinkAsync(model, snapshot, suggestion.Element, tracked!, ModelMatchMethod.MarkEqualsTag, cancellationToken).ConfigureAwait(false);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return $"Linked {suggestions.Count} element(s) whose Mark equals an entity tag: {string.Join(", ", suggestions.Select(s => s.EntityTag))}.";
    }

    public async Task<string> UnlinkAsync(ModelReferenceId referenceId, CancellationToken cancellationToken)
    {
        var reference = await references.FindAsync(referenceId, cancellationToken).ConfigureAwait(false) ?? throw NotFoundException.For("Link", referenceId);
        await RequireActiveProjectAsync(reference.ProjectId, cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        reference.Unlink(currentUser.Name, now);
        var line = $"Removed the link to element {reference.ElementUniqueId}.";
        auditLog.Record(AuditEvent.Record(reference.ProjectId, now, currentUser.Name, "revit.element-unlinked", "model-reference", reference.Id.Value, line));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return line;
    }

    public async Task<string> ShowInRevitAsync(ProjectId projectId, string tag, string label, CancellationToken cancellationToken)
    {
        await RequireActiveProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        var entityTag = EntityTag.Create(tag);
        var modelList = await models.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        if (modelList.Count == 0)
        {
            return $"{entityTag} cannot be shown in Revit: no Revit model is registered yet. Request a snapshot on the Revit Model page.";
        }

        var targets = new Dictionary<RevitModelId, List<string>>();
        var entity = await entities.FindByTagAsync(projectId, entityTag.Normalized, cancellationToken).ConfigureAwait(false);
        if (entity is not null)
        {
            foreach (var reference in (await references.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false))
                         .Where(r => r.IsLinked && r.EngineeringEntityId == entity.Id))
            {
                Add(reference.RevitModelId, reference.ElementUniqueId);
            }
        }

        if (targets.Count == 0)
        {
            foreach (var model in modelList.Where(m => m.LatestSnapshotId is not null))
            {
                var snapshot = await snapshots.GetAsync(model.LatestSnapshotId!.Value, cancellationToken).ConfigureAwait(false);
                foreach (var element in snapshot?.Elements.Where(e => e.NormalizedMark == entityTag.Normalized) ?? [])
                {
                    Add(model.Id, element.UniqueId);
                }
            }
        }

        if (targets.Count == 0)
        {
            return $"{entityTag} is not linked to a Revit element, and no element in the latest snapshot has Mark '{entityTag}'.";
        }

        var now = clock.GetUtcNow();
        var lines = new List<string>();
        foreach (var (modelId, uniqueIds) in targets)
        {
            var model = modelList.First(m => m.Id == modelId);
            var request = new ShowElementsRequest(
                new ContractHeader(RevitContractTypes.ShowElementsRequest, RevitContractTypes.Version, Guid.NewGuid(), projectId.Value, now),
                new RevitModelIdentity(model.DocumentCreationGuid, model.Title, model.PathName, model.IsWorkshared, model.LatestVersionGuid, model.LatestNumberOfSaves),
                string.IsNullOrWhiteSpace(label) ? entityTag.Value : label.Trim()[..Math.Min(label.Trim().Length, 300)],
                [.. uniqueIds.Take(100)]);
            exchange.Send(RevitExchangeFolder.FileName(request.Header.ContractType, request.Header.PackageId), JsonSerializer.Serialize(request, ContractJson.Options));
            lines.Add($"Asked Revit to select {entityTag} in '{model.Title}' ({uniqueIds.Count} element(s)). Revit does it when the model is the active document and Revit is idle.");
        }

        return string.Join(" ", lines);

        void Add(RevitModelId modelId, string uniqueId)
        {
            if (!targets.TryGetValue(modelId, out var list))
            {
                targets[modelId] = list = [];
            }

            if (!list.Contains(uniqueId, StringComparer.Ordinal))
            {
                list.Add(uniqueId);
            }
        }
    }

    private async Task<string> CreateLinkAsync(RevitModel model, ModelSnapshot snapshot, SnapshotElement element, EngineeringEntity entity, ModelMatchMethod method, CancellationToken cancellationToken)
    {
        var linked = await references.ListLinkedAsync(model.Id, cancellationToken).ConfigureAwait(false);
        if (linked.Any(r => r.EngineeringEntityId == entity.Id))
        {
            throw new DomainException($"{entity.Tag} is already linked to an element of this model. Remove that link first.");
        }

        if (linked.Any(r => r.ElementUniqueId == element.UniqueId))
        {
            throw new DomainException("This element is already linked to another entity. Remove that link first.");
        }

        var now = clock.GetUtcNow();
        var reference = ModelReference.Link(model.ProjectId, entity.Id, snapshot, element, method, currentUser.Name, now);
        references.Add(reference);
        var line = $"Linked {entity.Tag} to {element.Category} {element.ElementId} (Mark '{element.Mark}') in '{model.Title}'.";
        auditLog.Record(AuditEvent.Record(model.ProjectId, now, currentUser.Name, "revit.element-linked", "model-reference", reference.Id.Value,
            line + (method == ModelMatchMethod.Manual ? " Chosen manually." : " Mark equals tag.")));
        return line;
    }

    private async Task<(RevitModel Model, ModelSnapshot Snapshot)> LoadLatestAsync(RevitModelId modelId, CancellationToken cancellationToken)
    {
        var model = await models.FindAsync(modelId, cancellationToken).ConfigureAwait(false) ?? throw NotFoundException.For("Revit model", modelId);
        await RequireActiveProjectAsync(model.ProjectId, cancellationToken).ConfigureAwait(false);
        var snapshot = model.LatestSnapshotId is { } id ? await snapshots.GetAsync(id, cancellationToken).ConfigureAwait(false) : null;
        return (model, snapshot ?? throw new DomainException("This model has no snapshot yet. Request one from Revit first."));
    }

    private async Task<(string Line, bool Accepted)> ImportSnapshotAsync(ProjectId projectId, string fileName, byte[] bytes, CancellationToken cancellationToken)
    {
        var json = Encoding.UTF8.GetString(bytes);
        var errors = schemaValidator.Validate(RevitContractSchemas.Get(RevitContractTypes.ModelSnapshot), json, MaxReportedErrors);
        ModelSnapshot? snapshotEntity = null;
        Contracts.Revit.ModelSnapshot? package = null;
        if (errors.Count == 0)
        {
            try
            {
                package = JsonSerializer.Deserialize<Contracts.Revit.ModelSnapshot>(json, ContractJson.Options);
            }
            catch (JsonException ex)
            {
                errors = [new ContractValidationError(ex.Path ?? "$", ContractErrorCodes.InvalidFormat, ex.Message)];
            }
        }

        var now = clock.GetUtcNow();
        if (package is null || errors.Count > 0)
        {
            return Reject(projectId, fileName, now, string.Join(" ", errors.Select(e => $"{e.Path}: {e.Message}")));
        }

        if (await snapshots.PackageExistsAsync(projectId, package.Header.PackageId, cancellationToken).ConfigureAwait(false))
        {
            return ($"{fileName}: already imported.", true);
        }

        var model = await models.FindByCreationGuidAsync(projectId, package.Model.DocumentCreationGuid, cancellationToken).ConfigureAwait(false);
        var registered = model is null;
        if (model is null)
        {
            model = RevitModel.Register(projectId, package.Model.DocumentCreationGuid, package.Model.Title, package.Model.PathName, package.Model.IsWorkshared, now);
            models.Add(model);
        }

        try
        {
            snapshotEntity = ModelSnapshot.Capture(
                model,
                package.Header.PackageId,
                Convert.ToHexStringLower(SHA256.HashData(bytes)),
                package.Header.CreatedAtUtc,
                now,
                currentUser.Name,
                $"Revit {package.Host.VersionNumber} ({package.Host.VersionBuild}), add-in {package.Host.AddinVersion}",
                package.Model.Title,
                package.Model.PathName,
                package.Model.IsWorkshared,
                package.Model.VersionGuid,
                package.Model.NumberOfSaves,
                package.Categories,
                package.Elements.Select(e => new SnapshotElementData(e.UniqueId, e.ElementId, e.Category, e.FamilyName, e.TypeName, e.Mark,
                    [.. e.Parameters.Select(p => new SnapshotParameter(p.Name, (ModelParameterStorage)(int)p.Storage, p.Value, p.IsReadOnly, p.IsShared, p.IsBuiltIn))])));
        }
        catch (DomainException ex)
        {
            if (registered)
            {
                models.Remove(model);
            }

            return Reject(projectId, fileName, now, ex.Message);
        }

        snapshots.Add(snapshotEntity);
        model.RecordSnapshot(snapshotEntity);
        var missing = 0;
        foreach (var reference in await references.ListLinkedAsync(model.Id, cancellationToken).ConfigureAwait(false))
        {
            reference.CheckAgainst(snapshotEntity);
            missing += reference.Status == ModelReferenceStatus.Missing ? 1 : 0;
        }

        var line = $"{fileName}: snapshot of '{model.Title}' with {snapshotEntity.ElementCount} element(s)"
            + (registered ? " (new model registered)" : string.Empty)
            + (missing > 0 ? $"; {missing} linked element(s) are missing from the model" : string.Empty) + ".";
        auditLog.Record(AuditEvent.Record(projectId, now, currentUser.Name, "revit.snapshot-imported", "revit-model", model.Id.Value, line));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        LogSnapshot(logger, model.Title, snapshotEntity.ElementCount);
        return (line, true);
    }

    private (string, bool) Reject(ProjectId projectId, string fileName, DateTimeOffset now, string reason)
    {
        var line = $"{fileName}: rejected. {reason}";
        auditLog.Record(AuditEvent.Record(projectId, now, currentUser.Name, "revit.response-rejected", "project", projectId.Value,
            line.Length <= AuditEvent.SummaryMaxLength ? line : line[..(AuditEvent.SummaryMaxLength - 1)] + "…"));
        return (line, false);
    }

    private static bool TryReadHeader(byte[] bytes, out string contractType, out Guid projectId)
    {
        contractType = string.Empty;
        projectId = Guid.Empty;
        try
        {
            using var document = JsonDocument.Parse(bytes);
            var header = document.RootElement.GetProperty("header");
            contractType = header.GetProperty("contractType").GetString() ?? string.Empty;
            return header.GetProperty("projectId").TryGetGuid(out projectId);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return false;
        }
    }

    private async Task RequireActiveProjectAsync(ProjectId projectId, CancellationToken cancellationToken)
    {
        var project = await projects.FindAsync(projectId, cancellationToken).ConfigureAwait(false) ?? throw NotFoundException.For("Project", projectId);
        project.EnsureActive();
    }

    [GeneratedRegex("^OST_[A-Za-z0-9_]{1,96}$", RegexOptions.CultureInvariant)]
    private static partial Regex CategoryPattern();

    [LoggerMessage(EventId = 1500, Level = LogLevel.Information, Message = "Revit snapshot imported: {Model}, {Elements} element(s)")]
    private static partial void LogSnapshot(ILogger logger, string model, int elements);
}

/// <summary>Handles one kind of response from Revit (execution results are handled by the operation module).</summary>
internal interface IRevitResponseHandler
{
    string ContractType { get; }

    Task<(string Line, bool Accepted)> HandleAsync(ProjectId projectId, string fileName, byte[] bytes, CancellationToken cancellationToken);
}
