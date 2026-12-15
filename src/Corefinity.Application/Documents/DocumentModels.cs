using Corefinity.Domain.Common;
using Corefinity.Domain.Documents;

namespace Corefinity.Application.Documents;

public sealed record RevisionSummary(
    DocumentRevisionId Id,
    int Number,
    string? Label,
    string OriginalFileName,
    string ContentHash,
    long SizeBytes,
    DateTimeOffset ImportedAtUtc,
    RevisionProcessingStatus ProcessingStatus,
    string? ProcessingMessage)
{
    public static RevisionSummary From(DocumentRevision revision)
    {
        ArgumentNullException.ThrowIfNull(revision);
        return new(revision.Id, revision.Number, revision.Label, revision.OriginalFileName, revision.ContentHash.Value,
            revision.SizeBytes, revision.ImportedAtUtc, revision.ProcessingStatus, revision.ProcessingMessage);
    }
}

public sealed record DocumentSummary(
    DocumentId Id,
    ProjectId ProjectId,
    string Title,
    DocumentFormat Format,
    DateTimeOffset RegisteredAtUtc,
    IReadOnlyList<RevisionSummary> Revisions)
{
    public RevisionSummary? LatestRevision => Revisions.Count == 0 ? null : Revisions[^1];

    public static DocumentSummary From(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new(document.Id, document.ProjectId, document.Title, document.Format, document.RegisteredAtUtc,
            [.. document.Revisions.OrderBy(r => r.Number).Select(RevisionSummary.From)]);
    }
}

/// <param name="ProjectId">Project to register the document in.</param>
/// <param name="SourcePath">Absolute path of the file to import.</param>
/// <param name="Title">Logical title; defaults to the file name without extension.</param>
/// <param name="RevisionLabel">Optional label from the source, such as "C01".</param>
public sealed record RegisterDocumentRequest(ProjectId ProjectId, string SourcePath, string? Title, string? RevisionLabel);

public sealed record AddRevisionRequest(DocumentId DocumentId, string SourcePath, string? RevisionLabel);
