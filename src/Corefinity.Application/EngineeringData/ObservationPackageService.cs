using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Corefinity.AI.Contracts;
using Corefinity.Application.Common.Abstractions;
using Corefinity.Application.Common.Errors;
using Corefinity.Contracts.Common;
using Corefinity.Domain.Audit;
using Corefinity.Domain.Common;
using Corefinity.Domain.Documents;
using Corefinity.Domain.EngineeringEntities;
using Corefinity.Domain.Observations;
using Corefinity.Domain.Sources;

using Microsoft.Extensions.Logging;

namespace Corefinity.Application.EngineeringData;

/// <summary>
/// The AI exchange of master specification §9: export a scoped extraction request; import the observation package
/// that answers it. Nothing is sent anywhere by the application. Imported values become proposed interpretations
/// only; they never change confirmed engineering data.
/// </summary>
public interface IObservationPackageService
{
    Task<ExtractionRequestExport> ExportExtractionRequestAsync(ProjectId projectId, IReadOnlyCollection<DocumentRevisionId> revisionIds, CancellationToken cancellationToken);

    Task<ObservationImportOutcome> ImportObservationPackageAsync(ProjectId projectId, string fileName, byte[] content, CancellationToken cancellationToken);

    Task<IReadOnlyList<ContractImportView>> ListImportsAsync(ProjectId projectId, CancellationToken cancellationToken);

    Task<IReadOnlyList<InterpretationView>> ListInterpretationsAsync(ProjectId projectId, CancellationToken cancellationToken);
}

