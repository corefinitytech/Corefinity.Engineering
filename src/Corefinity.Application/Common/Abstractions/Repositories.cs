using Corefinity.Domain.Audit;
using Corefinity.Domain.Common;
using Corefinity.Domain.Documents;
using Corefinity.Domain.Projects;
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
}
