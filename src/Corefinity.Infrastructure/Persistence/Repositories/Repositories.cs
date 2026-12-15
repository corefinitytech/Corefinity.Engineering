using Corefinity.Application.Common.Abstractions;
using Corefinity.Domain.Audit;
using Corefinity.Domain.Common;
using Corefinity.Domain.Documents;
using Corefinity.Domain.Projects;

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
