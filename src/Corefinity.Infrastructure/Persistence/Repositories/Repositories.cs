using Corefinity.Application.Common.Abstractions;
using Corefinity.Domain.Audit;
using Corefinity.Domain.Common;
using Corefinity.Domain.Conflicts;
using Corefinity.Domain.Documents;
using Corefinity.Domain.EngineeringEntities;
using Corefinity.Domain.HvacBuild;
using Corefinity.Domain.Models;
using Corefinity.Domain.Observations;
using Corefinity.Domain.Operations;
using Corefinity.Domain.Projects;
using Corefinity.Domain.Reviews;
using Corefinity.Domain.Sources;

using Microsoft.EntityFrameworkCore;

namespace Corefinity.Infrastructure.Persistence.Repositories;

internal sealed class UnitOfWork(CorefinityDbContext context) : IUnitOfWork
{
    public Task SaveChangesAsync(CancellationToken cancellationToken) => context.SaveChangesAsync(cancellationToken);
}

internal sealed class ProjectRepository(CorefinityDbContext context) : IProjectRepository
{
    public Task<Project?> FindAsync(ProjectId id, CancellationToken cancellationToken) =>
        context.Projects.SingleOrDefaultAsync(p => p.Id == id, cancellationToken);

    public Task<bool> CodeExistsAsync(ProjectCode code, CancellationToken cancellationToken) =>
        context.Projects.AnyAsync(p => p.Code == code, cancellationToken);

    public async Task<IReadOnlyList<Project>> ListAsync(CancellationToken cancellationToken) =>
        await context.Projects.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(Project project) => context.Projects.Add(project);
}

