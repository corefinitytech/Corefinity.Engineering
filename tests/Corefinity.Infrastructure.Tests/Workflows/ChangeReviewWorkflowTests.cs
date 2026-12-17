using System.Text;

using Corefinity.Application.Common.Abstractions;
using Corefinity.Application.EngineeringData;
using Corefinity.Application.Operations;
using Corefinity.Domain.Common;
using Corefinity.Domain.Conflicts;
using Corefinity.SampleGenerator;

namespace Corefinity.Infrastructure.Tests.Workflows;

/// <summary>The "Review changes" screen (D-029): approve, deny, mark, and a typed final value, on the demo dataset.</summary>
public sealed class ChangeReviewWorkflowTests : IAsyncLifetime
{
    private TestHost _host = null!;
    private DemoScenario _demo = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await TestHost.StartAsync();
        _demo = await DemoScenario.CreateAsync(_host, confirmValues: false);
        var schedule = await _demo.RegisterAndExtractAsync("schedules", "equipment-schedule.csv");
        var specification = await _demo.RegisterAndExtractAsync("specifications", "mechanical-specification.docx");
        var export = await _host.RunAsync<IObservationPackageService, ExtractionRequestExport>(
            s => s.ExportExtractionRequestAsync(_demo.Project.Id, [schedule, specification], CancellationToken.None));
        var template = File.ReadAllText(Path.Combine(Repository(), "samples", "ai-responses", "demo-observation-package.template.json"));
        var answer = DemoAnswer.Bind(export.Json, template, _host.Clock.GetUtcNow());
        await _host.RunAsync<IObservationPackageService, ObservationImportOutcome>(
            s => s.ImportObservationPackageAsync(_demo.Project.Id, "demo-answer.json", Encoding.UTF8.GetBytes(answer), CancellationToken.None));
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

    private Task<T> Changes<T>(Func<IChangeReviewService, Task<T>> action) => _host.RunAsync(action);

    private Task<IReadOnlyList<ChangeView>> ListAsync() => Changes(s => s.ListChangesAsync(_demo.Project.Id, CancellationToken.None));

    private async Task<string?> ConfirmedAsync(string tag, string key)
    {
        var entities = await _host.RunAsync<IReviewService, IReadOnlyList<EngineeringEntityView>>(s => s.ListEntitiesAsync(_demo.Project.Id, CancellationToken.None));
        return entities.SingleOrDefault(e => e.Tag == tag)?.Attributes.SingleOrDefault(a => a.Key == key)?.Value;
    }

    private async Task<IReadOnlyList<string>> TrailAsync() =>
        [.. (await _host.RunAsync<IAuditLog, IReadOnlyList<Domain.Audit.AuditEvent>>(a => a.ListAsync(_demo.Project.Id, 500, CancellationToken.None))).Select(e => e.EventType)];

    [Fact]
    public async Task ListsEveryPendingChange_ConflictsFirst_WithEachValueAndItsSources()
    {
        var changes = await ListAsync();

        var airflow = changes[0];
        Assert.Equal(("AHU-01", "airflow", true), (airflow.Tag, airflow.AttributeKey, airflow.IsConflict));
        Assert.Null(airflow.CurrentValue);
        Assert.Equal(["5000 L/s", "5500 L/s"], airflow.Candidates.Select(c => c.Value).Order(StringComparer.Ordinal));
        Assert.All(airflow.Candidates, c => Assert.NotEmpty(c.Sources));
        Assert.Contains(airflow.Candidates, c => c.SourcesText.Contains("equipment-schedule", StringComparison.Ordinal));
        Assert.Contains(airflow.Candidates, c => c.SourcesText.Contains("mechanical-specification", StringComparison.Ordinal));
        Assert.Single(changes, c => c.IsConflict);
        Assert.All(changes.Skip(1), c => Assert.Single(c.Candidates));
    }

    [Fact]
    public async Task ApprovingAValueADocumentStates_ConfirmsItWithItsSources_AndResolvesTheConflict()
    {
        var outcome = await Changes(s => s.ApproveAsync(_demo.Project.Id, "AHU-01", "airflow", "5000 L/s", null, CancellationToken.None));

        Assert.StartsWith("Confirmed AHU-01 airflow = 5000 L/s", outcome.Summary, StringComparison.Ordinal);
        Assert.Equal("5000 L/s", await ConfirmedAsync("AHU-01", "airflow"));
        Assert.DoesNotContain(await ListAsync(), c => c.Tag == "AHU-01" && c.AttributeKey == "airflow");
        var conflict = Assert.Single(await _host.RunAsync<IReviewService, IReadOnlyList<ConflictView>>(s => s.ListConflictsAsync(_demo.Project.Id, CancellationToken.None)));
        Assert.Equal(ConflictResolution.ValueConfirmed, conflict.Resolution);
    }

