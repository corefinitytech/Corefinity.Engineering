using System.Text;
using System.Text.Json;

using Corefinity.AI.Contracts;
using Corefinity.Application.Common.Abstractions;
using Corefinity.Application.EngineeringData;
using Corefinity.Application.Operations;
using Corefinity.Contracts.Common;
using Corefinity.Domain.Conflicts;
using Corefinity.Domain.Observations;
using Corefinity.Domain.Operations;
using Corefinity.SampleGenerator;

using Microsoft.Extensions.DependencyInjection;

namespace Corefinity.Infrastructure.Tests.Workflows;

/// <summary>
/// The whole §15 vertical slice with the controlled demonstration dataset (samples/), exactly as
/// docs/DEMONSTRATION.md walks through it. Only the AI step (the hand-written sample answer) and Revit (simulated
/// add-in, same packages and precondition rules) are stand-ins.
/// </summary>
public sealed class DemonstrationTests : IAsyncLifetime
{
    private static readonly string[] SampleFiles = ["schedules/equipment-schedule.csv", "specifications/mechanical-specification.docx"];

    private TestHost _host = null!;
    private DemoScenario _demo = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await TestHost.StartAsync();
        _demo = await DemoScenario.CreateAsync(_host, confirmValues: false);
    }

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private static string Repository()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory!.FullName, "Corefinity.Engineering.sln")))
        {
            directory = directory.Parent;
        }

        return directory.FullName;
    }

    private static string Template() =>
        File.ReadAllText(Path.Combine(Repository(), "samples", "ai-responses", "demo-observation-package.template.json"));

    private async Task<ObservationImportOutcome> ImportDemoAnswerAsync(bool specificationFirst = false)
    {
        var schedule = await _demo.RegisterAndExtractAsync("schedules", "equipment-schedule.csv");
        var specification = await _demo.RegisterAndExtractAsync("specifications", "mechanical-specification.docx");
        var export = await _host.RunAsync<IObservationPackageService, ExtractionRequestExport>(
            s => s.ExportExtractionRequestAsync(_demo.Project.Id, specificationFirst ? [specification, schedule] : [schedule, specification], CancellationToken.None));
        var answer = DemoAnswer.Bind(export.Json, Template(), _host.Clock.GetUtcNow());
        return await _host.RunAsync<IObservationPackageService, ObservationImportOutcome>(
            s => s.ImportObservationPackageAsync(_demo.Project.Id, "demo-answer.json", Encoding.UTF8.GetBytes(answer), CancellationToken.None));
    }

    private Task<T> Review<T>(Func<IReviewService, Task<T>> action) => _host.RunAsync(action);

    private Task<T> Operations<T>(Func<IOperationService, Task<T>> action) => _host.RunAsync(action);

    [Fact]
    public async Task TemplateIsValid_AndCitesTheCommittedSampleFiles()
    {
        var template = Template();
        var validator = _host.Provider.GetRequiredService<IJsonSchemaValidator>();
        Assert.Empty(validator.Validate(ContractSchemas.Get(AiContractTypes.ObservationPackage, AiContractTypes.ObservationPackageVersion), template, 10));

        var package = JsonSerializer.Deserialize<ObservationPackage>(template, ContractJson.Options)!;
        var expected = SampleFiles.Select(f => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(Repository(), "samples", f)))));
        Assert.Equal(expected, package.Documents.Select(d => d.ContentSha256));
        Assert.Equal(PackageProducerKind.Manual, package.Producer.Kind);
    }

    [Fact]
    public async Task Binding_RefusesARequestWithoutTheSampleDocuments()
    {
        await _demo.RegisterAndExtractAsync("schedules", "equipment-schedule.csv");
        var documents = await _host.RunAsync<Application.Documents.IDocumentService, IReadOnlyList<Application.Documents.DocumentSummary>>(
            s => s.ListAsync(_demo.Project.Id, CancellationToken.None));
        var export = await _host.RunAsync<IObservationPackageService, ExtractionRequestExport>(
            s => s.ExportExtractionRequestAsync(_demo.Project.Id, [documents[0].LatestRevision!.Id], CancellationToken.None));

        Assert.Throws<InvalidDataException>(() => DemoAnswer.Bind(export.Json, Template(), _host.Clock.GetUtcNow()));
    }

    [Fact]
    public async Task Import_ShowsTheConflict_WithBothSources_AndTheMissingValue()
    {
        var outcome = await ImportDemoAnswerAsync(specificationFirst: true); // aliases are re-mapped by content hash

        Assert.Equal((ContractImportStatus.Accepted, 20, 1), (outcome.Status, outcome.ObservationCount, outcome.NewConflictCount));
        var conflict = Assert.Single(await Review(s => s.ListConflictsAsync(_demo.Project.Id, CancellationToken.None)));
        Assert.Equal(("AHU-01", "airflow"), (conflict.EntityTag, conflict.AttributeKey));
        var schedule = Assert.Single(conflict.Values, v => v.Value == "5000 L/s");
        var specification = Assert.Single(conflict.Values, v => v.Value == "5500 L/s");
        Assert.Contains(schedule.Sources, s => s.Document == "equipment-schedule" && s.Text == "5000");
        Assert.Contains(specification.Sources, s => s.Document == "mechanical-specification" && s.Text.Contains("5500 L/s", StringComparison.Ordinal));

        var missing = Assert.Single(await Review(s => s.ListMissingInformationAsync(_demo.Project.Id, CancellationToken.None)));
        Assert.Equal(("FCU-03", "Fan Coil Unit", "cooling-capacity"), (missing.Tag, missing.Category, missing.AttributeKey));
        Assert.Contains("FCU-01, FCU-02", missing.Explanation, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FullSlice_FromDocumentsToAVerifiedChangeInTheModel()
    {
        await ImportDemoAnswerAsync();
        var conflict = Assert.Single(await Review(s => s.ListConflictsAsync(_demo.Project.Id, CancellationToken.None)));

        // Step 6: first left unresolved with a note, then the specification value confirmed.
        await Review(s => s.AddConflictNoteAsync(conflict.Id, "Asked the designer which airflow is current.", CancellationToken.None));
        var specificationValue = conflict.Values.Single(v => v.Value == "5500 L/s");
        await Review(s => s.AcceptAsync(specificationValue.Id, "Designer confirmed the specification.", CancellationToken.None));
        Assert.Equal(ConflictStatus.Resolved, Assert.Single(await Review(s => s.ListConflictsAsync(_demo.Project.Id, CancellationToken.None))).Status);

        // Step 7: model read and AHU-01 identified by its Mark.
        _demo.WriteStandardSnapshot();
        await _demo.ReceiveAsync();
        Assert.Contains("AHU-01", await _demo.LinkSuggestedAsync(), StringComparison.Ordinal);

        // Steps 8–9: one safe metadata change, shown with target, previous value, new value and source; approved.
        await Operations(s => s.SetMappingAsync(_demo.Project.Id, "airflow", "CF_Airflow", CancellationToken.None));
        Assert.Equal(1, (await Operations(s => s.PrepareAsync(_demo.Project.Id, CancellationToken.None))).Proposed);
        var operation = Assert.Single(await Operations(s => s.ListOperationsAsync(_demo.Project.Id, CancellationToken.None)));
        Assert.Equal(("uid-ahu-01", null, "5500 L/s"), (operation.ElementUniqueId, operation.ExpectedPreviousValue, operation.NewValue));
        Assert.Contains("mechanical-specification", operation.SupportingSources, StringComparison.Ordinal);
        Assert.Contains("shall deliver a supply airflow of 5500 L/s", operation.SupportingSources, StringComparison.Ordinal);
        await Operations(s => s.ApproveAsync(operation.Id, null, CancellationToken.None));

        // Steps 10–11: executed with preconditions, read back, recorded.
        await Operations(s => s.SendApprovedAsync(_demo.Project.Id, CancellationToken.None));
        _demo.ExecuteAsRevit(o => DemoScenario.Live(o, null));
        await _demo.ReceiveAsync();

        var done = Assert.Single(await Operations(s => s.ListOperationsAsync(_demo.Project.Id, CancellationToken.None)));
        Assert.Equal((OperationStatus.Completed, "5500 L/s"), (done.Status, done.ObservedAfter));
        Assert.Equal(ExecutionOutcome.Completed, Assert.Single(await Operations(s => s.ListExecutionsAsync(_demo.Project.Id, CancellationToken.None))).Outcome);

        var trail = (await _host.RunAsync<IAuditLog, IReadOnlyList<Domain.Audit.AuditEvent>>(a => a.ListAsync(_demo.Project.Id, 500, CancellationToken.None)))
            .Select(e => e.EventType).ToHashSet();
        Assert.Superset(new HashSet<string>
        {
            "contract.observation-package-accepted", "review.conflict-noted", "review.interpretation-accepted", "revit.snapshot-imported",
            "revit.element-linked", "operation.mapping-added", "operation.proposed", "operation.approved", "operation.sent", "operation.execution-recorded",
        }, trail);
    }
}
