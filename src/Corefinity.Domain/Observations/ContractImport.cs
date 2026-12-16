using Corefinity.Domain.Common;
using Corefinity.Domain.Documents;

namespace Corefinity.Domain.Observations;

public enum ContractImportStatus
{
    Accepted = 1,
    Rejected = 2,
}

/// <summary>
/// One attempt to import a contract package file. Kept for accepted and rejected packages alike, so every
/// observation can be traced to the exact file it came from, and every refusal stays explainable.
/// </summary>
/// <remarks>Immutable once recorded.</remarks>
public sealed class ContractImport : Entity<ContractImportId>
{
    public const int ContractTypeMaxLength = 100;
    public const int SchemaVersionMaxLength = 16;
    public const int FileNameMaxLength = 255;
    public const int ProducerMaxLength = 200;
    public const int MessageMaxLength = 4000;

    private ContractImport(
        ContractImportId id,
        ProjectId projectId,
        string contractType,
        string? schemaVersion,
        Guid? packageId,
        string fileName,
        ContentHash contentHash,
        DateTimeOffset importedAtUtc,
        string importedBy,
        ContractImportStatus status,
        ProducerKind? producerKind,
        string? producerName,
        int itemCount,
        string message)
        : base(id)
    {
        ProjectId = projectId;
        ContractType = contractType;
        SchemaVersion = schemaVersion;
        PackageId = packageId;
        FileName = fileName;
        ContentHash = contentHash;
        ImportedAtUtc = importedAtUtc;
        ImportedBy = importedBy;
        Status = status;
        ProducerKind = producerKind;
        ProducerName = producerName;
        ItemCount = itemCount;
        Message = message;
    }

    public ProjectId ProjectId { get; private set; }

    public string ContractType { get; private set; }

    /// <summary>As declared by the package; null when the package was unreadable.</summary>
    public string? SchemaVersion { get; private set; }

    /// <summary>The package's own id; null when unreadable. Accepted package ids are unique per project.</summary>
    public Guid? PackageId { get; private set; }

    public string FileName { get; private set; }

    /// <summary>SHA-256 of the exact bytes imported.</summary>
    public ContentHash ContentHash { get; private set; }

    public DateTimeOffset ImportedAtUtc { get; private set; }

    public string ImportedBy { get; private set; }

    public ContractImportStatus Status { get; private set; }

    public ProducerKind? ProducerKind { get; private set; }

    public string? ProducerName { get; private set; }

    /// <summary>Number of items (for example observations) accepted from the package; 0 when rejected.</summary>
    public int ItemCount { get; private set; }

    /// <summary>A summary for accepted packages; the validation errors for rejected ones.</summary>
    public string Message { get; private set; }

    /// <summary>Records an accepted package. The id is allocated by the caller because the observations created from the package reference it.</summary>
    public static ContractImport Accepted(
        ContractImportId id,
        ProjectId projectId,
        string contractType,
        string schemaVersion,
        Guid packageId,
        string fileName,
        ContentHash contentHash,
        DateTimeOffset importedAtUtc,
        string importedBy,
        ProducerKind producerKind,
        string producerName,
        int itemCount,
        string summary) =>
        new(
            id == default ? throw new DomainException("Import id is required.") : id,
            projectId,
            Guard.RequiredText(contractType, "Contract type", ContractTypeMaxLength),
            Guard.RequiredText(schemaVersion, "Schema version", SchemaVersionMaxLength),
            packageId == Guid.Empty ? throw new DomainException("Package id is required.") : packageId,
            Guard.RequiredText(fileName, "File name", FileNameMaxLength),
            contentHash ?? throw new DomainException("Content hash is required."),
            Guard.Utc(importedAtUtc, "Import time"),
            Guard.RequiredText(importedBy, "Imported by", ProducerMaxLength),
            ContractImportStatus.Accepted,
            Guard.Defined(producerKind, "Producer kind"),
            Guard.RequiredText(producerName, "Producer name", ProducerMaxLength),
            Guard.Positive(itemCount, "Accepted item count"),
            Guard.RequiredText(summary, "Summary", MessageMaxLength));

    public static ContractImport Rejected(
        ProjectId projectId,
        string contractType,
        string? schemaVersion,
        Guid? packageId,
        string fileName,
        ContentHash contentHash,
        DateTimeOffset importedAtUtc,
        string importedBy,
        string errors) =>
        new(
            ContractImportId.New(),
            projectId,
            Guard.RequiredText(contractType, "Contract type", ContractTypeMaxLength),
            Guard.OptionalText(schemaVersion, "Schema version", SchemaVersionMaxLength),
            packageId == Guid.Empty ? null : packageId,
            Guard.RequiredText(fileName, "File name", FileNameMaxLength),
            contentHash ?? throw new DomainException("Content hash is required."),
            Guard.Utc(importedAtUtc, "Import time"),
            Guard.RequiredText(importedBy, "Imported by", ProducerMaxLength),
            ContractImportStatus.Rejected,
            null,
            null,
            0,
            Guard.RequiredText(errors, "Rejection reasons", MessageMaxLength));
}