    [Fact]
    public async Task ATypedFinalValue_NeedsAReason_IsRecordedAsTheEngineers_AndKeepsTheCompetingValues()
    {
        var refused = await Assert.ThrowsAsync<DomainException>(
            () => Changes(s => s.ApproveAsync(_demo.Project.Id, "AHU-01", "airflow", "5200 L/s", null, CancellationToken.None)));
        Assert.Contains("Give a reason", refused.Message, StringComparison.Ordinal);

        var outcome = await Changes(s => s.ApproveAsync(_demo.Project.Id, "AHU-01", "airflow", "5200 L/s", "Designer email 2026-12-17: rebalanced.", CancellationToken.None));

        Assert.Contains("typed by", outcome.Summary, StringComparison.Ordinal);
        Assert.Equal("5200 L/s", await ConfirmedAsync("AHU-01", "airflow"));
        var conflict = Assert.Single(await _host.RunAsync<IReviewService, IReadOnlyList<ConflictView>>(s => s.ListConflictsAsync(_demo.Project.Id, CancellationToken.None)));
        Assert.Equal((ConflictResolution.EngineerValue, "Designer email 2026-12-17: rebalanced."), (conflict.Resolution, conflict.Note));
        Assert.All(conflict.Values, v => Assert.Equal(Domain.Observations.InterpretationStatus.Superseded, v.Status));
        Assert.Contains("review.final-value-set", await TrailAsync());
    }

    [Fact]
    public async Task ATypedFinalValue_ReachesOperations_LabelledWithWhoTypedItAndWhy()
    {
        await Changes(s => s.ApproveAsync(_demo.Project.Id, "AHU-01", "airflow", "5200 L/s", "Designer email.", CancellationToken.None));
        await _host.RunAsync<IOperationService, string>(s => s.SetMappingAsync(_demo.Project.Id, "airflow", "CF_Airflow", CancellationToken.None));
        _demo.WriteStandardSnapshot();
        await _demo.ReceiveAsync();
        await _demo.LinkSuggestedAsync();

        await _host.RunAsync<IOperationService, PlanOutcome>(s => s.PrepareAsync(_demo.Project.Id, CancellationToken.None));

        var operation = Assert.Single(await _host.RunAsync<IOperationService, IReadOnlyList<OperationView>>(s => s.ListOperationsAsync(_demo.Project.Id, CancellationToken.None)));
        Assert.Equal("5200 L/s", operation.NewValue);
        Assert.Contains("typed by", operation.SupportingSources, StringComparison.Ordinal);
        Assert.Contains("Designer email.", operation.SupportingSources, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Denying_RejectsEveryProposedValue_ClosesTheConflict_AndKeepsTheCurrentValue()
    {
        var outcome = await Changes(s => s.DenyAsync(_demo.Project.Id, "AHU-01", "airflow", "Wait for the revised schedule.", CancellationToken.None));

        Assert.Contains("current value is kept", outcome.Summary, StringComparison.Ordinal);
        Assert.Null(await ConfirmedAsync("AHU-01", "airflow"));
        Assert.DoesNotContain(await ListAsync(), c => c.Tag == "AHU-01" && c.AttributeKey == "airflow");
        var conflict = Assert.Single(await _host.RunAsync<IReviewService, IReadOnlyList<ConflictView>>(s => s.ListConflictsAsync(_demo.Project.Id, CancellationToken.None)));
        Assert.Equal(ConflictResolution.Denied, conflict.Resolution);
        await Assert.ThrowsAsync<DomainException>(() => Changes(s => s.DenyAsync(_demo.Project.Id, "AHU-01", "airflow", null, CancellationToken.None)));
    }

    [Fact]
    public async Task Marking_FlagsTheChangeWithoutChangingIt_AndApprovingClearsTheMark()
    {
        await Changes(s => s.SetMarkAsync(_demo.Project.Id, "AHU-02", "airflow", true, "Check with the designer", CancellationToken.None));

        var marked = Assert.Single(await ListAsync(), c => c.IsMarked);
        Assert.Equal(("AHU-02", "Check with the designer"), (marked.Tag, marked.MarkNote));
        Assert.Null(await ConfirmedAsync("AHU-02", "airflow"));
        Assert.Equal("AHU-02 airflow is already marked.", (await Changes(s => s.SetMarkAsync(_demo.Project.Id, "AHU-02", "airflow", true, null, CancellationToken.None))).Summary);

        await Changes(s => s.ApproveAsync(_demo.Project.Id, "AHU-02", "airflow", marked.SuggestedFinalValue, null, CancellationToken.None));

        Assert.DoesNotContain(await ListAsync(), c => c.IsMarked);
        Assert.Contains("review.change-marked", await TrailAsync());
    }

    [Fact]
    public async Task Unmarking_RemovesTheMark()
    {
        await Changes(s => s.SetMarkAsync(_demo.Project.Id, "AHU-02", "airflow", true, null, CancellationToken.None));
        await Changes(s => s.SetMarkAsync(_demo.Project.Id, "AHU-02", "airflow", false, null, CancellationToken.None));

        Assert.DoesNotContain(await ListAsync(), c => c.IsMarked);
        Assert.Contains("review.change-unmarked", await TrailAsync());
    }
}
