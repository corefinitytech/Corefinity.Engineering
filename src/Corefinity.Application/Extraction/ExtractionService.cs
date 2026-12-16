using Corefinity.Application.Common.Abstractions;
using Corefinity.Application.Common.Errors;
using Corefinity.Contracts.Extraction;
using Corefinity.Domain.Audit;
using Corefinity.Domain.Common;
using Corefinity.Domain.Documents;
using Corefinity.Domain.Sources;

using Microsoft.Extensions.Logging;

namespace Corefinity.Application.Extraction;

/// <summary>Runs the format adapter for a revision and stores what it read as source references.</summary>
public interface IExtractionService
{
    Task<ExtractionOutcome> ExtractAsync(DocumentRevisionId revisionId, CancellationToken cancellationToken);

    Task<(IReadOnlyList<SourceReferenceView> Items, int Total)> ListSourceReferencesAsync(
        DocumentRevisionId revisionId, int skip, int take, CancellationToken cancellationToken);
}

internal sealed partial class ExtractionService(
    IDocumentRepository documents,
    IProjectRepository projects,
    ISourceReferenceRepository sourceReferences,
    IDocumentFileStore fileStore,
    IEnumerable<IDocumentExtractor> extractors,
    IAuditLog auditLog,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock,
    ILogger<ExtractionService> logger) : IExtractionService
{
    public async Task<ExtractionOutcome> ExtractAsync(DocumentRevisionId revisionId, CancellationToken cancellationToken)
    {
        var document = await documents.FindByRevisionAsync(revisionId, cancellationToken).ConfigureAwait(false)
            ?? throw NotFoundException.For("Document revision", revisionId);
        var project = await projects.FindAsync(document.ProjectId, cancellationToken).ConfigureAwait(false)
            ?? throw NotFoundException.For("Project", document.ProjectId);
        project.EnsureActive();
        var revision = document.GetRevision(revisionId);
        if (revision.ProcessingStatus == RevisionProcessingStatus.Extracted)
        {
            throw new DomainException($"Revision {revision.Number} of '{document.Title}' has already been extracted.");
        }

        var extension = Path.GetExtension(revision.OriginalFileName).ToLowerInvariant();
        var extractor = extractors.FirstOrDefault(e => string.Equals(e.FileExtension, extension, StringComparison.Ordinal));
        if (extractor is null)
        {
            // Being able to store a file is not the same as understanding it (§3).
            var reason = $"No extraction adapter for '{extension}' files in this version. The file is stored but not interpreted.";
            return await CompleteAsync(document, revision, RevisionProcessingStatus.NotSupported, null, reason, cancellationToken).ConfigureAwait(false);
        }

        ExtractedContent content;
        try
        {
            await using var stream = fileStore.OpenRead(revision.StorageReference);
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
            buffer.Position = 0;

            // Adapters are synchronous and CPU-bound; keep them off the UI thread.
            content = await Task.Run(() => extractor.Extract(buffer, cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        catch (DocumentExtractionException ex)
        {
            return await CompleteAsync(document, revision, RevisionProcessingStatus.Failed, null, ex.Message, cancellationToken).ConfigureAwait(false);
        }

        sourceReferences.AddRange(ToSourceReferences(document.ProjectId, revision.Id, content));
        return await CompleteAsync(document, revision, RevisionProcessingStatus.Extracted, content, null, cancellationToken).ConfigureAwait(false);
    }

    public async Task<(IReadOnlyList<SourceReferenceView> Items, int Total)> ListSourceReferencesAsync(
        DocumentRevisionId revisionId, int skip, int take, CancellationToken cancellationToken)
    {
        var items = await sourceReferences.ListByRevisionAsync(revisionId, skip, take, cancellationToken).ConfigureAwait(false);
        var total = await sourceReferences.CountByRevisionAsync(revisionId, cancellationToken).ConfigureAwait(false);
        return ([.. items.Select(SourceReferenceView.From)], total);
    }

    /// <summary>One source reference per non-empty cell and per non-empty paragraph.</summary>
    internal static IEnumerable<SourceReference> ToSourceReferences(ProjectId projectId, DocumentRevisionId revisionId, ExtractedContent content)
    {
        foreach (var table in content.Tables)
        {
            foreach (var row in table.Rows)
            {
                foreach (var cell in row.Cells)
                {
                    var header = row.RowNumber == table.HeaderRowNumber ? null : table.HeaderFor(cell.ColumnNumber);
                    yield return table.Kind == ExtractedTableKind.Spreadsheet
                        ? SpreadsheetCellReference.Create(projectId, revisionId, table.SheetName, row.RowNumber, cell.ColumnNumber, Truncate(header, SpreadsheetCellReference.ColumnHeaderMaxLength), cell.Text)
                        : DocumentTableCellReference.Create(projectId, revisionId, table.TableNumber, row.RowNumber, cell.ColumnNumber, Truncate(header, DocumentTableCellReference.ColumnHeaderMaxLength), table.HeadingPath, cell.Text);
                }
            }
        }

        foreach (var paragraph in content.Paragraphs)
        {
            yield return DocumentParagraphReference.Create(projectId, revisionId, paragraph.ParagraphNumber, paragraph.HeadingPath, paragraph.IsHeading, paragraph.Text);
        }
    }

    private static string? Truncate(string? text, int max) => text is null || text.Length <= max ? text : text[..max];

    private async Task<ExtractionOutcome> CompleteAsync(
        Document document, DocumentRevision revision, RevisionProcessingStatus status, ExtractedContent? content, string? failure, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var warnings = content?.Warnings ?? [];
        string summary;
        switch (status)
        {
            case RevisionProcessingStatus.Extracted:
                summary = $"{content!.Tables.Count} table(s), {content.CellCount} cell(s), {content.Paragraphs.Count} paragraph(s).";
                if (warnings.Count > 0)
                {
                    summary += " Warnings: " + string.Join(" ", warnings);
                }

                revision.MarkExtracted(Truncate(summary, DocumentRevision.ProcessingMessageMaxLength), now);
                break;
            case RevisionProcessingStatus.Failed:
                summary = failure!;
                revision.MarkFailed(Truncate(summary, DocumentRevision.ProcessingMessageMaxLength)!, now);
                break;
            default:
                summary = failure!;
                revision.MarkNotSupported(Truncate(summary, DocumentRevision.ProcessingMessageMaxLength)!, now);
                break;
        }

        auditLog.Record(AuditEvent.Record(document.ProjectId, now, currentUser.Name, "document.extraction-" + status.ToString().ToLowerInvariant(),
            "document-revision", revision.Id.Value, Truncate($"Extraction of '{document.Title}' revision {revision.Number}: {status}. {summary}", AuditEvent.SummaryMaxLength)!));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        LogExtraction(logger, document.Title, revision.Number, status);
        return new ExtractionOutcome(revision.Id, status, content?.Tables.Count ?? 0, content?.CellCount ?? 0, content?.Paragraphs.Count ?? 0, warnings, failure);
    }

    [LoggerMessage(EventId = 1200, Level = LogLevel.Information, Message = "Extraction of '{Title}' revision {Number}: {Status}")]
    private static partial void LogExtraction(ILogger logger, string title, int number, RevisionProcessingStatus status);
}
