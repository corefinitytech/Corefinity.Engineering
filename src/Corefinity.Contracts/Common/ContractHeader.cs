namespace Corefinity.Contracts.Common;

/// <summary>
/// Identification and versioning metadata that every Corefinity contract package carries
/// (master specification §9, "Required contract characteristics").
/// </summary>
/// <remarks>
/// The header is deliberately small. Payload, source references and processing status are defined
/// per contract family, once the first workflow is understood (Milestone 4), rather than in a generic
/// "data" field here.
/// </remarks>
/// <param name="ContractType">Stable, dot-separated identifier of the contract family, for example <c>corefinity.operation-proposal</c>.</param>
/// <param name="SchemaVersion">Schema version of this package.</param>
/// <param name="PackageId">Unique identifier of this package instance.</param>
/// <param name="ProjectId">Identifier of the Corefinity project the package belongs to.</param>
/// <param name="CreatedAtUtc">When the package was created. Must carry a zero UTC offset.</param>
public sealed record ContractHeader(
    string ContractType,
    ContractSchemaVersion SchemaVersion,
    Guid PackageId,
    Guid ProjectId,
    DateTimeOffset CreatedAtUtc);
