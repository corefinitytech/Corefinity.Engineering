using Corefinity.Application.Common.Abstractions;
using Corefinity.Domain.Audit;
using Corefinity.Domain.Common;
using Corefinity.Domain.Documents;
using Corefinity.Domain.Projects;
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
}
