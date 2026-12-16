using Corefinity.Contracts.Common;
using Corefinity.Domain.Common;
using Corefinity.Domain.Observations;

namespace Corefinity.Application.EngineeringData;

/// <summary>An exported extraction request, ready to be saved where the user chooses.</summary>
public sealed record ExtractionRequestExport(Guid RequestId, string SuggestedFileName, string Json, int DocumentCount, int SourceCount);

/// <summary>The result of importing an observation package: accepted with counts, or rejected with reasons.</summary>
public sealed record ObservationImportOutcome(
    ContractImportId ImportId,
    ContractImportStatus Status,
    int ObservationCount,
    int InterpretationCount,
    IReadOnlyList<ContractValidationError> Errors,
    int NewConflictCount);

public sealed record ContractImportView(
    ContractImportId Id,
    string FileName,
    string ContractType,
    string? SchemaVersion,
    Guid? PackageId,
    ContractImportStatus Status,
    string? Producer,
    int ItemCount,
    DateTimeOffset ImportedAtUtc,
    string ImportedBy,
    string Message)
{
    public static ContractImportView From(ContractImport i)
    {
        ArgumentNullException.ThrowIfNull(i);
        return new(i.Id, i.FileName, i.ContractType, i.SchemaVersion, i.PackageId, i.Status,
            i.ProducerKind is null ? null : $"{i.ProducerName} ({i.ProducerKind.ToString()!.ToLowerInvariant()})",
            i.ItemCount, i.ImportedAtUtc, i.ImportedBy, i.Message);
    }
}

/// <summary>Where a value was read: document, revision, location and the exact text found there.</summary>
public sealed record SourceView(SourceReferenceId Id, string Document, int RevisionNumber, string Location, string Text)
{
    public override string ToString() => $"{Document} r{RevisionNumber}, {Location}: \"{Text}\"";
}

/// <summary>An interpretation with everything a reviewer needs: value, status, producer and sources.</summary>
public sealed record InterpretationView(
    InterpretationId Id,
    string EntityTag,
    string NormalizedTag,
    string AttributeKey,
    string Value,
    InterpretationStatus Status,
    string Producer,
    DateTimeOffset CreatedAtUtc,
    string? ReviewedBy,
    DateTimeOffset? ReviewedAtUtc,
    string? ReviewComment,
    decimal? Confidence,
    IReadOnlyList<SourceView> Sources,
    ConflictId? OpenConflictId)
{
    public bool InOpenConflict => OpenConflictId is not null;

    public string SourcesText => string.Join(Environment.NewLine, Sources);
}

public static class ObservationPackageLimits
{
    /// <summary>Largest observation package file accepted.</summary>
    public const int MaxPackageBytes = 20 * 1024 * 1024;
}
