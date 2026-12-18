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

namespace Corefinity.Application.Common.Abstractions;

// Repositories expose aggregates to use cases. They do not save; IUnitOfWork does.

public interface IProjectRepository
{
    Task<Project?> FindAsync(ProjectId id, CancellationToken cancellationToken);

    Task<bool> CodeExistsAsync(ProjectCode code, CancellationToken cancellationToken);

    Task<IReadOnlyList<Project>> ListAsync(CancellationToken cancellationToken);

    void Add(Project project);
}

public interface IDocumentRepository
{
    /// <summary>Loads the document with all revisions.</summary>
    Task<Document?> FindAsync(DocumentId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Document>> ListByProjectAsync(ProjectId projectId, CancellationToken cancellationToken);

    /// <summary>Finds the document that owns a revision.</summary>
    Task<Document?> FindByRevisionAsync(DocumentRevisionId revisionId, CancellationToken cancellationToken);

    void Add(Document document);
}

public interface IAuditLog
{
    void Record(AuditEvent auditEvent);

    Task<IReadOnlyList<AuditEvent>> ListAsync(ProjectId projectId, int maxCount, CancellationToken cancellationToken);
}

public interface ISourceReferenceRepository
{
    void AddRange(IEnumerable<SourceReference> references);

    Task<IReadOnlyList<SourceReference>> ListByRevisionAsync(DocumentRevisionId revisionId, int skip, int take, CancellationToken cancellationToken);

    Task<int> CountByRevisionAsync(DocumentRevisionId revisionId, CancellationToken cancellationToken);

    Task<IReadOnlyList<SourceReference>> GetManyAsync(IReadOnlyCollection<SourceReferenceId> ids, CancellationToken cancellationToken);

    /// <summary>The references of a revision with the given location keys; unknown keys are simply absent.</summary>
    Task<IReadOnlyList<SourceReference>> FindByLocationKeysAsync(DocumentRevisionId revisionId, IReadOnlyCollection<string> locationKeys, CancellationToken cancellationToken);
}

public interface IContractImportRepository
{
    void Add(ContractImport contractImport);

    Task<ContractImport?> FindAcceptedAsync(ProjectId projectId, Guid packageId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ContractImport>> ListByProjectAsync(ProjectId projectId, CancellationToken cancellationToken);
}

public interface IObservationRepository
{
    void AddRange(IEnumerable<Observation> observations);

    Task<IReadOnlyList<Observation>> GetManyAsync(IReadOnlyCollection<ObservationId> ids, CancellationToken cancellationToken);
}

public interface IInterpretationRepository
{
    void AddRange(IEnumerable<Interpretation> interpretations);

    /// <summary>Tracked, for review.</summary>
    Task<Interpretation?> FindAsync(InterpretationId id, CancellationToken cancellationToken);

    /// <summary>Tracked, for review: every interpretation of one attribute of one tagged item.</summary>
    Task<IReadOnlyList<Interpretation>> ListForAttributeAsync(ProjectId projectId, string normalizedTag, AttributeKey attributeKey, CancellationToken cancellationToken);

    Task<IReadOnlyList<Interpretation>> ListByProjectAsync(ProjectId projectId, CancellationToken cancellationToken);
}

public interface IConflictRepository
{
    void AddRange(IEnumerable<Conflict> conflicts);

    /// <summary>Tracked.</summary>
    Task<Conflict?> FindAsync(ConflictId id, CancellationToken cancellationToken);

    /// <summary>Tracked: the open conflicts of a project.</summary>
    Task<IReadOnlyList<Conflict>> ListOpenAsync(ProjectId projectId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Conflict>> ListByProjectAsync(ProjectId projectId, CancellationToken cancellationToken);
}

public interface IEngineeringEntityRepository
{
    void Add(EngineeringEntity entity);

    /// <summary>Tracked.</summary>
    Task<EngineeringEntity?> FindByTagAsync(ProjectId projectId, string normalizedTag, CancellationToken cancellationToken);

    Task<IReadOnlyList<EngineeringEntity>> ListByProjectAsync(ProjectId projectId, CancellationToken cancellationToken);
}

public interface IRevitModelRepository
{
    void Add(RevitModel model);

    void Remove(RevitModel model);

    /// <summary>Tracked.</summary>
    Task<RevitModel?> FindAsync(RevitModelId id, CancellationToken cancellationToken);

    /// <summary>Tracked.</summary>
    Task<RevitModel?> FindByCreationGuidAsync(ProjectId projectId, Guid documentCreationGuid, CancellationToken cancellationToken);

