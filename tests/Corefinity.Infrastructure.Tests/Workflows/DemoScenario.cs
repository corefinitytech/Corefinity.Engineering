using System.Text;
using System.Text.Json;

using Corefinity.AI.Contracts;
using Corefinity.Application.Documents;
using Corefinity.Application.EngineeringData;
using Corefinity.Application.Extraction;
using Corefinity.Application.Integrations;
using Corefinity.Application.Projects;
using Corefinity.Contracts.Common;
using Corefinity.Contracts.Revit;

namespace Corefinity.Infrastructure.Tests.Workflows;

/// <summary>
/// The §15 slice up to confirmed data: project, sample documents extracted, an observation package imported and
/// AHU-01 airflow = 5500 L/s, AHU-02 airflow = 3500 L/s confirmed. Also plays the Revit add-in's side of the
/// exchange folder, writing the packages it would write.
/// </summary>
internal sealed class DemoScenario(TestHost host, ProjectSummary project)
{
    public static readonly Guid ModelGuid = Guid.Parse("6f1c0b52-2f3a-4d0e-9a7c-1b2c3d4e5f60");

    public TestHost Host { get; } = host;

    public ProjectSummary Project { get; } = project;

    public string FromRevit => Path.Combine(Host.Root, "exchange", RevitExchangeFolder.FromRevit);

    public string ToRevit => Path.Combine(Host.Root, "exchange", RevitExchangeFolder.ToRevit);

    public static async Task<DemoScenario> CreateAsync(TestHost host, bool confirmValues = true)
    {
        var project = await host.RunAsync<IProjectService, ProjectSummary>(
            s => s.CreateAsync(new CreateProjectRequest("QA-1", "Tower A", null, null), CancellationToken.None));
        var scenario = new DemoScenario(host, project);
        if (confirmValues)
        {
            await scenario.ConfirmDemoValuesAsync();
        }

        return scenario;
    }

    private async Task ConfirmDemoValuesAsync()
    {
        var schedule = await RegisterAndExtractAsync("schedules", "equipment-schedule.csv");
        var specification = await RegisterAndExtractAsync("specifications", "mechanical-specification.docx");
        var export = await Host.RunAsync<IObservationPackageService, ExtractionRequestExport>(
            s => s.ExportExtractionRequestAsync(Project.Id, [schedule, specification], CancellationToken.None));
        var request = JsonSerializer.Deserialize<ExtractionRequest>(export.Json, ContractJson.Options)!;
        string Paragraph(string start) => request.Sources.Single(s => s.Document == "D2" && s.Text.StartsWith(start, StringComparison.Ordinal)).Location;
        static PackageObservation Airflow(string tag, decimal value, string document, string location) =>
            new(tag, "airflow", new ObservedValue(ObservedValueKind.Number, Number: value, Unit: "L/s"), [new SourceCitation(document, location)], "Air Handling Unit");

        var package = new ObservationPackage(
            new ContractHeader(AiContractTypes.ObservationPackage, new ContractSchemaVersion(1, 0), Guid.NewGuid(), Project.Id.Value, Host.Clock.GetUtcNow()),
            new PackageProducer(PackageProducerKind.Ai, "Test model"),
            [.. request.Documents.Select(d => new PackageDocument(d.Alias, d.ContentSha256))],
            [Airflow("AHU-01", 5000, "D1", "D2"), Airflow("AHU-01", 5500, "D2", Paragraph("AHU-01")), Airflow("AHU-02", 3500, "D1", "D3")]);
        await Host.RunAsync<IObservationPackageService, ObservationImportOutcome>(s => s.ImportObservationPackageAsync(
            Project.Id, "answer.json", Encoding.UTF8.GetBytes(JsonSerializer.Serialize(package, ContractJson.Options)), CancellationToken.None));

        var values = await Host.RunAsync<IObservationPackageService, IReadOnlyList<InterpretationView>>(s => s.ListInterpretationsAsync(Project.Id, CancellationToken.None));
        foreach (var value in values.Where(v => v.Value is "5500 L/s" || v.NormalizedTag == "AHU-02"))
        {
            await Host.RunAsync<IReviewService, ReviewOutcome>(s => s.AcceptAsync(value.Id, null, CancellationToken.None));
        }
    }

