using Corefinity.Domain.Common;

namespace Corefinity.Domain.Documents;

/// <summary>
/// A logical project source (for example "Equipment schedule") whose imported versions are kept as
/// <see cref="DocumentRevision"/>s. Revisions are only ever added, never replaced or removed.
/// </summary>
public sealed class Document : Entity<DocumentId>
{
    public const int TitleMaxLength = 200;

    private readonly List<DocumentRevision> _revisions = [];

    private Document(DocumentId id, ProjectId projectId, string title, DocumentFormat format, DateTimeOffset registeredAtUtc)
        : base(id)
    {
        ProjectId = projectId;
        Title = title;
        Format = format;
        RegisteredAtUtc = registeredAtUtc;
    }

    public ProjectId ProjectId { get; private set; }

    public string Title { get; private set; }

    public DocumentFormat Format { get; private set; }

    public DateTimeOffset RegisteredAtUtc { get; private set; }

    public IReadOnlyList<DocumentRevision> Revisions => _revisions;

    public DocumentRevision? LatestRevision => _revisions.Count == 0 ? null : _revisions.MaxBy(r => r.Number);

    public static Document Register(ProjectId projectId, string title, DocumentFormat format, DateTimeOffset nowUtc) =>
        new(
            DocumentId.New(),
            projectId,
            Guard.RequiredText(title, "Document title", TitleMaxLength),
            Guard.Defined(format, "Document format"),
            Guard.Utc(nowUtc, "Registration time"));

    public void Rename(string title) => Title = Guard.RequiredText(title, "Document title", TitleMaxLength);

    /// <summary>
    /// Adds the next revision. Rejects content identical to an existing revision, so re-importing the same
    /// file is reported instead of silently creating a duplicate.
    /// </summary>
    public DocumentRevision AddRevision(
        string originalFileName,
        DocumentFormat fileFormat,
        ContentHash contentHash,
        long sizeBytes,
        string storageReference,
        string? label,
        DateTimeOffset importedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(contentHash);

        if (fileFormat != Format)
        {
            throw new DomainException($"Document '{Title}' is {Format}; a {fileFormat} file cannot be added as a revision.");
        }

        var duplicate = _revisions.FirstOrDefault(r => r.ContentHash == contentHash);
        if (duplicate is not null)
        {
            throw new DomainException($"This file is identical to revision {duplicate.Number} of '{Title}'.");
        }

        var latest = LatestRevision;
        if (latest is not null && importedAtUtc < latest.ImportedAtUtc)
        {
            throw new DomainException("A revision cannot be imported earlier than the previous revision.");
        }

        var revision = DocumentRevision.Create(
            Id,
            (latest?.Number ?? 0) + 1,
            label,
            originalFileName,
            contentHash,
            sizeBytes,
            storageReference,
            importedAtUtc);
        _revisions.Add(revision);
        return revision;
    }

    public DocumentRevision GetRevision(DocumentRevisionId revisionId) =>
        _revisions.FirstOrDefault(r => r.Id == revisionId)
        ?? throw new DomainException($"Revision {revisionId} does not belong to document '{Title}'.");
}