    Task<IReadOnlyList<RevitModel>> ListByProjectAsync(ProjectId projectId, CancellationToken cancellationToken);
}

public interface IModelSnapshotRepository
{
    void Add(ModelSnapshot snapshot);

    Task<bool> PackageExistsAsync(ProjectId projectId, Guid packageId, CancellationToken cancellationToken);

    /// <summary>With elements and parameters; not tracked.</summary>
    Task<ModelSnapshot?> GetAsync(ModelSnapshotId id, CancellationToken cancellationToken);
}

public interface IModelReferenceRepository
{
    void Add(ModelReference reference);

    /// <summary>Tracked.</summary>
    Task<ModelReference?> FindAsync(ModelReferenceId id, CancellationToken cancellationToken);

    /// <summary>Tracked: links that are not removed, for one model.</summary>
    Task<IReadOnlyList<ModelReference>> ListLinkedAsync(RevitModelId modelId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ModelReference>> ListByProjectAsync(ProjectId projectId, CancellationToken cancellationToken);
}

public interface IReviewMarkRepository
{
    void Add(ReviewMark mark);

    void Remove(ReviewMark mark);

    /// <summary>Tracked.</summary>
    Task<ReviewMark?> FindAsync(ProjectId projectId, string normalizedTag, AttributeKey attributeKey, CancellationToken cancellationToken);

    Task<IReadOnlyList<ReviewMark>> ListByProjectAsync(ProjectId projectId, CancellationToken cancellationToken);
}

public interface IParameterMappingRepository
{
    void Add(ParameterMapping mapping);

    void Remove(ParameterMapping mapping);

    /// <summary>Tracked.</summary>
    Task<ParameterMapping?> FindAsync(ParameterMappingId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<ParameterMapping>> ListByProjectAsync(ProjectId projectId, CancellationToken cancellationToken);
}

public interface IModelOperationRepository
{
    void AddRange(IEnumerable<ModelOperation> operations);

    /// <summary>Tracked.</summary>
    Task<ModelOperation?> FindAsync(ModelOperationId id, CancellationToken cancellationToken);

    /// <summary>Tracked.</summary>
    Task<IReadOnlyList<ModelOperation>> ListByStatusAsync(ProjectId projectId, OperationStatus status, CancellationToken cancellationToken);

    /// <summary>Tracked.</summary>
    Task<IReadOnlyList<ModelOperation>> ListByPackageAsync(ProjectId projectId, Guid packageId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ModelOperation>> ListByProjectAsync(ProjectId projectId, CancellationToken cancellationToken);
}

public interface IExecutionRecordRepository
{
    void Add(ExecutionRecord record);

    Task<bool> ResultExistsAsync(ProjectId projectId, Guid resultPackageId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ExecutionRecord>> ListByProjectAsync(ProjectId projectId, CancellationToken cancellationToken);
}

public interface IBuildRuleRepository
{
    void Add(BuildRule rule);

    void Remove(BuildRule rule);

    /// <summary>Tracked.</summary>
    Task<BuildRule?> FindAsync(BuildRuleId id, CancellationToken cancellationToken);

    /// <summary>Tracked.</summary>
    Task<IReadOnlyList<BuildRule>> ListByProjectAsync(ProjectId projectId, CancellationToken cancellationToken);
}

public interface IBuildPlanRepository
{
    void Add(BuildPlan plan);

    /// <summary>Tracked, with items.</summary>
    Task<BuildPlan?> FindAsync(BuildPlanId id, CancellationToken cancellationToken);

    /// <summary>Tracked, with items.</summary>
    Task<BuildPlan?> FindByPackageAsync(ProjectId projectId, Guid packageId, CancellationToken cancellationToken);

    /// <summary>Not tracked, without items.</summary>
    Task<IReadOnlyList<BuildPlan>> ListByProjectAsync(ProjectId projectId, CancellationToken cancellationToken);
}

public interface IDesignBasisRepository
{
    void Add(DesignBasis basis);

    /// <summary>Tracked.</summary>
    Task<DesignBasis?> FindByProjectAsync(ProjectId projectId, CancellationToken cancellationToken);
}

public interface IModelCatalogRepository
{
    void Add(ModelCatalogRecord record);

    Task<bool> PackageExistsAsync(ProjectId projectId, Guid packageId, CancellationToken cancellationToken);

    /// <summary>The most recently captured catalog of a model; not tracked.</summary>
    Task<ModelCatalogRecord?> LatestAsync(RevitModelId modelId, CancellationToken cancellationToken);
}