internal sealed class DocumentRepository(CorefinityDbContext context) : IDocumentRepository
{
    public Task<Document?> FindAsync(DocumentId id, CancellationToken cancellationToken) =>
        context.Documents.SingleOrDefaultAsync(d => d.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Document>> ListByProjectAsync(ProjectId projectId, CancellationToken cancellationToken) =>
        await context.Documents.AsNoTracking().Where(d => d.ProjectId == projectId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<Document?> FindByRevisionAsync(DocumentRevisionId revisionId, CancellationToken cancellationToken) =>
        context.Documents.SingleOrDefaultAsync(d => d.Revisions.Any(r => r.Id == revisionId), cancellationToken);

    public void Add(Document document) => context.Documents.Add(document);
}

internal sealed class AuditLog(CorefinityDbContext context) : IAuditLog
{
    public void Record(AuditEvent auditEvent) => context.AuditEvents.Add(auditEvent);

    public async Task<IReadOnlyList<AuditEvent>> ListAsync(ProjectId projectId, int maxCount, CancellationToken cancellationToken) =>
        await context.AuditEvents.AsNoTracking()
            .Where(e => e.ProjectId == projectId)
            .OrderByDescending(e => e.OccurredAtUtc)
            .Take(maxCount)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}

internal sealed class SourceReferenceRepository(CorefinityDbContext context) : ISourceReferenceRepository
{
    public void AddRange(IEnumerable<SourceReference> references) => context.SourceReferences.AddRange(references);

    public async Task<IReadOnlyList<SourceReference>> ListByRevisionAsync(DocumentRevisionId revisionId, int skip, int take, CancellationToken cancellationToken) =>
        await context.SourceReferences.AsNoTracking()
            .Where(s => s.DocumentRevisionId == revisionId)
            // Document order: by kind, then sheet/table, row, column, paragraph. Casts on a TPH hierarchy
            // translate to the subclass columns (NULL for other kinds).
            .OrderBy(s => EF.Property<string>(s, "Kind"))
            .ThenBy(s => ((SpreadsheetCellReference)s).Worksheet)
            .ThenBy(s => ((DocumentTableCellReference)s).TableNumber)
            .ThenBy(s => ((DocumentTableCellReference)s).RowNumber)
            .ThenBy(s => ((DocumentTableCellReference)s).ColumnNumber)
            .ThenBy(s => ((SpreadsheetCellReference)s).RowNumber)
            .ThenBy(s => ((SpreadsheetCellReference)s).ColumnNumber)
            .ThenBy(s => ((DocumentParagraphReference)s).ParagraphNumber)
            .ThenBy(s => s.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<int> CountByRevisionAsync(DocumentRevisionId revisionId, CancellationToken cancellationToken) =>
        context.SourceReferences.CountAsync(s => s.DocumentRevisionId == revisionId, cancellationToken);

    public async Task<IReadOnlyList<SourceReference>> GetManyAsync(IReadOnlyCollection<SourceReferenceId> ids, CancellationToken cancellationToken) =>
        await context.SourceReferences.AsNoTracking().Where(s => ids.Contains(s.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<SourceReference>> FindByLocationKeysAsync(
        DocumentRevisionId revisionId, IReadOnlyCollection<string> locationKeys, CancellationToken cancellationToken) =>
        await context.SourceReferences.AsNoTracking()
            .Where(s => s.DocumentRevisionId == revisionId && locationKeys.Contains(s.LocationKey))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}

internal sealed class ContractImportRepository(CorefinityDbContext context) : IContractImportRepository
{
    public void Add(ContractImport contractImport) => context.ContractImports.Add(contractImport);

    public Task<ContractImport?> FindAcceptedAsync(ProjectId projectId, Guid packageId, CancellationToken cancellationToken) =>
        context.ContractImports.AsNoTracking()
            .SingleOrDefaultAsync(i => i.ProjectId == projectId && i.PackageId == packageId && i.Status == ContractImportStatus.Accepted, cancellationToken);

    public async Task<IReadOnlyList<ContractImport>> ListByProjectAsync(ProjectId projectId, CancellationToken cancellationToken) =>
        await context.ContractImports.AsNoTracking()
            .Where(i => i.ProjectId == projectId)
            .OrderByDescending(i => i.ImportedAtUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}

internal sealed class ObservationRepository(CorefinityDbContext context) : IObservationRepository
{
    public void AddRange(IEnumerable<Observation> observations) => context.Observations.AddRange(observations);

    public async Task<IReadOnlyList<Observation>> GetManyAsync(IReadOnlyCollection<ObservationId> ids, CancellationToken cancellationToken) =>
        await context.Observations.AsNoTracking().Where(o => ids.Contains(o.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class InterpretationRepository(CorefinityDbContext context) : IInterpretationRepository
{
    public void AddRange(IEnumerable<Interpretation> interpretations) => context.Interpretations.AddRange(interpretations);

    public Task<Interpretation?> FindAsync(InterpretationId id, CancellationToken cancellationToken) =>
        context.Interpretations.SingleOrDefaultAsync(i => i.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Interpretation>> ListForAttributeAsync(
        ProjectId projectId, string normalizedTag, AttributeKey attributeKey, CancellationToken cancellationToken) =>
        await context.Interpretations
            .Where(i => i.ProjectId == projectId && i.NormalizedTag == normalizedTag && i.AttributeKey == attributeKey)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<Interpretation>> ListByProjectAsync(ProjectId projectId, CancellationToken cancellationToken) =>
        await context.Interpretations.AsNoTracking()
            .Where(i => i.ProjectId == projectId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}

internal sealed class ConflictRepository(CorefinityDbContext context) : IConflictRepository
{
    public void AddRange(IEnumerable<Conflict> conflicts) => context.Conflicts.AddRange(conflicts);

    public Task<Conflict?> FindAsync(ConflictId id, CancellationToken cancellationToken) =>
        context.Conflicts.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Conflict>> ListOpenAsync(ProjectId projectId, CancellationToken cancellationToken) =>
        await context.Conflicts.Where(c => c.ProjectId == projectId && c.Status == ConflictStatus.Open).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Conflict>> ListByProjectAsync(ProjectId projectId, CancellationToken cancellationToken) =>
        await context.Conflicts.AsNoTracking().Where(c => c.ProjectId == projectId).ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class EngineeringEntityRepository(CorefinityDbContext context) : IEngineeringEntityRepository
{
    public void Add(EngineeringEntity entity) => context.EngineeringEntities.Add(entity);

    public Task<EngineeringEntity?> FindByTagAsync(ProjectId projectId, string normalizedTag, CancellationToken cancellationToken) =>
        context.EngineeringEntities.SingleOrDefaultAsync(e => e.ProjectId == projectId && e.NormalizedTag == normalizedTag, cancellationToken);

    public async Task<IReadOnlyList<EngineeringEntity>> ListByProjectAsync(ProjectId projectId, CancellationToken cancellationToken) =>
        await context.EngineeringEntities.AsNoTracking().Where(e => e.ProjectId == projectId).ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class RevitModelRepository(CorefinityDbContext context) : IRevitModelRepository
{
    public void Add(RevitModel model) => context.RevitModels.Add(model);

    public void Remove(RevitModel model) => context.RevitModels.Remove(model);

    public Task<RevitModel?> FindAsync(RevitModelId id, CancellationToken cancellationToken) =>
        context.RevitModels.SingleOrDefaultAsync(m => m.Id == id, cancellationToken);

    public Task<RevitModel?> FindByCreationGuidAsync(ProjectId projectId, Guid documentCreationGuid, CancellationToken cancellationToken) =>
        context.RevitModels.SingleOrDefaultAsync(m => m.ProjectId == projectId && m.DocumentCreationGuid == documentCreationGuid, cancellationToken);

    public async Task<IReadOnlyList<RevitModel>> ListByProjectAsync(ProjectId projectId, CancellationToken cancellationToken) =>
        await context.RevitModels.AsNoTracking().Where(m => m.ProjectId == projectId).ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class ModelSnapshotRepository(CorefinityDbContext context) : IModelSnapshotRepository
{
    public void Add(ModelSnapshot snapshot) => context.ModelSnapshots.Add(snapshot);

    public Task<bool> PackageExistsAsync(ProjectId projectId, Guid packageId, CancellationToken cancellationToken) =>
        context.ModelSnapshots.AnyAsync(s => s.ProjectId == projectId && s.PackageId == packageId, cancellationToken);

    public Task<ModelSnapshot?> GetAsync(ModelSnapshotId id, CancellationToken cancellationToken) =>
        context.ModelSnapshots.AsNoTracking().AsSplitQuery().Include(s => s.Elements).SingleOrDefaultAsync(s => s.Id == id, cancellationToken);
}

internal sealed class ModelReferenceRepository(CorefinityDbContext context) : IModelReferenceRepository
{
    public void Add(ModelReference reference) => context.ModelReferences.Add(reference);

    public Task<ModelReference?> FindAsync(ModelReferenceId id, CancellationToken cancellationToken) =>
        context.ModelReferences.SingleOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ModelReference>> ListLinkedAsync(RevitModelId modelId, CancellationToken cancellationToken)
    {
        // Include links added in this unit of work, so two links in one request cannot collide.
        var stored = await context.ModelReferences.Where(r => r.RevitModelId == modelId && r.Status != ModelReferenceStatus.Unlinked).ToListAsync(cancellationToken).ConfigureAwait(false);
        var added = context.ChangeTracker.Entries<ModelReference>()
            .Where(e => e.State == EntityState.Added && e.Entity.RevitModelId == modelId && e.Entity.IsLinked)
            .Select(e => e.Entity);
        return [.. stored.Union(added)];
    }

    public async Task<IReadOnlyList<ModelReference>> ListByProjectAsync(ProjectId projectId, CancellationToken cancellationToken) =>
        await context.ModelReferences.AsNoTracking().Where(r => r.ProjectId == projectId).ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class ReviewMarkRepository(CorefinityDbContext context) : IReviewMarkRepository
{
    public void Add(ReviewMark mark) => context.ReviewMarks.Add(mark);

    public void Remove(ReviewMark mark) => context.ReviewMarks.Remove(mark);

    public Task<ReviewMark?> FindAsync(ProjectId projectId, string normalizedTag, AttributeKey attributeKey, CancellationToken cancellationToken) =>
        context.ReviewMarks.SingleOrDefaultAsync(m => m.ProjectId == projectId && m.NormalizedTag == normalizedTag && m.AttributeKey == attributeKey, cancellationToken);

    public async Task<IReadOnlyList<ReviewMark>> ListByProjectAsync(ProjectId projectId, CancellationToken cancellationToken) =>
        await context.ReviewMarks.AsNoTracking().Where(m => m.ProjectId == projectId).ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class ParameterMappingRepository(CorefinityDbContext context) : IParameterMappingRepository
{
    public void Add(ParameterMapping mapping) => context.ParameterMappings.Add(mapping);

    public void Remove(ParameterMapping mapping) => context.ParameterMappings.Remove(mapping);

    public Task<ParameterMapping?> FindAsync(ParameterMappingId id, CancellationToken cancellationToken) =>
        context.ParameterMappings.SingleOrDefaultAsync(m => m.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ParameterMapping>> ListByProjectAsync(ProjectId projectId, CancellationToken cancellationToken) =>
        await context.ParameterMappings.AsNoTracking().Where(m => m.ProjectId == projectId).ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class ModelOperationRepository(CorefinityDbContext context) : IModelOperationRepository
{
    public void AddRange(IEnumerable<ModelOperation> operations) => context.ModelOperations.AddRange(operations);

    public Task<ModelOperation?> FindAsync(ModelOperationId id, CancellationToken cancellationToken) =>
        context.ModelOperations.SingleOrDefaultAsync(o => o.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ModelOperation>> ListByStatusAsync(ProjectId projectId, OperationStatus status, CancellationToken cancellationToken) =>
        await context.ModelOperations.Where(o => o.ProjectId == projectId && o.Status == status).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ModelOperation>> ListByPackageAsync(ProjectId projectId, Guid packageId, CancellationToken cancellationToken) =>
        await context.ModelOperations.Where(o => o.ProjectId == projectId && o.PackageId == packageId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ModelOperation>> ListByProjectAsync(ProjectId projectId, CancellationToken cancellationToken) =>
        await context.ModelOperations.AsNoTracking().Where(o => o.ProjectId == projectId).ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class ExecutionRecordRepository(CorefinityDbContext context) : IExecutionRecordRepository
{
    public void Add(ExecutionRecord record) => context.ExecutionRecords.Add(record);

    public Task<bool> ResultExistsAsync(ProjectId projectId, Guid resultPackageId, CancellationToken cancellationToken) =>
        context.ExecutionRecords.AnyAsync(e => e.ProjectId == projectId && e.ResultPackageId == resultPackageId, cancellationToken);

    public async Task<IReadOnlyList<ExecutionRecord>> ListByProjectAsync(ProjectId projectId, CancellationToken cancellationToken) =>
        await context.ExecutionRecords.AsNoTracking().Where(e => e.ProjectId == projectId).ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class BuildRuleRepository(CorefinityDbContext context) : IBuildRuleRepository
{
    public void Add(BuildRule rule) => context.BuildRules.Add(rule);

    public void Remove(BuildRule rule) => context.BuildRules.Remove(rule);

    public Task<BuildRule?> FindAsync(BuildRuleId id, CancellationToken cancellationToken) =>
        context.BuildRules.SingleOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<BuildRule>> ListByProjectAsync(ProjectId projectId, CancellationToken cancellationToken) =>
        await context.BuildRules.Where(r => r.ProjectId == projectId).ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class BuildPlanRepository(CorefinityDbContext context) : IBuildPlanRepository
{
    public void Add(BuildPlan plan) => context.BuildPlans.Add(plan);

    public Task<BuildPlan?> FindAsync(BuildPlanId id, CancellationToken cancellationToken) =>
        context.BuildPlans.SingleOrDefaultAsync(p => p.Id == id, cancellationToken);

    public Task<BuildPlan?> FindByPackageAsync(ProjectId projectId, Guid packageId, CancellationToken cancellationToken) =>
        context.BuildPlans.SingleOrDefaultAsync(p => p.ProjectId == projectId && p.PackageId == packageId, cancellationToken);

    public async Task<IReadOnlyList<BuildPlan>> ListByProjectAsync(ProjectId projectId, CancellationToken cancellationToken) =>
        await context.BuildPlans.AsNoTracking().Where(p => p.ProjectId == projectId).ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class DesignBasisRepository(CorefinityDbContext context) : IDesignBasisRepository
{
    public void Add(DesignBasis basis) => context.DesignBases.Add(basis);

    public Task<DesignBasis?> FindByProjectAsync(ProjectId projectId, CancellationToken cancellationToken) =>
        context.DesignBases.SingleOrDefaultAsync(b => b.ProjectId == projectId, cancellationToken);
}

internal sealed class ModelCatalogRepository(CorefinityDbContext context) : IModelCatalogRepository
{
    public void Add(ModelCatalogRecord record) => context.ModelCatalogs.Add(record);

    public Task<bool> PackageExistsAsync(ProjectId projectId, Guid packageId, CancellationToken cancellationToken) =>
        context.ModelCatalogs.AnyAsync(c => c.ProjectId == projectId && c.PackageId == packageId, cancellationToken);

    public async Task<ModelCatalogRecord?> LatestAsync(RevitModelId modelId, CancellationToken cancellationToken)
    {
        // SQLite cannot order by DateTimeOffset; the newest is found in memory among this model's few catalogs.
        var all = await context.ModelCatalogs.AsNoTracking().Where(c => c.RevitModelId == modelId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return all.MaxBy(c => c.CapturedAtUtc);
    }
}

