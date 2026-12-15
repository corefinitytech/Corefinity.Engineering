using Corefinity.Application.Common.Abstractions;
using Corefinity.Application.Common.Errors;
using Corefinity.Domain.Audit;
using Corefinity.Domain.Common;
using Corefinity.Domain.Documents;
using Corefinity.Domain.Projects;

using Microsoft.Extensions.Logging;

namespace Corefinity.Application.Documents;

/// <summary>Registers documents and imports revisions into a project workspace.</summary>
public interface IDocumentService
{
    Task<IReadOnlyList<DocumentSummary>> ListAsync(ProjectId projectId, CancellationToken cancellationToken);

    Task<DocumentSummary> RegisterAsync(RegisterDocumentRequest request, CancellationToken cancellationToken);

    Task<DocumentSummary> AddRevisionAsync(AddRevisionRequest request, CancellationToken cancellationToken);
}

internal sealed partial class DocumentService(
    IProjectRepository projects,
    IDocumentRepository documents,
    IDocumentFileStore fileStore,
    IAuditLog auditLog,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock,
    ILogger<DocumentService> logger) : IDocumentService
{
    public async Task<IReadOnlyList<DocumentSummary>> ListAsync(ProjectId projectId, CancellationToken cancellationToken)
    {
        var list = await documents.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        return [.. list.OrderBy(d => d.Title, StringComparer.CurrentCultureIgnoreCase).Select(DocumentSummary.From)];
    }

    public async Task<DocumentSummary> RegisterAsync(RegisterDocumentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var project = await RequireActiveProjectAsync(request.ProjectId, cancellationToken).ConfigureAwait(false);
        var file = await InspectAsync(request.SourcePath, cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();

        var title = string.IsNullOrWhiteSpace(request.Title) ? Path.GetFileNameWithoutExtension(file.FileName) : request.Title;
        var document = Document.Register(project.Id, title, DocumentFormats.FromFileName(file.FileName), now);
        var revision = await ImportAsync(project, document, file, request.SourcePath, request.RevisionLabel, now, cancellationToken).ConfigureAwait(false);

        documents.Add(document);
        auditLog.Record(AuditEvent.Record(project.Id, now, currentUser.Name, "document.registered", "document", document.Id.Value,
            $"Registered document '{document.Title}' ({document.Format}) with revision 1 from '{revision.OriginalFileName}', SHA-256 {revision.ContentHash}."));

        await CommitOrDiscardAsync(revision.StorageReference, cancellationToken).ConfigureAwait(false);
        LogRevisionImported(logger, document.Title, revision.Number, revision.ContentHash.Value);
        return DocumentSummary.From(document);
    }

    public async Task<DocumentSummary> AddRevisionAsync(AddRevisionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var document = await documents.FindAsync(request.DocumentId, cancellationToken).ConfigureAwait(false)
            ?? throw NotFoundException.For("Document", request.DocumentId);
        var project = await RequireActiveProjectAsync(document.ProjectId, cancellationToken).ConfigureAwait(false);
        var file = await InspectAsync(request.SourcePath, cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();

        var revision = await ImportAsync(project, document, file, request.SourcePath, request.RevisionLabel, now, cancellationToken).ConfigureAwait(false);
        auditLog.Record(AuditEvent.Record(project.Id, now, currentUser.Name, "document.revision-imported", "document-revision", revision.Id.Value,
            $"Imported revision {revision.Number} of '{document.Title}' from '{revision.OriginalFileName}', SHA-256 {revision.ContentHash}."));

        await CommitOrDiscardAsync(revision.StorageReference, cancellationToken).ConfigureAwait(false);
        LogRevisionImported(logger, document.Title, revision.Number, revision.ContentHash.Value);
        return DocumentSummary.From(document);
    }

    private async Task<Project> RequireActiveProjectAsync(ProjectId projectId, CancellationToken cancellationToken)
    {
        var project = await projects.FindAsync(projectId, cancellationToken).ConfigureAwait(false)
            ?? throw NotFoundException.For("Project", projectId);
        project.EnsureActive();
        return project;
    }

    private async Task<InspectedFile> InspectAsync(string sourcePath, CancellationToken cancellationToken)
    {
        var file = await fileStore.InspectAsync(sourcePath, cancellationToken).ConfigureAwait(false);
        var problem = DocumentFormats.CheckSignature(DocumentFormats.FromFileName(file.FileName), file.Header.Span);
        return problem is null ? file : throw new InputFileException($"'{file.FileName}' was rejected: {problem}");
    }

    private async Task<DocumentRevision> ImportAsync(
        Project project, Document document, InspectedFile file, string sourcePath, string? label, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var nextNumber = (document.LatestRevision?.Number ?? 0) + 1;
        var storageReference = fileStore.CreateStorageReference(project.Id, document.Id, nextNumber, file.FileName);

        // The domain validates first (duplicate content, format, ordering); the file is copied only if it accepts.
        var revision = document.AddRevision(file.FileName, DocumentFormats.FromFileName(file.FileName), file.ContentHash, file.SizeBytes, storageReference, label, now);
        await fileStore.StoreAsync(sourcePath, storageReference, file.ContentHash, cancellationToken).ConfigureAwait(false);
        return revision;
    }

    private async Task CommitOrDiscardAsync(string storageReference, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // The database is the record of truth: a stored file without a record must not remain.
            fileStore.DeleteUncommitted(storageReference);
            throw;
        }
    }

    [LoggerMessage(EventId = 1100, Level = LogLevel.Information, Message = "Imported revision {Number} of '{Title}' (SHA-256 {Hash})")]
    private static partial void LogRevisionImported(ILogger logger, string title, int number, string hash);
}
