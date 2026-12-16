using System.Text.Json;

using Corefinity.Contracts.Common;

namespace Corefinity.AI.Contracts;

/// <summary>
/// <c>corefinity.extraction-request</c> 1.0: extracted document content and instructions, exported for an AI model
/// or a person to answer with an <see cref="ObservationPackage"/>. Written by the application, never read back as input.
/// </summary>
public sealed record ExtractionRequest(
    ContractHeader Header,
    string Instructions,
    ExpectedResponse Response,
    IReadOnlyList<RequestDocument> Documents,
    IReadOnlyList<RequestSource> Sources);

public sealed record ExpectedResponse(string ContractType, ContractSchemaVersion SchemaVersion, JsonElement JsonSchema);

public sealed record RequestDocument(
    string Alias,
    Guid DocumentRevisionId,
    string Title,
    string FileName,
    int RevisionNumber,
    string? RevisionLabel,
    string ContentSha256);

/// <summary>One extracted location: its key, kind, context (column header or heading path) and text.</summary>
public sealed record RequestSource(string Document, string Location, string Kind, string? Context, string Text);
