using Corefinity.Domain.Common;

namespace Corefinity.Domain.Documents;

/// <summary>
/// One imported version of a <see cref="Document"/>. Content facts (file name, hash, size, storage location,
/// numbering) are fixed at creation and never change; only the processing outcome is recorded later.
/// </summary>
public sealed class DocumentRevision : Entity<DocumentRevisionId>
{
    public const int FileNameMaxLength = 260;
    public const int LabelMaxLength = 32;
    public const int StorageReferenceMaxLength = 400;
    public const int ProcessingMessageMaxLength = 2000;

    private DocumentRevision(
        DocumentRevisionId id,
        DocumentId documentId,
        int number,
        string? label,
        string originalFileName,
        ContentHash contentHash,
        long sizeBytes,
        string storageReference,
        DateTimeOffset importedAtUtc)
        : base(id)
    {
        DocumentId = documentId;
        Number = number;
        Label = label;
        OriginalFileName = originalFileName;
        ContentHash = contentHash;
        SizeBytes = sizeBytes;
        StorageReference = storageReference;
        ImportedAtUtc = importedAtUtc;
        ProcessingStatus = RevisionProcessingStatus.Pending;
    }

    public DocumentId DocumentId { get; private set; }

    /// <summary>Sequential number within the document, starting at 1. Assigned by Corefinity.</summary>
    public int Number { get; private set; }

    /// <summary>Optional revision label from the source (for example <c>C02</c>). Free text, not used for ordering.</summary>
    public string? Label { get; private set; }

    public string OriginalFileName { get; private set; }

    public ContentHash ContentHash { get; private set; }

    public long SizeBytes { get; private set; }

    /// <summary>Location of the stored copy, relative to the project workspace. Never an absolute path.</summary>
    public string StorageReference { get; private set; }

    public DateTimeOffset ImportedAtUtc { get; private set; }

    public RevisionProcessingStatus ProcessingStatus { get; private set; }

    public string? ProcessingMessage { get; private set; }

    public DateTimeOffset? ProcessedAtUtc { get; private set; }

    internal static DocumentRevision Create(
        DocumentId documentId,
        int number,
        string? label,
        string originalFileName,
        ContentHash contentHash,
        long sizeBytes,
        string storageReference,
        DateTimeOffset importedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(contentHash);
        if (sizeBytes < 0)
        {
            throw new DomainException("File size must not be negative.");
        }

        var fileName = Guard.RequiredText(originalFileName, "File name", FileNameMaxLength);
        if (fileName.IndexOfAny(['/', '\\']) >= 0)
        {
            throw new DomainException("File name must not contain a directory path.");
        }

        var storage = Guard.RequiredText(storageReference, "Storage reference", StorageReferenceMaxLength);
        if (Path.IsPathRooted(storage) || storage.Split('/', '\\').Contains(".."))
        {
            throw new DomainException("Storage reference must be a relative path inside the project workspace.");
        }

        return new DocumentRevision(
            DocumentRevisionId.New(),
            documentId,
            Guard.Positive(number, "Revision number"),
            Guard.OptionalText(label, "Revision label", LabelMaxLength),
            fileName,
            contentHash,
            sizeBytes,
            storage,
            Guard.Utc(importedAtUtc, "Import time"));
    }

    public void MarkExtracted(string? summary, DateTimeOffset nowUtc)
    {
        EnsureCanRecordOutcome();
        Complete(RevisionProcessingStatus.Extracted, summary, nowUtc);
    }

    public void MarkFailed(string reason, DateTimeOffset nowUtc)
    {
        EnsureCanRecordOutcome();
        Complete(RevisionProcessingStatus.Failed, Guard.RequiredText(reason, "Failure reason", ProcessingMessageMaxLength), nowUtc);
    }

    public void MarkNotSupported(string reason, DateTimeOffset nowUtc)
    {
        EnsureCanRecordOutcome();
        Complete(RevisionProcessingStatus.NotSupported, Guard.RequiredText(reason, "Reason", ProcessingMessageMaxLength), nowUtc);
    }

    private void EnsureCanRecordOutcome()
    {
        // Extraction results are tied to the revision. Extracting twice would duplicate source references,
        // so a successful extraction is final. Failed and unsupported revisions may be retried.
        if (ProcessingStatus == RevisionProcessingStatus.Extracted)
        {
            throw new DomainException($"Revision {Number} has already been extracted.");
        }
    }

    private void Complete(RevisionProcessingStatus status, string? message, DateTimeOffset nowUtc)
    {
        var now = Guard.Utc(nowUtc, "Processing time");
        if (now < ImportedAtUtc)
        {
            throw new DomainException("Processing time must not be earlier than the import time.");
        }

        ProcessingStatus = status;
        ProcessingMessage = Guard.OptionalText(message, "Processing message", ProcessingMessageMaxLength);
        ProcessedAtUtc = now;
    }
}
