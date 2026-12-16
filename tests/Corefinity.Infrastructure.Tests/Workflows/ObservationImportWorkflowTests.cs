using System.Text;
using System.Text.Json;

using Corefinity.AI.Contracts;
using Corefinity.Application.Common.Abstractions;
using Corefinity.Application.Documents;
using Corefinity.Application.EngineeringData;
using Corefinity.Application.Extraction;
using Corefinity.Application.Projects;
using Corefinity.Contracts.Common;
using Corefinity.Domain.Common;
using Corefinity.Domain.Observations;
using Corefinity.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Corefinity.Infrastructure.Tests.Workflows;

/// <summary>The §15 steps 2–4 with an AI answer simulated from the exported request.</summary>
public sealed class ObservationImportWorkflowTests : IAsyncLifetime
{
    private TestHost _host = null!;
    private ProjectSummary _project = null!;
    private RevisionSummary _schedule = null!;
    private RevisionSummary _specification = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await TestHost.StartAsync();
        _project = await _host.RunAsync<IProjectService, ProjectSummary>(
            s => s.CreateAsync(new CreateProjectRequest("QA-1", "Tower A", null, null), CancellationToken.None));
        _schedule = await RegisterAndExtractAsync("schedules", "equipment-schedule.csv");
        _specification = await RegisterAndExtractAsync("specifications", "mechanical-specification.docx");
    }

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private async Task<RevisionSummary> RegisterAndExtractAsync(string folder, string file)
    {
        var path = Path.Combine(SamplesRoot(), folder, file);
        var document = await _host.RunAsync<IDocumentService, DocumentSummary>(
            s => s.RegisterAsync(new RegisterDocumentRequest(_project.Id, path, null, null), CancellationToken.None));
        await _host.RunAsync<IExtractionService, ExtractionOutcome>(s => s.ExtractAsync(document.LatestRevision!.Id, CancellationToken.None));
        return document.LatestRevision!;
    }

    private static string SamplesRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory!.FullName, "Corefinity.Engineering.sln")))
        {
            directory = directory.Parent;
        }

        return Path.Combine(directory.FullName, "samples");
    }

    private Task<ExtractionRequestExport> ExportAsync() =>
        _host.RunAsync<IObservationPackageService, ExtractionRequestExport>(
            s => s.ExportExtractionRequestAsync(_project.Id, [_schedule.Id, _specification.Id], CancellationToken.None));

    private Task<ObservationImportOutcome> ImportAsync(string json, string fileName = "answer.json") =>
        _host.RunAsync<IObservationPackageService, ObservationImportOutcome>(
            s => s.ImportObservationPackageAsync(_project.Id, fileName, Encoding.UTF8.GetBytes(json), CancellationToken.None));

    private Task<IReadOnlyList<InterpretationView>> InterpretationsAsync() =>
        _host.RunAsync<IObservationPackageService, IReadOnlyList<InterpretationView>>(s => s.ListInterpretationsAsync(_project.Id, CancellationToken.None));

    private static PackageObservation Airflow(string tag, decimal value, string document, string location) =>
        new(tag, "airflow", new ObservedValue(ObservedValueKind.Number, Number: value, Unit: "L/s"), [new SourceCitation(document, location)], "Air Handling Unit");

    /// <summary>What a well-behaved AI would answer to the exported request.</summary>
    private static ObservationPackage Answer(ExtractionRequest request, params PackageObservation[] observations) =>
        new(
            new ContractHeader(AiContractTypes.ObservationPackage, new ContractSchemaVersion(1, 0), Guid.NewGuid(), request.Header.ProjectId,
                new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero)),
            new PackageProducer(PackageProducerKind.Ai, "Test model", "1"),
            [.. request.Documents.Select(d => new PackageDocument(d.Alias, d.ContentSha256))],
            observations,
            request.Header.PackageId);

    private static string Json(ObservationPackage package) => JsonSerializer.Serialize(package, ContractJson.Options);

    private async Task<(ExtractionRequest Request, string ParagraphKey)> RequestAsync()
    {
        var export = await ExportAsync();
        var request = JsonSerializer.Deserialize<ExtractionRequest>(export.Json, ContractJson.Options)!;
        var paragraph = request.Sources.Single(s => s.Document == "D2" && s.Text.StartsWith("AHU-01", StringComparison.Ordinal));
        return (request, paragraph.Location);
    }

    [Fact]
    public async Task ExportedRequest_SatisfiesItsSchema_AndListsEveryLocation()
    {
        var export = await ExportAsync();

        var validator = _host.Provider.GetRequiredService<IJsonSchemaValidator>();
        Assert.Empty(validator.Validate(ContractSchemas.Get(AiContractTypes.ExtractionRequest, AiContractTypes.ExtractionRequestVersion), export.Json, 10));
        var request = JsonSerializer.Deserialize<ExtractionRequest>(export.Json, ContractJson.Options)!;
        Assert.Equal(["D1", "D2"], request.Documents.Select(d => d.Alias));
        Assert.Equal(_schedule.ContentHash, request.Documents[0].ContentSha256);
        var cell = request.Sources.Single(s => s.Document == "D1" && s.Location == "D2");
        Assert.Equal(("5000", "Airflow (L/s)", "spreadsheet-cell"), (cell.Text, cell.Context, cell.Kind));
        Assert.Contains(request.Sources, s => s.Kind == "document-heading");
        Assert.Equal(export.SourceCount, request.Sources.Count);
        Assert.Equal(AiContractTypes.ObservationPackage, request.Response.ContractType);
        Assert.Equal(JsonValueKind.Object, request.Response.JsonSchema.ValueKind);
    }

    [Fact]
    public async Task ValidPackage_IsStoredAsObservationsAndProposedInterpretations_WithoutTouchingEntities()
    {
        var (request, paragraph) = await RequestAsync();
        var ahu02Paragraph = request.Sources.Single(s => s.Document == "D2" && s.Text.StartsWith("AHU-02", StringComparison.Ordinal)).Location;
        var package = Answer(request,
            Airflow("AHU-01", 5000, "D1", "D2"),
            Airflow("AHU-01", 5500, "D2", paragraph),
            Airflow("AHU-02", 3500, "D1", "D3"),
            Airflow("AHU-02", 3500.0m, "D2", ahu02Paragraph));

        var outcome = await ImportAsync(Json(package));

        Assert.Equal(ContractImportStatus.Accepted, outcome.Status);
        Assert.Empty(outcome.Errors);
        Assert.Equal((4, 3), (outcome.ObservationCount, outcome.InterpretationCount));

        var interpretations = await InterpretationsAsync();
        Assert.All(interpretations, i => Assert.Equal(InterpretationStatus.Proposed, i.Status));
        var ahu01 = interpretations.Where(i => i.NormalizedTag == "AHU-01").ToList();
        Assert.Equal(["5000 L/s", "5500 L/s"], ahu01.Select(i => i.Value).Order());
        var fromSpec = ahu01.Single(i => i.Value == "5500 L/s");
        var source = Assert.Single(fromSpec.Sources);
        Assert.Equal("mechanical-specification", source.Document);
        Assert.StartsWith("AHU-01 shall deliver", source.Text, StringComparison.Ordinal);
        Assert.Contains("3.1 Air Handling Units", source.Location, StringComparison.Ordinal);
        Assert.Equal(2, interpretations.Single(i => i.NormalizedTag == "AHU-02").Sources.Count);
        Assert.Contains("Test model 1", fromSpec.Producer, StringComparison.Ordinal);

        await using var scope = _host.Provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CorefinityDbContext>();
        Assert.Equal(0, await db.EngineeringEntities.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SamePackageTwice_IsRejectedAsDuplicate()
    {
        var (request, _) = await RequestAsync();
        var json = Json(Answer(request, Airflow("AHU-01", 5000, "D1", "D2")));
        await ImportAsync(json);

        var second = await ImportAsync(json);

        Assert.Equal(ContractImportStatus.Rejected, second.Status);
        Assert.Equal("duplicate", Assert.Single(second.Errors).Code);
        Assert.Single(await InterpretationsAsync());
    }

    [Fact]
    public async Task PackageForAnotherProject_IsRejected()
    {
        var (request, _) = await RequestAsync();
        var package = Answer(request, Airflow("AHU-01", 5000, "D1", "D2"));
        package = package with { Header = package.Header with { ProjectId = Guid.NewGuid() } };

        var outcome = await ImportAsync(Json(package));

        Assert.Equal("wrong-project", Assert.Single(outcome.Errors).Code);
    }

    [Fact]
    public async Task SchemaViolations_AreRejected_AndRecordedWithReasons()
    {
        var (request, _) = await RequestAsync();
        var json = Json(Answer(request, Airflow("AHU-01", 5000, "D1", "D2")))
            .Replace("\"kind\": \"number\"", "\"kind\": \"text\"", StringComparison.Ordinal);

        var outcome = await ImportAsync(json, "bad-kind.json");

        Assert.Equal(ContractImportStatus.Rejected, outcome.Status);
        Assert.All(outcome.Errors, e => Assert.Equal("schema", e.Code));
        Assert.Contains(outcome.Errors, e => e.Path.Contains("/observations/0/value", StringComparison.Ordinal));
        var record = Assert.Single(await _host.RunAsync<IObservationPackageService, IReadOnlyList<ContractImportView>>(s => s.ListImportsAsync(_project.Id, CancellationToken.None)));
        Assert.Equal(("bad-kind.json", ContractImportStatus.Rejected), (record.FileName, record.Status));
        Assert.Empty(await InterpretationsAsync());
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("{}")]
    [InlineData("{\"header\": {\"contractType\": \"corefinity.observation-package\"}, \"extra\": 1}")]
    public async Task MalformedFiles_AreRejectedSafely(string content)
    {
        await RequestAsync();

        var outcome = await ImportAsync(content);

        Assert.Equal(ContractImportStatus.Rejected, outcome.Status);
        Assert.NotEmpty(outcome.Errors);
    }

    [Fact]
    public async Task UnknownLocationsAndDocuments_AreRejected()
    {
        var (request, _) = await RequestAsync();
        var package = Answer(request, Airflow("AHU-01", 5000, "D1", "Z99"), Airflow("AHU-01", 5000, "D9", "D2"));

        var outcome = await ImportAsync(Json(package));

        Assert.Equal(["unknown-location", "unknown-alias"], outcome.Errors.Select(e => e.Code));
        Assert.Empty(await InterpretationsAsync());

        var wrongHash = package with { Documents = [new PackageDocument("D1", new string('0', 64)), package.Documents[1]], Observations = [Airflow("AHU-01", 5000, "D1", "D2")] };
        var second = await ImportAsync(Json(wrongHash));
        Assert.Equal("unknown-document", Assert.Single(second.Errors).Code);
    }

    [Fact]
    public async Task InvalidDomainValues_AreReportedPerObservation()
    {
        var (request, _) = await RequestAsync();
        var package = Answer(request, Airflow("   ", 5000, "D1", "D2"));

        var outcome = await ImportAsync(Json(package));

        var error = Assert.Single(outcome.Errors);
        Assert.Equal(("observations[0].entityTag", "invalid-value"), (error.Path, error.Code));
    }
}
