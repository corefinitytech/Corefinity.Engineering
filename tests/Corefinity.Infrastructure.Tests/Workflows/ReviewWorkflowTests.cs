using System.Text;
using System.Text.Json;

using Corefinity.AI.Contracts;
using Corefinity.Application.Documents;
using Corefinity.Application.EngineeringData;
using Corefinity.Application.Extraction;
using Corefinity.Application.Projects;
using Corefinity.Contracts.Common;
using Corefinity.Domain.Conflicts;
using Corefinity.Domain.Observations;

namespace Corefinity.Infrastructure.Tests.Workflows;

/// <summary>§15 steps 5–6: a discrepancy is shown with provenance and resolved by an engineer.</summary>
public sealed class ReviewWorkflowTests : IAsyncLifetime
{
    private TestHost _host = null!;
    private ProjectSummary _project = null!;
    private ExtractionRequest _request = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await TestHost.StartAsync();
        _project = await _host.RunAsync<IProjectService, ProjectSummary>(
            s => s.CreateAsync(new CreateProjectRequest("QA-1", "Tower A", null, null), CancellationToken.None));
        var schedule = await RegisterAndExtractAsync("schedules", "equipment-schedule.csv");
        var specification = await RegisterAndExtractAsync("specifications", "mechanical-specification.docx");
        var export = await _host.RunAsync<IObservationPackageService, ExtractionRequestExport>(
            s => s.ExportExtractionRequestAsync(_project.Id, [schedule, specification], CancellationToken.None));
        _request = JsonSerializer.Deserialize<ExtractionRequest>(export.Json, ContractJson.Options)!;
    }

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private async Task<Domain.Common.DocumentRevisionId> RegisterAndExtractAsync(string folder, string file)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory!.FullName, "Corefinity.Engineering.sln")))
        {
            directory = directory.Parent;
        }

        var document = await _host.RunAsync<IDocumentService, DocumentSummary>(
            s => s.RegisterAsync(new RegisterDocumentRequest(_project.Id, Path.Combine(directory.FullName, "samples", folder, file), null, null), CancellationToken.None));
        await _host.RunAsync<IExtractionService, ExtractionOutcome>(s => s.ExtractAsync(document.LatestRevision!.Id, CancellationToken.None));
        return document.LatestRevision!.Id;
    }

    private string Paragraph(string startsWith) => _request.Sources.Single(s => s.Document == "D2" && s.Text.StartsWith(startsWith, StringComparison.Ordinal)).Location;

    private async Task<ObservationImportOutcome> ImportAsync(params PackageObservation[] observations)
    {
        var package = new ObservationPackage(
            new ContractHeader(AiContractTypes.ObservationPackage, new ContractSchemaVersion(1, 0), Guid.NewGuid(), _request.Header.ProjectId, _host.Clock.GetUtcNow()),
            new PackageProducer(PackageProducerKind.Ai, "Test model"),
            [.. _request.Documents.Select(d => new PackageDocument(d.Alias, d.ContentSha256))],
            observations);
        var json = JsonSerializer.Serialize(package, ContractJson.Options);
        return await _host.RunAsync<IObservationPackageService, ObservationImportOutcome>(
            s => s.ImportObservationPackageAsync(_project.Id, "answer.json", Encoding.UTF8.GetBytes(json), CancellationToken.None));
    }

    private static PackageObservation Airflow(string tag, decimal value, string document, string location) =>
        new(tag, "airflow", new ObservedValue(ObservedValueKind.Number, Number: value, Unit: "L/s"), [new SourceCitation(document, location)], "Air Handling Unit");

    private Task<IReadOnlyList<ConflictView>> ConflictsAsync() =>
        _host.RunAsync<IReviewService, IReadOnlyList<ConflictView>>(s => s.ListConflictsAsync(_project.Id, CancellationToken.None));

    private Task<IReadOnlyList<EngineeringEntityView>> EntitiesAsync() =>
        _host.RunAsync<IReviewService, IReadOnlyList<EngineeringEntityView>>(s => s.ListEntitiesAsync(_project.Id, CancellationToken.None));

    private Task<ReviewOutcome> AcceptAsync(InterpretationView value, string? comment = null) =>
        _host.RunAsync<IReviewService, ReviewOutcome>(s => s.AcceptAsync(value.Id, comment, CancellationToken.None));

    private Task<ReviewOutcome> RejectAsync(InterpretationView value, string? comment = null) =>
        _host.RunAsync<IReviewService, ReviewOutcome>(s => s.RejectAsync(value.Id, comment, CancellationToken.None));

    private Task<ObservationImportOutcome> ImportDemoAsync() => ImportAsync(
        Airflow("AHU-01", 5000, "D1", "D2"),
        Airflow("AHU-01", 5500, "D2", Paragraph("AHU-01")),
        Airflow("AHU-02", 3500, "D1", "D3"),
        Airflow("AHU-02", 3500, "D2", Paragraph("AHU-02")));

    [Fact]
    public async Task Discrepancy_IsDetectedOnImport_WithBothSources()
    {
        await ImportDemoAsync();

        var conflict = Assert.Single(await ConflictsAsync());
        Assert.Equal(("AHU-01", "airflow", ConflictStatus.Open), (conflict.EntityTag, conflict.AttributeKey, conflict.Status));
        Assert.Equal("5000 L/s vs 5500 L/s", conflict.ValuesSummary);
        Assert.Equal(["equipment-schedule", "mechanical-specification"], conflict.Values.Select(v => Assert.Single(v.Sources).Document).Order());
        Assert.All(conflict.Values, v => Assert.True(v.InOpenConflict));
    }

    [Fact]
    public async Task ConfirmingAValue_ResolvesTheConflict_SupersedesTheOther_AndSetsTheEntity()
    {
        await ImportDemoAsync();
        var conflict = Assert.Single(await ConflictsAsync());
        var spec = conflict.Values.Single(v => v.Value == "5500 L/s");

        var outcome = await AcceptAsync(spec, "Specification governs.");

        Assert.Contains("superseded 5000 L/s", outcome.Summary, StringComparison.Ordinal);
        var resolved = Assert.Single(await ConflictsAsync());
        Assert.Equal((ConflictStatus.Resolved, ConflictResolution.ValueConfirmed), (resolved.Status, resolved.Resolution));
        Assert.Equal(InterpretationStatus.Superseded, resolved.Values.Single(v => v.Value == "5000 L/s").Status);
        Assert.Equal("Specification governs.", resolved.Note);

        var entity = Assert.Single(await EntitiesAsync());
        Assert.Equal(("AHU-01", "Air Handling Unit"), (entity.Tag, entity.Category));
        var attribute = Assert.Single(entity.Attributes);
        Assert.Equal(("airflow", "5500 L/s"), (attribute.Key, attribute.Value));
        Assert.Contains("mechanical-specification", attribute.Provenance, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RejectingOneSide_ClosesTheConflict_ButConfirmsNothing()
    {
        await ImportDemoAsync();
        var conflict = Assert.Single(await ConflictsAsync());

        var outcome = await RejectAsync(conflict.Values.Single(v => v.Value == "5000 L/s"), "Old schedule revision.");

        Assert.Contains("5500 L/s remains and still needs confirmation", outcome.Summary, StringComparison.Ordinal);
        var closed = Assert.Single(await ConflictsAsync());
        Assert.Equal(ConflictResolution.RejectedToOneValue, closed.Resolution);
        Assert.Equal(InterpretationStatus.Proposed, closed.Values.Single(v => v.Value == "5500 L/s").Status);
        Assert.Empty(await EntitiesAsync());
    }

    [Fact]
    public async Task LeavingUnresolved_RecordsANote_AndKeepsItOpen()
    {
        await ImportDemoAsync();
        var conflict = Assert.Single(await ConflictsAsync());

        await _host.RunAsync<IReviewService, ReviewOutcome>(s => s.AddConflictNoteAsync(conflict.Id, "Asked the consultant.", CancellationToken.None));

        var still = Assert.Single(await ConflictsAsync());
        Assert.Equal((ConflictStatus.Open, "Asked the consultant."), (still.Status, still.Note));
        Assert.Empty(await EntitiesAsync());
    }

    [Fact]
    public async Task AgreeingProposals_AreAcceptedTogether()
    {
        await ImportDemoAsync();
        var interpretations = await _host.RunAsync<IObservationPackageService, IReadOnlyList<InterpretationView>>(s => s.ListInterpretationsAsync(_project.Id, CancellationToken.None));
        var ahu02 = Assert.Single(interpretations, i => i.NormalizedTag == "AHU-02");

        await AcceptAsync(ahu02);
        await ImportAsync(Airflow("AHU-02", 3500, "D1", "D3"));
        var again = await _host.RunAsync<IObservationPackageService, IReadOnlyList<InterpretationView>>(s => s.ListInterpretationsAsync(_project.Id, CancellationToken.None));
        var newProposal = again.Single(i => i.NormalizedTag == "AHU-02" && i.Status == InterpretationStatus.Proposed);

        Assert.DoesNotContain(await ConflictsAsync(), c => c.EntityTag == "AHU-02");
        await AcceptAsync(newProposal);
        Assert.Equal("3500 L/s", Assert.Single(await EntitiesAsync()).Attributes.Single().Value);
    }

    [Fact]
    public async Task NewDisagreementWithAConfirmedValue_OpensANewConflict()
    {
        await ImportDemoAsync();
        var conflict = Assert.Single(await ConflictsAsync());
        await AcceptAsync(conflict.Values.Single(v => v.Value == "5500 L/s"));

        var outcome = await ImportAsync(Airflow("AHU-01", 6000, "D1", "D2"));

        Assert.Equal(1, outcome.NewConflictCount);
        var open = Assert.Single(await ConflictsAsync(), c => c.Status == ConflictStatus.Open);
        Assert.Equal(["5500 L/s", "6000 L/s"], open.Values.Select(v => v.Value).Order());
        Assert.Contains(open.Values, v => v.Status == InterpretationStatus.Accepted);
    }

    [Fact]
    public async Task ReviewedInterpretation_CannotBeReviewedAgain()
    {
        await ImportDemoAsync();
        var value = Assert.Single(await ConflictsAsync()).Values[0];
        await RejectAsync(value);

        await Assert.ThrowsAsync<Domain.Common.DomainException>(() => AcceptAsync(value));
    }
}