    public async Task<Domain.Common.DocumentRevisionId> RegisterAndExtractAsync(string folder, string file)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory!.FullName, "Corefinity.Engineering.sln")))
        {
            directory = directory.Parent;
        }

        var document = await Host.RunAsync<IDocumentService, DocumentSummary>(
            s => s.RegisterAsync(new RegisterDocumentRequest(Project.Id, Path.Combine(directory.FullName, "samples", folder, file), null, null), CancellationToken.None));
        await Host.RunAsync<IExtractionService, ExtractionOutcome>(s => s.ExtractAsync(document.LatestRevision!.Id, CancellationToken.None));
        return document.LatestRevision!.Id;
    }

    public static ElementParameter Text(string name, string? value, bool builtIn = false) => new(name, ParameterStorage.Text, value, false, !builtIn, builtIn);

    public static ModelElement Element(string uniqueId, long id, string? mark, string? airflowText = null) =>
        new(uniqueId, id, "Mechanical Equipment", "M_AHU", "AHU Type 1", mark,
        [
            Text("CF_Airflow", airflowText),
            Text("Comments", null, builtIn: true),
            Text("Mark", mark, builtIn: true),
            new ElementParameter("Airflow", ParameterStorage.Number, "5000 L/s", true, false, true),
        ]);

    /// <summary>Writes a snapshot as the add-in would, answering the latest snapshot request.</summary>
    public string WriteSnapshot(Guid? projectId = null, int numberOfSaves = 3, string title = "Tower A - MEP", params ModelElement[] elements)
    {
        var snapshot = new ModelSnapshot(
            new ContractHeader(RevitContractTypes.ModelSnapshot, RevitContractTypes.Version, Guid.NewGuid(), projectId ?? Project.Id.Value, Host.Clock.GetUtcNow()),
            Guid.NewGuid(),
            new RevitHost("2026", "26.0.4.409", "2026.0", "0.1.0"),
            new RevitModelIdentity(ModelGuid, title, @"C:\Models\Tower A - MEP.rvt", false, Guid.NewGuid(), numberOfSaves),
            ["OST_MechanicalEquipment"],
            elements);
        Host.Clock.Advance(TimeSpan.FromSeconds(5));
        return RevitExchangeFolder.WriteAtomically(FromRevit, RevitExchangeFolder.FileName(snapshot.Header.ContractType, snapshot.Header.PackageId),
            JsonSerializer.Serialize(snapshot, ContractJson.Options));
    }

    public string WriteStandardSnapshot(string? ahu01Airflow = null, int numberOfSaves = 3) => WriteSnapshot(null, numberOfSaves, "Tower A - MEP",
        Element("uid-ahu-01", 1001, "AHU-01", ahu01Airflow),
        Element("uid-ahu-02", 1002, "ahu-02", "3500 L/s"),
        Element("uid-fcu", 1003, null));

    public Task<ExchangeOutcome> ReceiveAsync() =>
        Host.RunAsync<IRevitIntegrationService, ExchangeOutcome>(s => s.ReceiveAsync(Project.Id, CancellationToken.None));

    public async Task<RevitModelView> ModelAsync() =>
        Assert.Single(await Host.RunAsync<IRevitIntegrationService, IReadOnlyList<RevitModelView>>(s => s.ListModelsAsync(Project.Id, CancellationToken.None)));

    public async Task<IReadOnlyList<ModelElementView>> ElementsAsync() =>
        await Host.RunAsync<IRevitIntegrationService, IReadOnlyList<ModelElementView>>(async s => await s.ListElementsAsync((await ModelAsync()).Id, CancellationToken.None));

    public async Task<string> LinkSuggestedAsync()
    {
        var model = await ModelAsync();
        return await Host.RunAsync<IRevitIntegrationService, string>(s => s.LinkSuggestedAsync(model.Id, CancellationToken.None));
    }

    /// <summary>
    /// Plays the add-in for every operation package waiting in to-revit: checks the shared preconditions against the
    /// given live state, "applies" all or nothing, and writes the execution result the add-in would write.
    /// </summary>
    public IReadOnlyList<OperationPackage> ExecuteAsRevit(Func<ParameterOperation, ObservedTarget> observe, Func<ParameterOperation, string?>? readBack = null) =>
        RespondAsRevit(package =>
        {
            var checks = package.Operations.Select(o => (Operation: o, Observed: observe(o), Failure: OperationPreconditions.Check(o, observe(o)))).ToList();
            if (checks.Any(c => c.Failure is not null))
            {
                return (PackageOutcome.Rejected, "Simulated: preconditions failed.", [.. checks.Select(c => c.Failure is { } f
                    ? new OperationResult(c.Operation.OperationId, f.Outcome, c.Observed.Value, c.Observed.Value, f.Reason)
                    : new OperationResult(c.Operation.OperationId, OperationOutcome.NotAttempted, c.Observed.Value, c.Observed.Value, "Not attempted."))], package.TargetModel);
            }

            List<OperationResult> results = [.. checks.Select(c =>
            {
                var after = readBack is null ? c.Operation.NewValue : readBack(c.Operation);
                return after == c.Operation.NewValue
                    ? new OperationResult(c.Operation.OperationId, OperationOutcome.Completed, c.Observed.Value, after, "Applied and read back.")
                    : new OperationResult(c.Operation.OperationId, OperationOutcome.Failed, c.Observed.Value, after, $"Read back '{after}'.");
            })];
            var outcome = results.All(r => r.Outcome == OperationOutcome.Completed) ? PackageOutcome.Completed : PackageOutcome.PartiallyCompleted;
            return (outcome, $"Simulated: {outcome}.", results, package.TargetModel with { NumberOfSaves = (package.TargetModel.NumberOfSaves ?? 0) + 1 });
        });

    /// <summary>Answers every waiting operation package with the result <paramref name="respond"/> builds, as the add-in would write it.</summary>
    public IReadOnlyList<OperationPackage> RespondAsRevit(
        Func<OperationPackage, (PackageOutcome Outcome, string Message, IReadOnlyList<OperationResult> Results, RevitModelIdentity? Model)> respond)
    {
        var handled = new List<OperationPackage>();
        foreach (var file in Directory.GetFiles(ToRevit, "revit-operation-package-*.json"))
        {
            var package = JsonSerializer.Deserialize<OperationPackage>(File.ReadAllText(file), ContractJson.Options)!;
            var (outcome, message, results, model) = respond(package);
            var result = new ExecutionResult(
                new ContractHeader(RevitContractTypes.ExecutionResult, RevitContractTypes.Version, Guid.NewGuid(), package.Header.ProjectId, Host.Clock.GetUtcNow()),
                package.Header.PackageId,
                new RevitHost("2026", "26.0.4.409", "2026.0", "0.1.0"),
                model,
                outcome,
                message,
                results);
            RevitExchangeFolder.WriteAtomically(FromRevit, RevitExchangeFolder.FileName(result.Header.ContractType, result.Header.PackageId), JsonSerializer.Serialize(result, ContractJson.Options));
            Directory.CreateDirectory(Path.Combine(ToRevit, RevitExchangeFolder.Processed));
            File.Move(file, Path.Combine(ToRevit, RevitExchangeFolder.Processed, Path.GetFileName(file)));
            handled.Add(package);
        }

        return handled;
    }

    /// <summary>The live state of a well-behaved target holding <paramref name="value"/>.</summary>
    public static ObservedTarget Live(ParameterOperation operation, string? value) =>
        new(true, operation.ExpectedMark, true, 1, ParameterStorage.Text, false, false, value);
}