internal sealed partial class ObservationPackageService(
    IProjectRepository projects,
    IDocumentRepository documents,
    ISourceReferenceRepository sourceReferences,
    IContractImportRepository imports,
    IObservationRepository observations,
    IInterpretationRepository interpretations,
    IJsonSchemaValidator schemaValidator,
    IAuditLog auditLog,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock,
    ILogger<ObservationPackageService> logger) : IObservationPackageService
{
    public const int MaxPackageBytes = ObservationPackageLimits.MaxPackageBytes;
    public const int MaxRequestSources = 20_000;
    public const int MaxReportedErrors = 100;

    /// <summary>
    /// Generic instructions; they name no customer, discipline-specific rule or attribute list. The user can edit the
    /// exported file before sending it.
    /// </summary>
    internal const string DefaultInstructions =
        "You are reading extracted content from engineering project documents. Each item in 'sources' is one cell, " +
        "paragraph or table cell, identified by a document alias and a location key. " +
        "Identify engineering items by the tags written in the sources (for example equipment tags) and report every " +
        "attribute value the sources state for them. Answer with ONE JSON document that satisfies response.jsonSchema " +
        "exactly: contract type 'corefinity.observation-package', schema version '1.0', a new random packageId, the same " +
        "projectId as this request, requestId set to this request's packageId, createdAtUtc in UTC, and the same document " +
        "aliases and contentSha256 values as listed here. Rules: report only values that are written in the sources; never " +
        "infer, calculate, convert units or fill gaps. Cite every source location a value was read from, using the location " +
        "keys exactly as given. Use lower-case attribute keys with hyphens (for example 'airflow', 'cooling-capacity') and " +
        "use the same key for the same quantity in every document. Give numbers as JSON numbers with the unit in 'unit' as " +
        "written in the source. If the same item has different values in different sources, report each one separately; " +
        "do not choose between them. Output only the JSON, with no commentary.";

    public async Task<ExtractionRequestExport> ExportExtractionRequestAsync(
        ProjectId projectId, IReadOnlyCollection<DocumentRevisionId> revisionIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(revisionIds);
        var project = await projects.FindAsync(projectId, cancellationToken).ConfigureAwait(false)
            ?? throw NotFoundException.For("Project", projectId);
        project.EnsureActive();
        if (revisionIds.Count == 0)
        {
            throw new DomainException("Select at least one extracted document revision.");
        }

        var projectDocuments = await documents.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        var requestDocuments = new List<RequestDocument>();
        var sources = new List<RequestSource>();
        foreach (var revisionId in revisionIds.Distinct())
        {
            var document = projectDocuments.FirstOrDefault(d => d.Revisions.Any(r => r.Id == revisionId))
                ?? throw NotFoundException.For("Document revision", revisionId);
            var revision = document.GetRevision(revisionId);
            if (revision.ProcessingStatus != RevisionProcessingStatus.Extracted)
            {
                throw new DomainException($"Revision {revision.Number} of '{document.Title}' has not been extracted, so it has no content to send.");
            }

            var alias = "D" + (requestDocuments.Count + 1).ToString(CultureInfo.InvariantCulture);
            requestDocuments.Add(new RequestDocument(alias, revision.Id.Value, document.Title, revision.OriginalFileName, revision.Number, revision.Label, revision.ContentHash.Value));

            var count = await sourceReferences.CountByRevisionAsync(revision.Id, cancellationToken).ConfigureAwait(false);
            if (sources.Count + count > MaxRequestSources)
            {
                throw new DomainException($"The selected revisions contain more than {MaxRequestSources} extracted locations. Select fewer documents per request.");
            }

            var references = await sourceReferences.ListByRevisionAsync(revision.Id, 0, count, cancellationToken).ConfigureAwait(false);
            sources.AddRange(references.Select(r => ToRequestSource(alias, r)));
        }

        var now = clock.GetUtcNow();
        var requestId = Guid.CreateVersion7();
        var request = new ExtractionRequest(
            new ContractHeader(AiContractTypes.ExtractionRequest, AiContractTypes.ExtractionRequestVersion, requestId, projectId.Value, now),
            DefaultInstructions,
            new ExpectedResponse(
                AiContractTypes.ObservationPackage,
                AiContractTypes.ObservationPackageVersion,
                JsonDocument.Parse(ContractSchemas.Get(AiContractTypes.ObservationPackage, AiContractTypes.ObservationPackageVersion)).RootElement.Clone()),
            requestDocuments,
            sources);
        var json = JsonSerializer.Serialize(request, ContractJson.Options);

        auditLog.Record(AuditEvent.Record(projectId, now, currentUser.Name, "contract.extraction-request-exported", "contract-package", requestId,
            $"Extraction request exported: {requestDocuments.Count} revision(s), {sources.Count} location(s). Not sent anywhere by the application."));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var fileName = string.Create(CultureInfo.InvariantCulture, $"{project.Code.Value}-extraction-request-{now:yyyyMMdd-HHmmss}.json");
        return new ExtractionRequestExport(requestId, fileName, json, requestDocuments.Count, sources.Count);
    }

    public async Task<ObservationImportOutcome> ImportObservationPackageAsync(
        ProjectId projectId, string fileName, byte[] content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var project = await projects.FindAsync(projectId, cancellationToken).ConfigureAwait(false)
            ?? throw NotFoundException.For("Project", projectId);
        project.EnsureActive();
        var displayName = Path.GetFileName(string.IsNullOrWhiteSpace(fileName) ? "package.json" : fileName);
        var hash = ContentHash.FromHex(Convert.ToHexStringLower(SHA256.HashData(content)));

        var reader = new PackageReader(content);
        var errors = new List<ContractValidationError>();
        ObservationPackage? package = null;

        if (content.Length > MaxPackageBytes)
        {
            errors.Add(new("$", "too-large", $"The package is larger than {MaxPackageBytes / (1024 * 1024)} MB."));
        }
        else if (reader.Text is null)
        {
            errors.Add(new("$", ContractErrorCodes.InvalidFormat, "The file is not UTF-8 text."));
        }
        else
        {
            var schema = ContractSchemas.Get(AiContractTypes.ObservationPackage, AiContractTypes.ObservationPackageVersion);
            errors.AddRange(schemaValidator.Validate(schema, reader.Text, MaxReportedErrors));
            if (errors.Count == 0)
            {
                try
                {
                    package = JsonSerializer.Deserialize<ObservationPackage>(reader.Text, ContractJson.Options)
                        ?? throw new JsonException("The package is empty.");
                }
                catch (JsonException ex)
                {
                    errors.Add(new(ex.Path ?? "$", ContractErrorCodes.InvalidFormat, ex.Message));
                }
            }
        }

        var accepted = new List<Observation>();
        var contractImportId = default(ContractImportId);
        ContractImport record;
        var now = clock.GetUtcNow();
        if (package is not null)
        {
            errors.AddRange(ContractHeaderValidator.Validate(package.Header, AiContractTypes.ObservationPackage, AiContractTypes.ObservationPackageVersion).Errors);
            if (package.Header.ProjectId != projectId.Value)
            {
                errors.Add(new("header.projectId", "wrong-project", $"The package belongs to project {package.Header.ProjectId}, not to the open project ({project.Code})."));
            }

            var previous = await imports.FindAcceptedAsync(projectId, package.Header.PackageId, cancellationToken).ConfigureAwait(false);
            if (previous is not null)
            {
                errors.Add(new("header.packageId", "duplicate", $"This package was already imported on {previous.ImportedAtUtc:yyyy-MM-dd HH:mm} UTC ('{previous.FileName}')."));
            }
        }

        if (package is not null && errors.Count == 0)
        {
            contractImportId = ContractImportId.New();
            accepted = await BuildObservationsAsync(projectId, package, contractImportId, now, errors, cancellationToken).ConfigureAwait(false);
        }

        if (errors.Count > 0)
        {
            var message = Truncate(string.Join(Environment.NewLine, errors.Take(MaxReportedErrors).Select(e => $"{e.Path}: {e.Message}")), ContractImport.MessageMaxLength);
            record = ContractImport.Rejected(projectId, reader.ContractType ?? AiContractTypes.ObservationPackage, reader.SchemaVersion, reader.PackageId,
                displayName, hash, now, currentUser.Name, message);
            imports.Add(record);
            auditLog.Record(AuditEvent.Record(projectId, now, currentUser.Name, "contract.observation-package-rejected", "contract-import", record.Id.Value,
                Truncate($"Observation package '{displayName}' rejected with {errors.Count} error(s). First: {errors[0].Path}: {errors[0].Message}", AuditEvent.SummaryMaxLength)));
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            LogRejected(logger, displayName, errors.Count);
            return new ObservationImportOutcome(record.Id, ContractImportStatus.Rejected, 0, 0, [.. errors.Take(MaxReportedErrors)]);
        }

        var producerKind = package!.Producer.Kind switch
        {
            PackageProducerKind.Ai => ProducerKind.Ai,
            PackageProducerKind.Rule => ProducerKind.Rule,
            _ => ProducerKind.Manual,
        };
        var proposed = accepted
            .GroupBy(o => (o.NormalizedTag, Key: o.AttributeKey.Value, o.Value))
            .Select(g => Interpretation.Propose([.. g], producerKind, now))
            .ToList();
        var producerName = package.Producer.Version is null ? package.Producer.Name : $"{package.Producer.Name} {package.Producer.Version}";
        var summary = $"{accepted.Count} observation(s) of {accepted.Select(o => o.NormalizedTag).Distinct().Count()} item(s), proposed as {proposed.Count} interpretation(s) for review.";
        record = ContractImport.Accepted(contractImportId, projectId, package.Header.ContractType, package.Header.SchemaVersion.ToString(),
            package.Header.PackageId, displayName, hash, now, currentUser.Name, producerKind, producerName, accepted.Count, summary);

        imports.Add(record);
        observations.AddRange(accepted);
        interpretations.AddRange(proposed);
        auditLog.Record(AuditEvent.Record(projectId, now, currentUser.Name, "contract.observation-package-accepted", "contract-import", record.Id.Value,
            Truncate($"Observation package '{displayName}' from {producerName} accepted: {summary}", AuditEvent.SummaryMaxLength)));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        LogAccepted(logger, displayName, accepted.Count, proposed.Count);
        return new ObservationImportOutcome(record.Id, ContractImportStatus.Accepted, accepted.Count, proposed.Count, []);
    }

    public async Task<IReadOnlyList<ContractImportView>> ListImportsAsync(ProjectId projectId, CancellationToken cancellationToken) =>
        [.. (await imports.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false)).Select(ContractImportView.From)];

    public async Task<IReadOnlyList<InterpretationView>> ListInterpretationsAsync(ProjectId projectId, CancellationToken cancellationToken)
    {
        var list = await interpretations.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        var observationList = await observations.GetManyAsync([.. list.SelectMany(i => i.ObservationIds).Distinct()], cancellationToken).ConfigureAwait(false);
        var observationById = observationList.ToDictionary(o => o.Id);
        var sources = (await sourceReferences.GetManyAsync([.. observationList.SelectMany(o => o.SourceReferenceIds).Distinct()], cancellationToken).ConfigureAwait(false))
            .ToDictionary(s => s.Id);
        var revisions = (await documents.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false))
            .SelectMany(d => d.Revisions.Select(r => (Revision: r, Document: d)))
            .ToDictionary(x => x.Revision.Id);
        var importList = await imports.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
        var producers = importList.ToDictionary(i => i.Id, i => i.ProducerName ?? i.FileName);

        return
        [
            .. list
                .OrderBy(i => i.NormalizedTag, StringComparer.Ordinal)
                .ThenBy(i => i.AttributeKey.Value, StringComparer.Ordinal)
                .ThenBy(i => i.CreatedAtUtc)
                .Select(i =>
                {
                    var supporting = i.ObservationIds.Select(id => observationById[id]).ToList();
                    var sourceViews = supporting
                        .SelectMany(o => o.SourceReferenceIds)
                        .Distinct()
                        .Select(id => sources[id])
                        .Select(s => new SourceView(s.Id, revisions[s.DocumentRevisionId].Document.Title, revisions[s.DocumentRevisionId].Revision.Number, s.Describe(), s.ExtractedText))
                        .ToList();
                    var producer = string.Join(", ", supporting.Select(o => producers.GetValueOrDefault(o.ContractImportId, "?")).Distinct());
                    var confidence = supporting.Select(o => o.Confidence).Where(c => c is not null).Min();
                    return new InterpretationView(i.Id, i.EntityTag.Value, i.NormalizedTag, i.AttributeKey.Value, i.ProposedValue.ToString(), i.Status,
                        producer, i.CreatedAtUtc, i.ReviewedBy, i.ReviewedAtUtc, i.ReviewComment, confidence, sourceViews);
                }),
        ];
    }

    private async Task<List<Observation>> BuildObservationsAsync(
        ProjectId projectId, ObservationPackage package, ContractImportId importId, DateTimeOffset now,
        List<ContractValidationError> errors, CancellationToken cancellationToken)
    {
        // Resolve each cited document by the exact bytes it was made from.
        var projectRevisions = (await documents.ListByProjectAsync(projectId, cancellationToken).ConfigureAwait(false))
            .SelectMany(d => d.Revisions.Select(r => (Revision: r, Document: d)))
            .ToList();
        var revisionByAlias = new Dictionary<string, DocumentRevision>(StringComparer.Ordinal);
        for (var i = 0; i < package.Documents.Count; i++)
        {
            var cited = package.Documents[i];
            var path = $"documents[{i}]";
            if (revisionByAlias.ContainsKey(cited.Alias))
            {
                errors.Add(new(path + ".alias", "duplicate", $"Document alias '{cited.Alias}' is listed twice."));
                continue;
            }

            var match = projectRevisions.Where(x => x.Revision.ContentHash.Value == cited.ContentSha256).ToList();
            if (match.Count == 0)
            {
                errors.Add(new(path + ".contentSha256", "unknown-document", $"No revision with SHA-256 {cited.ContentSha256} exists in this project. Import and extract the document first."));
                continue;
            }

            var revision = match[0].Revision;
            if (revision.ProcessingStatus != RevisionProcessingStatus.Extracted)
            {
                errors.Add(new(path, "not-extracted", $"Revision {revision.Number} of '{match[0].Document.Title}' has not been extracted, so its locations cannot be cited."));
                continue;
            }

            revisionByAlias[cited.Alias] = revision;
        }

        // Resolve every cited location in one query per revision.
        var resolved = new Dictionary<(string Alias, string Location), SourceReferenceId>();
        foreach (var group in package.Observations.SelectMany(o => o.Sources).GroupBy(s => s.Document, StringComparer.Ordinal))
        {
            if (!revisionByAlias.TryGetValue(group.Key, out var revision))
            {
                continue;
            }

            var keys = group.Select(s => s.Location).Distinct(StringComparer.Ordinal).ToList();
            foreach (var reference in await sourceReferences.FindByLocationKeysAsync(revision.Id, keys, cancellationToken).ConfigureAwait(false))
            {
                resolved[(group.Key, reference.LocationKey)] = reference.Id;
            }
        }

        var knownAliases = package.Documents.Select(d => d.Alias).ToHashSet(StringComparer.Ordinal);
        var result = new List<Observation>();
        for (var i = 0; i < package.Observations.Count && errors.Count < MaxReportedErrors; i++)
        {
            var item = package.Observations[i];
            var path = $"observations[{i}]";
            var before = errors.Count;

            var tag = TryCreate(() => EntityTag.Create(item.EntityTag), path + ".entityTag", errors);
            var key = TryCreate(() => AttributeKey.Create(item.AttributeKey), path + ".attributeKey", errors);
            var value = TryCreate(() => ToAttributeValue(item.Value), path + ".value", errors);

            var sourceIds = new List<SourceReferenceId>();
            var citesUnresolvedDocument = false; // already reported once under 'documents'
            for (var s = 0; s < item.Sources.Count; s++)
            {
                var citation = item.Sources[s];
                if (!knownAliases.Contains(citation.Document))
                {
                    errors.Add(new($"{path}.sources[{s}].document", "unknown-alias", $"Document alias '{citation.Document}' is not listed in 'documents'."));
                }
                else if (resolved.TryGetValue((citation.Document, citation.Location), out var id))
                {
                    sourceIds.Add(id);
                }
                else if (revisionByAlias.ContainsKey(citation.Document))
                {
                    errors.Add(new($"{path}.sources[{s}].location", "unknown-location", $"Location '{citation.Location}' does not exist in document '{citation.Document}'."));
                }
                else
                {
                    citesUnresolvedDocument = true;
                }
            }

            if (errors.Count == before && !citesUnresolvedDocument)
            {
                var observation = TryCreate(
                    () => Observation.Create(projectId, importId, tag!, item.EntityCategory, item.EntityType, key!, value!, item.Confidence, item.Note, sourceIds, now),
                    path, errors);
                if (observation is not null)
                {
                    result.Add(observation);
                }
            }
        }

        return result;
    }

    private static AttributeValue ToAttributeValue(ObservedValue value) => value.Kind switch
    {
        ObservedValueKind.Text when value.Number is null && value.Boolean is null && value.Unit is null => AttributeValue.FromText(value.Text),
        ObservedValueKind.Number when value.Number is not null && value.Text is null && value.Boolean is null => AttributeValue.FromNumber(value.Number.Value, value.Unit),
        ObservedValueKind.Boolean when value.Boolean is not null && value.Text is null && value.Number is null && value.Unit is null => AttributeValue.FromBoolean(value.Boolean.Value),
        _ => throw new DomainException($"A {value.Kind.ToString().ToLowerInvariant()} value must set only its own member."),
    };

    private static T? TryCreate<T>(Func<T> create, string path, List<ContractValidationError> errors)
        where T : class
    {
        try
        {
            return create();
        }
        catch (DomainException ex)
        {
            errors.Add(new(path, "invalid-value", ex.Message));
            return null;
        }
    }

    private static RequestSource ToRequestSource(string alias, SourceReference reference) => reference switch
    {
        SpreadsheetCellReference c => new(alias, c.LocationKey, "spreadsheet-cell", c.ColumnHeader, c.ExtractedText),
        DocumentTableCellReference t => new(alias, t.LocationKey, "document-table-cell", t.ColumnHeader ?? t.HeadingPath, t.ExtractedText),
        DocumentParagraphReference p => new(alias, p.LocationKey, p.IsHeading ? "document-heading" : "document-paragraph", p.HeadingPath, p.ExtractedText),
        _ => throw new InvalidOperationException($"Unsupported source reference type {reference.GetType().Name}."),
    };

    private static string Truncate(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";

    [LoggerMessage(EventId = 1300, Level = LogLevel.Information, Message = "Observation package '{FileName}' accepted: {Observations} observations, {Interpretations} interpretations")]
    private static partial void LogAccepted(ILogger logger, string fileName, int observations, int interpretations);

    [LoggerMessage(EventId = 1301, Level = LogLevel.Warning, Message = "Observation package '{FileName}' rejected with {ErrorCount} errors")]
    private static partial void LogRejected(ILogger logger, string fileName, int errorCount);

    /// <summary>Lenient first look at a package, so that even a rejected file is recorded with what it claims to be.</summary>
    private sealed class PackageReader
    {
        private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        public PackageReader(byte[] content)
        {
            try
            {
                var span = content.AsSpan();
                if (span.StartsWith(Encoding.UTF8.Preamble))
                {
                    span = span[Encoding.UTF8.Preamble.Length..];
                }

                Text = StrictUtf8.GetString(span);
            }
            catch (DecoderFallbackException)
            {
                return;
            }

            try
            {
                using var json = JsonDocument.Parse(Text);
                if (json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("header", out var header) && header.ValueKind == JsonValueKind.Object)
                {
                    ContractType = ReadString(header, "contractType", ContractImport.ContractTypeMaxLength);
                    SchemaVersion = ReadString(header, "schemaVersion", ContractImport.SchemaVersionMaxLength);
                    PackageId = header.TryGetProperty("packageId", out var id) && id.ValueKind == JsonValueKind.String && id.TryGetGuid(out var guid) ? guid : null;
                }
            }
            catch (JsonException)
            {
                // Reported by schema validation.
            }
        }

        public string? Text { get; }

        public string? ContractType { get; }

        public string? SchemaVersion { get; }

        public Guid? PackageId { get; }

        private static string? ReadString(JsonElement element, string name, int maxLength) =>
            element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text
                ? (text.Length <= maxLength ? text : text[..maxLength])
                : null;
    }
}
