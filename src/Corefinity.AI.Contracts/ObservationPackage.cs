using Corefinity.Contracts.Common;

namespace Corefinity.AI.Contracts;

/// <summary>
/// <c>corefinity.observation-package</c> 1.0: values read from extracted documents, each citing its exact
/// source locations. See <c>schemas/observations/observation-package.1.0.schema.json</c> and docs/JSON_CONTRACTS.md.
/// </summary>
public sealed record ObservationPackage(
    ContractHeader Header,
    PackageProducer Producer,
    IReadOnlyList<PackageDocument> Documents,
    IReadOnlyList<PackageObservation> Observations,
    Guid? RequestId = null);

public enum PackageProducerKind
{
    Ai,
    Rule,
    Manual,
}

public sealed record PackageProducer(PackageProducerKind Kind, string Name, string? Version = null);

/// <summary>A document revision cited by the package, identified by the SHA-256 of its exact bytes.</summary>
public sealed record PackageDocument(string Alias, string ContentSha256);

public sealed record PackageObservation(
    string EntityTag,
    string AttributeKey,
    ObservedValue Value,
    IReadOnlyList<SourceCitation> Sources,
    string? EntityCategory = null,
    string? EntityType = null,
    decimal? Confidence = null,
    string? Note = null);

public enum ObservedValueKind
{
    Text,
    Number,
    Boolean,
}

/// <summary>A typed value. Exactly the member matching <see cref="Kind"/> is set; numbers may carry a unit.</summary>
public sealed record ObservedValue(
    ObservedValueKind Kind,
    string? Text = null,
    decimal? Number = null,
    string? Unit = null,
    bool? Boolean = null);

/// <summary>A location in a cited document: <see cref="Document"/> is a document alias, <see cref="Location"/> a location key.</summary>
public sealed record SourceCitation(string Document, string Location);
