using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

using Corefinity.Application.Common.Abstractions;
using Corefinity.Application.Common.Errors;
using Corefinity.Contracts.Cad;
using Corefinity.Contracts.Common;
using Corefinity.Contracts.Revit;
using Corefinity.Domain.Audit;
using Corefinity.Domain.Common;
using Corefinity.Domain.HvacBuild;
using Corefinity.Domain.Models;

namespace Corefinity.Application.HvacBuild;

/// <summary>
/// The HVAC builder (D-030): read a DWG plan, turn its blocks and duct lines into Revit elements through project
/// rules, have an engineer approve the plan, and send it to the Revit add-in, which creates everything in one
/// transaction or nothing.
/// </summary>
public interface IHvacBuilderService
{
    Task<DrawingSummary> ReadDrawingAsync(string path, CancellationToken cancellationToken);

    Task<IReadOnlyList<BuildRuleView>> ListRulesAsync(ProjectId projectId, CancellationToken cancellationToken);

    /// <summary>Adds the rule, or updates the rule of the same kind for the same block or layer.</summary>
    Task<string> SaveRuleAsync(ProjectId projectId, BuildRuleSpec spec, CancellationToken cancellationToken);

    Task<string> DeleteRuleAsync(BuildRuleId ruleId, CancellationToken cancellationToken);

    /// <summary>Asks the add-in for the active model's levels, family types, duct types and duct systems.</summary>
    /// <summary>Asks Revit for the active model's catalog, linking the given models into it first when not linked yet.</summary>
    Task<string> RequestCatalogAsync(ProjectId projectId, IReadOnlyList<string>? linkModelPaths, CancellationToken cancellationToken);

    Task<string> RequestCatalogAsync(ProjectId projectId, CancellationToken cancellationToken) => RequestCatalogAsync(projectId, null, cancellationToken);

    Task<CatalogView?> GetCatalogAsync(RevitModelId modelId, CancellationToken cancellationToken);

    Task<CreatePlanOutcome> CreatePlanAsync(CreatePlanRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Designs the HVAC of every room in the model's latest catalog (its own and its linked models' rooms) and makes
    /// one draft build plan per level (D-031). Nothing reaches Revit until each plan is approved and sent.
    /// </summary>
    Task<DesignOutcome> DesignFromRoomsAsync(ProjectId projectId, RevitModelId modelId, CancellationToken cancellationToken);

    /// <summary>The project's HVAC design basis (D-032); the default basis, revision 0, until one is saved.</summary>
    Task<DesignBasisView> GetDesignBasisAsync(ProjectId projectId, CancellationToken cancellationToken);

    /// <summary>Saves the design basis as a new revision. Throws <see cref="DomainException"/> listing what is wrong.</summary>
    Task<string> SaveDesignBasisAsync(ProjectId projectId, HvacDesign.DesignBasisDocument basis, CancellationToken cancellationToken);

    Task<IReadOnlyList<BuildPlanView>> ListPlansAsync(ProjectId projectId, CancellationToken cancellationToken);

    Task<IReadOnlyList<BuildItemView>> ListItemsAsync(BuildPlanId planId, CancellationToken cancellationToken);

    Task<string> ApproveAsync(BuildPlanId planId, CancellationToken cancellationToken);

    Task<string> DiscardAsync(BuildPlanId planId, CancellationToken cancellationToken);

    /// <summary>Writes the build package of an approved plan to the exchange folder.</summary>
    Task<string> SendAsync(BuildPlanId planId, CancellationToken cancellationToken);
}

internal sealed class HvacBuilderService(
    IProjectRepository projects,
    IRevitModelRepository models,
    IBuildRuleRepository rules,
    IBuildPlanRepository plans,
    IModelCatalogRepository catalogs,
    IDesignBasisRepository bases,
    IEnumerable<ICadReader> readers,
    IRevitExchange exchange,
    IAuditLog auditLog,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock) : IHvacBuilderService
{
    public Task<DrawingSummary> ReadDrawingAsync(string path, CancellationToken cancellationToken)
    {
        var layout = Read(path, cancellationToken);
        var blocks = layout.Blocks
            .GroupBy(b => b.Name.Trim().ToUpperInvariant())
            .Select(g => new DrawingBlockSummary(g.First().Name, string.Join(", ", g.Select(b => b.Layer).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal)), g.Count(),
                g.Any(b => b.Attributes.Count > 0) ? string.Join(", ", g.SelectMany(b => b.Attributes.Keys).Distinct(StringComparer.OrdinalIgnoreCase)) : null))
            .OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var lines = layout.Polylines
            .GroupBy(p => p.Layer.Trim().ToUpperInvariant())
            .Select(g => new DrawingLayerSummary(g.First().Layer, g.Count(),
                Math.Round(g.Sum(p => p.Points.Zip(p.Points.Skip(1), (a, b) => a.DistanceTo(b)).Sum()) / 1000, 2)))
            .OrderBy(l => l.Layer, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return Task.FromResult(new DrawingSummary(layout.SourceName, layout.Units, blocks, lines, layout.Labels.Count, layout.Warnings));
    }

    public async Task<IReadOnlyList<BuildRuleView>> ListRulesAsync(ProjectId projectId, CancellationToken cancellationToken)
    {
        var list = await rules.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        return [.. list.OrderBy(r => r.Kind).ThenBy(r => r.Source, StringComparer.OrdinalIgnoreCase).Select(BuildRuleView.From)];
    }

    public async Task<string> SaveRuleAsync(ProjectId projectId, BuildRuleSpec spec, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(spec);
        await RequireActiveProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        var normalized = BuildRule.Normalize(spec.Source);
        var existing = (await rules.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(r => r.Kind == spec.Kind && r.NormalizedSource == normalized);
        BuildRule rule;
        string verb;
        if (existing is null)
        {
            rule = BuildRule.Create(projectId, spec, currentUser.Name, now);
            rules.Add(rule);
            verb = "Added";
        }
        else
        {
            existing.Update(spec, currentUser.Name, now);
            rule = existing;
            verb = "Updated";
        }

        var summary = $"{verb} rule: {BuildRuleView.From(rule).Describe()}.";
        Audit(projectId, now, "build.rule-saved", rule.Id.Value, summary);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return summary;
    }

    public async Task<string> DeleteRuleAsync(BuildRuleId ruleId, CancellationToken cancellationToken)
    {
        var rule = await rules.FindAsync(ruleId, cancellationToken).ConfigureAwait(false) ?? throw NotFoundException.For("Build rule", ruleId);
        await RequireActiveProjectAsync(rule.ProjectId, cancellationToken).ConfigureAwait(false);
        var summary = $"Deleted rule: {BuildRuleView.From(rule).Describe()}.";
        rules.Remove(rule);
        Audit(rule.ProjectId, clock.GetUtcNow(), "build.rule-deleted", rule.Id.Value, summary);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return summary;
    }

    public async Task<string> RequestCatalogAsync(ProjectId projectId, IReadOnlyList<string>? linkModelPaths, CancellationToken cancellationToken)
    {
        await RequireActiveProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        var links = (linkModelPaths ?? []).Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim().Trim('"')).ToList();
        foreach (var link in links)
        {
            if (!Path.IsPathFullyQualified(link) || !link.EndsWith(".rvt", StringComparison.OrdinalIgnoreCase) || !File.Exists(link))
            {
                throw new InputFileException($"The model to link must be an existing .rvt file given by its full path: {link}");
            }
        }

        var now = clock.GetUtcNow();
        var request = new CatalogRequest(new ContractHeader(BuildContractTypes.CatalogRequest, RevitContractTypes.Version, Guid.NewGuid(), projectId.Value, now), links.Count > 0 ? links : null);
        var path = exchange.Send(RevitExchangeFolder.FileName(request.Header.ContractType, request.Header.PackageId), JsonSerializer.Serialize(request, ContractJson.Options));
        Audit(projectId, now, "build.catalog-requested", projectId.Value, "Asked Revit for the active model's levels, family types, duct types and duct systems.");
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return path;
    }

    public async Task<CatalogView?> GetCatalogAsync(RevitModelId modelId, CancellationToken cancellationToken)
    {
        var record = await catalogs.LatestAsync(modelId, cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            return null;
        }

        var catalog = JsonSerializer.Deserialize<ModelCatalog>(record.Content, ContractJson.Options)!;
        return new CatalogView(
            record.CapturedAtUtc,
            [.. catalog.Levels.OrderBy(l => l.ElevationMm).Select(l => l.Name)],
            [.. catalog.FamilyTypes],
            [.. catalog.DuctTypes],
            [.. catalog.DuctSystemTypes.Order(StringComparer.OrdinalIgnoreCase)]);
    }

    public async Task<CreatePlanOutcome> CreatePlanAsync(CreatePlanRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await RequireActiveProjectAsync(request.ProjectId, cancellationToken).ConfigureAwait(false);
        var model = await models.FindAsync(request.ModelId, cancellationToken).ConfigureAwait(false) ?? throw NotFoundException.For("Revit model", request.ModelId);
        if (model.ProjectId != request.ProjectId)
        {
            throw new DomainException("That Revit model belongs to another project.");
        }

        var ruleList = await rules.ListByProjectAsync(request.ProjectId, cancellationToken).ConfigureAwait(false);
        if (ruleList.Count == 0)
        {
            throw new DomainException("Add at least one rule first: which block or layer becomes which Revit type.");
        }

        var layout = Read(request.DrawingPath, cancellationToken);
        var draft = BuildPlanner.Plan(layout, ruleList, request.OriginXMm, request.OriginYMm);
        if (draft.Items.Count == 0)
        {
            throw new DomainException("No block or layer on this drawing matches a rule. " + string.Join(" ", draft.Notes.Take(5)));
        }

        string hash;
        await using (var stream = File.OpenRead(request.DrawingPath))
        {
            hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
        }

        var now = clock.GetUtcNow();
        var plan = BuildPlan.Create(request.ProjectId, model.Id, layout.SourceName, hash, request.LevelName, request.OriginXMm, request.OriginYMm, draft.Items, currentUser.Name, now);
        plans.Add(plan);
        var summary = $"Build plan from {layout.SourceName} for '{model.Title}', level {plan.LevelName}: {Count(plan)}.";
        Audit(request.ProjectId, now, "build.plan-created", plan.Id.Value, summary);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new CreatePlanOutcome(plan.Id, summary, draft.Notes);
    }

    public async Task<DesignOutcome> DesignFromRoomsAsync(ProjectId projectId, RevitModelId modelId, CancellationToken cancellationToken)
    {
        await RequireActiveProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        var model = await models.FindAsync(modelId, cancellationToken).ConfigureAwait(false) ?? throw NotFoundException.For("Revit model", modelId);
        if (model.ProjectId != projectId)
        {
            throw new DomainException("That Revit model belongs to another project.");
        }

        var record = await catalogs.LatestAsync(modelId, cancellationToken).ConfigureAwait(false)
            ?? throw new DomainException("Request the catalog from Revit first: it carries the rooms of the model and of its linked models.");
        var catalog = JsonSerializer.Deserialize<ModelCatalog>(record.Content, ContractJson.Options)!;
        if (catalog.Rooms is not { Count: > 0 } rooms)
        {
            throw new DomainException("The model's catalog has no placed rooms. Link the architectural model (or place rooms), then request the catalog again.");
        }

        var (fromCatalog, missing) = HvacDesign.DesignRules.FromCatalog(catalog);
        if (fromCatalog is null)
        {
            throw new DomainException(missing!);
        }

        var basis = await GetDesignBasisAsync(projectId, cancellationToken).ConfigureAwait(false);
        var design = HvacDesign.HvacDesigner.Design(rooms, catalog.Levels, basis.Document.Apply(fromCatalog), catalog.Beams);
        var hash = Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(record.Content)));
        var now = clock.GetUtcNow();
        var created = new List<BuildPlanId>();
        foreach (var level in design.Levels)
        {
            var plan = BuildPlan.Create(projectId, model.Id, $"Design from rooms of '{model.Title}'", hash, level.LevelName, 0, 0, level.Items, currentUser.Name, now, level.ElevationMm);
            plans.Add(plan);
            created.Add(plan.Id);
        }

        var basisNote = basis.Revision == 0 ? "the default design basis (not yet saved for this project)" : $"design basis revision {basis.Revision}";
        var summary = $"HVAC design for '{model.Title}' on {basisNote}: {string.Join(" ", design.Notes)} {created.Count} draft plan(s), one per level. Review each, then Approve and Send.";
        Audit(projectId, now, "build.design-created", model.Id.Value, summary.Length > 1000 ? summary[..1000] : summary);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new DesignOutcome(summary, design.Rooms, [.. design.Levels.SelectMany(l => l.Notes)], created) { Checks = design.Checks };
    }

    public async Task<DesignBasisView> GetDesignBasisAsync(ProjectId projectId, CancellationToken cancellationToken)
    {
        var saved = await bases.FindByProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        if (saved is null)
        {
            return new DesignBasisView(HvacDesign.DesignBasisDocument.Default, 0, null, null);
        }

        var document = JsonSerializer.Deserialize<HvacDesign.DesignBasisDocument>(saved.Content, BasisJson)
            ?? throw new DomainException("The saved design basis could not be read.");
        return new DesignBasisView(document, saved.Revision, saved.UpdatedBy, saved.UpdatedAtUtc);
    }

    public async Task<string> SaveDesignBasisAsync(ProjectId projectId, HvacDesign.DesignBasisDocument basis, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(basis);
        await RequireActiveProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        var problems = basis.Validate();
        if (problems.Count > 0)
        {
            throw new DomainException(string.Join(" ", problems));
        }

        var content = JsonSerializer.Serialize(basis, BasisJson);
        var now = clock.GetUtcNow();
        var saved = await bases.FindByProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        if (saved is null)
        {
            saved = DesignBasis.Create(projectId, content, currentUser.Name, now);
            bases.Add(saved);
        }
        else
        {
            saved.Update(content, currentUser.Name, now);
        }

        var missing = basis.MissingForLoads();
        var summary = $"Saved design basis revision {saved.Revision} with {basis.SpaceTypes.Count} space type(s)."
            + (missing.Count > 0 ? $" Still needed for load calculation: {string.Join(", ", missing)}." : " Complete for load calculation.");
        Audit(projectId, now, "build.design-basis-saved", saved.Id.Value, summary);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return summary;
    }

    private static readonly JsonSerializerOptions BasisJson = new(JsonSerializerDefaults.Web) { WriteIndented = false };

    public async Task<IReadOnlyList<BuildPlanView>> ListPlansAsync(ProjectId projectId, CancellationToken cancellationToken)
    {
        var list = await plans.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        var modelTitles = (await models.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false)).ToDictionary(m => m.Id, m => m.Title);
        return [.. list.OrderByDescending(p => p.CreatedAtUtc).Select(p => new BuildPlanView(
            p.Id, p.DrawingName, modelTitles.GetValueOrDefault(p.RevitModelId, "?"), p.LevelName, p.Status, Count(p),
            p.CreatedBy, p.CreatedAtUtc, p.ApprovedBy, p.ResultMessage))];
    }

    public async Task<IReadOnlyList<BuildItemView>> ListItemsAsync(BuildPlanId planId, CancellationToken cancellationToken)
    {
        var plan = await plans.FindAsync(planId, cancellationToken).ConfigureAwait(false) ?? throw NotFoundException.For("Build plan", planId);
        return [.. plan.Items.OrderBy(i => i.Sequence).Select(BuildItemView.From)];
    }

    public async Task<string> ApproveAsync(BuildPlanId planId, CancellationToken cancellationToken)
    {
        var plan = await LoadAsync(planId, cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        plan.Approve(currentUser.Name, now);
        var summary = $"Approved build plan from {plan.DrawingName}: {Count(plan)}.";
        Audit(plan.ProjectId, now, "build.plan-approved", plan.Id.Value, summary);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return summary;
    }

    public async Task<string> DiscardAsync(BuildPlanId planId, CancellationToken cancellationToken)
    {
        var plan = await LoadAsync(planId, cancellationToken).ConfigureAwait(false);
        plan.Discard();
        var summary = $"Discarded build plan from {plan.DrawingName}.";
        Audit(plan.ProjectId, clock.GetUtcNow(), "build.plan-discarded", plan.Id.Value, summary);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return summary;
    }

    public async Task<string> SendAsync(BuildPlanId planId, CancellationToken cancellationToken)
    {
        var plan = await LoadAsync(planId, cancellationToken).ConfigureAwait(false);
        var model = await models.FindAsync(plan.RevitModelId, cancellationToken).ConfigureAwait(false) ?? throw NotFoundException.For("Revit model", plan.RevitModelId);
        var now = clock.GetUtcNow();
        var package = new BuildPackage(
            new ContractHeader(BuildContractTypes.BuildPackage, RevitContractTypes.Version, Guid.NewGuid(), plan.ProjectId.Value, now),
            new RevitModelIdentity(model.DocumentCreationGuid, model.Title, model.PathName, model.IsWorkshared, model.LatestVersionGuid, model.LatestNumberOfSaves),
            plan.LevelName,
            [.. plan.Items.OrderBy(i => i.Sequence).Select(i => new BuildItemSpec(
                i.ItemId, (BuildItemKind)(int)i.Kind, i.Tag, i.FamilyName, i.TypeName, i.SystemTypeName,
                i.X, i.Y, i.X2, i.Y2, i.OffsetMm, i.RotationDegrees, i.WidthMm, i.HeightMm, i.DiameterMm, i.TopOffsetMm))],
            plan.LevelElevationMm);
        plan.MarkSent(package.Header.PackageId, now);
        exchange.Send(RevitExchangeFolder.FileName(package.Header.ContractType, package.Header.PackageId), JsonSerializer.Serialize(package, ContractJson.Options));
        var summary = $"Sent build plan from {plan.DrawingName} to '{model.Title}': {Count(plan)}. Revit builds it when the model is open and Revit is idle; then press Receive.";
        Audit(plan.ProjectId, now, "build.plan-sent", plan.Id.Value, summary);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return summary;
    }

    internal static string Count(BuildPlan plan)
    {
        var equipment = plan.Items.Count(i => i.Kind == BuildElementKind.Equipment);
        var terminals = plan.Items.Count(i => i.Kind == BuildElementKind.AirTerminal);
        var ducts = plan.Items.Where(i => i.Kind == BuildElementKind.Duct).ToList();
        var metres = ducts.Sum(d => d.LengthMm ?? 0) / 1000;
        return string.Create(CultureInfo.InvariantCulture, $"{equipment} equipment, {terminals} air terminal(s), {ducts.Count} duct(s) ({metres:0.#} m)");
    }

    private CadLayout Read(string path, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new InputFileException("Choose a DWG or DXF drawing.");
        }

        var extension = Path.GetExtension(path).ToLowerInvariant();
        var reader = readers.FirstOrDefault(r => r.FileExtensions.Contains(extension, StringComparer.Ordinal))
            ?? throw new InputFileException($"'{extension}' drawings cannot be read. Use DWG or DXF.");
        try
        {
            return reader.Read(path, cancellationToken);
        }
        catch (CadReadException ex)
        {
            throw new InputFileException(ex.Message, ex);
        }
    }

    private async Task<BuildPlan> LoadAsync(BuildPlanId planId, CancellationToken cancellationToken)
    {
        var plan = await plans.FindAsync(planId, cancellationToken).ConfigureAwait(false) ?? throw NotFoundException.For("Build plan", planId);
        await RequireActiveProjectAsync(plan.ProjectId, cancellationToken).ConfigureAwait(false);
        return plan;
    }

    private async Task RequireActiveProjectAsync(ProjectId projectId, CancellationToken cancellationToken)
    {
        var project = await projects.FindAsync(projectId, cancellationToken).ConfigureAwait(false) ?? throw NotFoundException.For("Project", projectId);
        project.EnsureActive();
    }

    private void Audit(ProjectId projectId, DateTimeOffset at, string action, Guid subjectId, string summary) =>
        auditLog.Record(AuditEvent.Record(projectId, at, currentUser.Name, action, "build", subjectId, summary.Length > 2000 ? summary[..2000] : summary));
}
