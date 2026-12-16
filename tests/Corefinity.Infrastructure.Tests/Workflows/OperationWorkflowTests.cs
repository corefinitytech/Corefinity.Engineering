using Corefinity.Application.Common.Abstractions;
using Corefinity.Application.Operations;
using Corefinity.Contracts.Revit;
using Corefinity.Domain.Common;
using Corefinity.Domain.Operations;

using Microsoft.Extensions.DependencyInjection;

namespace Corefinity.Infrastructure.Tests.Workflows;

/// <summary>§15 steps 8–11: prepare, approve, execute (simulated add-in, real packages), verify and record.</summary>
public sealed class OperationWorkflowTests : IAsyncLifetime
{
    private TestHost _host = null!;
    private DemoScenario _demo = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await TestHost.StartAsync();
        _demo = await DemoScenario.CreateAsync(_host);
        _demo.WriteStandardSnapshot();
        await _demo.ReceiveAsync();
        await _demo.LinkSuggestedAsync();
    }

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private Task<T> Run<T>(Func<IOperationService, Task<T>> action) => _host.RunAsync(action);

    private Task<string> MapAirflowAsync() => Run(s => s.SetMappingAsync(_demo.Project.Id, "airflow", "CF_Airflow", CancellationToken.None));

    private Task<PlanOutcome> PrepareAsync() => Run(s => s.PrepareAsync(_demo.Project.Id, CancellationToken.None));

    private Task<IReadOnlyList<OperationView>> OperationsAsync() => Run(s => s.ListOperationsAsync(_demo.Project.Id, CancellationToken.None));

    private Task<string> ApproveAsync(OperationView operation) => Run(s => s.ApproveAsync(operation.Id, "Matches the specification.", CancellationToken.None));

    private Task<string> SendAsync() => Run(s => s.SendApprovedAsync(_demo.Project.Id, CancellationToken.None));

    private async Task<OperationView> PrepareAndApproveAsync()
    {
        await MapAirflowAsync();
        await PrepareAsync();
        var operation = Assert.Single(await OperationsAsync());
        await ApproveAsync(operation);
        return operation;
    }

    [Fact]
    public async Task Prepare_ProposesOnlyWhatDiffers_WithPreviousValueAndSource()
    {
        await MapAirflowAsync();

        var plan = await PrepareAsync();

        Assert.Equal(1, plan.Proposed);
        Assert.Contains(plan.Lines, l => l.StartsWith("AHU-02", StringComparison.Ordinal) && l.EndsWith("Already in the model.", StringComparison.Ordinal));
        var operation = Assert.Single(await OperationsAsync());
        Assert.Equal((OperationStatus.Validated, "AHU-01", "uid-ahu-01", "CF_Airflow", null, "5500 L/s"),
            (operation.Status, operation.EntityTag, operation.ElementUniqueId, operation.ParameterName, operation.ExpectedPreviousValue, operation.NewValue));
        Assert.Contains("mechanical-specification", operation.SupportingSources, StringComparison.Ordinal);
        Assert.Equal(0, (await PrepareAsync()).Proposed); // already open
    }

    [Fact]
    public async Task Prepare_RequiresAMapping_AndReportsUnusableParameters()
    {
        await Assert.ThrowsAsync<DomainException>(PrepareAsync);

        await Run(s => s.SetMappingAsync(_demo.Project.Id, "airflow", "Airflow", CancellationToken.None));
        var plan = await PrepareAsync();

        Assert.Equal(0, plan.Proposed);
        Assert.All(plan.Lines, l => Assert.Contains("not a writable text", l, StringComparison.Ordinal));
        await Assert.ThrowsAsync<DomainException>(() => Run(s => s.SetMappingAsync(_demo.Project.Id, "cooling", "Mark", CancellationToken.None)));
    }

    [Fact]
    public async Task ApprovedOperation_IsExecuted_ReadBack_AndCompleted()
    {
        await PrepareAndApproveAsync();

        Assert.Contains("Sent 1 operation(s)", await SendAsync(), StringComparison.Ordinal);
        var packageFile = Assert.Single(Directory.GetFiles(_demo.ToRevit, "*.json"));
        var validator = _host.Provider.GetRequiredService<IJsonSchemaValidator>();
        Assert.Empty(validator.Validate(RevitContractSchemas.Get(RevitContractTypes.OperationPackage), await File.ReadAllTextAsync(packageFile, TestContext.Current.CancellationToken), 10));
        Assert.Equal(OperationStatus.Executing, Assert.Single(await OperationsAsync()).Status);

        var package = Assert.Single(_demo.ExecuteAsRevit(o => DemoScenario.Live(o, null)));
        Assert.Equal(DemoScenario.ModelGuid, package.TargetModel.DocumentCreationGuid);
        var outcome = await _demo.ReceiveAsync();

        Assert.Contains("1 of 1 operation(s) completed and verified", Assert.Single(outcome.Lines), StringComparison.Ordinal);
        var done = Assert.Single(await OperationsAsync());
        Assert.Equal((OperationStatus.Completed, "5500 L/s"), (done.Status, done.ObservedAfter));
        var record = Assert.Single(await Run(s => s.ListExecutionsAsync(_demo.Project.Id, CancellationToken.None)));
        Assert.Equal((ExecutionOutcome.Completed, 1), (record.Outcome, record.OperationCount));
        var again = await PrepareAsync();
        Assert.Equal(0, again.Proposed); // Revit confirmed the value after the snapshot was taken
        Assert.Contains(again.Lines, l => l.Contains("Already applied", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ValueChangedInRevit_IsRejectedAsStale_AndNothingChanges()
    {
        await PrepareAndApproveAsync();
        await SendAsync();

        _demo.ExecuteAsRevit(o => DemoScenario.Live(o, "4800 L/s"));
        await _demo.ReceiveAsync();

        var operation = Assert.Single(await OperationsAsync());
        Assert.Equal(OperationStatus.Stale, operation.Status);
        Assert.Contains("model changed", operation.Message, StringComparison.Ordinal);
        Assert.Equal(ExecutionOutcome.Rejected, Assert.Single(await Run(s => s.ListExecutionsAsync(_demo.Project.Id, CancellationToken.None))).Outcome);
    }

    [Fact]
    public async Task WrongElementIdentity_IsBlocked()
    {
        await PrepareAndApproveAsync();
        await SendAsync();

        _demo.ExecuteAsRevit(o => DemoScenario.Live(o, null) with { Mark = "AHU-09" });
        await _demo.ReceiveAsync();

        Assert.Equal(OperationStatus.Blocked, Assert.Single(await OperationsAsync()).Status);
    }

    [Fact]
    public async Task NewerSnapshotWithAnotherValue_MakesTheApprovedOperationStale_BeforeSending()
    {
        await PrepareAndApproveAsync();
        _demo.WriteStandardSnapshot(ahu01Airflow: "4800 L/s");
        await _demo.ReceiveAsync();

        var line = await SendAsync();

        Assert.Contains("not sent", line, StringComparison.Ordinal);
        Assert.Equal(OperationStatus.Stale, Assert.Single(await OperationsAsync()).Status);
        Assert.False(Directory.Exists(_demo.ToRevit) && Directory.GetFiles(_demo.ToRevit, "revit-operation-package-*.json").Length > 0);
    }

    [Fact]
    public async Task ReadBackDifferent_IsPartiallyCompleted_NotSuccess()
    {
        await PrepareAndApproveAsync();
        await SendAsync();

        _demo.ExecuteAsRevit(o => DemoScenario.Live(o, null), readBack: _ => "5500");
        await _demo.ReceiveAsync();

        var operation = Assert.Single(await OperationsAsync());
        Assert.Equal(OperationStatus.Failed, operation.Status);
        Assert.Equal(ExecutionOutcome.PartiallyCompleted, Assert.Single(await Run(s => s.ListExecutionsAsync(_demo.Project.Id, CancellationToken.None))).Outcome);
    }

    [Fact]
    public async Task OnlyApprovedOperationsAreSent_AndRejectedOnesNever()
    {
        await MapAirflowAsync();
        await PrepareAsync();
        var operation = Assert.Single(await OperationsAsync());

        Assert.Equal("No approved operations to send.", await SendAsync());
        await Run(s => s.RejectAsync(operation.Id, "Not this revision.", CancellationToken.None));

        Assert.Equal("No approved operations to send.", await SendAsync());
        await Assert.ThrowsAsync<DomainException>(() => ApproveAsync(operation));
        Assert.Equal(OperationStatus.Rejected, Assert.Single(await OperationsAsync()).Status);
    }

    [Fact]
    public async Task ResultForAnUnknownPackage_IsRejected_AndDuplicatesIgnored()
    {
        await PrepareAndApproveAsync();
        await SendAsync();
        _demo.ExecuteAsRevit(o => DemoScenario.Live(o, null));
        var file = Assert.Single(Directory.GetFiles(_demo.FromRevit, "*.json"));
        var copy = Path.Combine(Path.GetDirectoryName(file)!, "copy-" + Path.GetFileName(file));
        File.Copy(file, copy);

        var outcome = await _demo.ReceiveAsync();

        Assert.Equal(2, outcome.Lines.Count);
        Assert.Contains(outcome.Lines, l => l.Contains("already imported", StringComparison.Ordinal));
        Assert.Single(await Run(s => s.ListExecutionsAsync(_demo.Project.Id, CancellationToken.None)));
    }

    [Fact]
    public async Task OperationWithoutResult_CanBeSetAsideForReview()
    {
        var operation = await PrepareAndApproveAsync();
        await SendAsync();

        await Run(s => s.SetAsideAsync(operation.Id, "Revit was closed before processing.", CancellationToken.None));

        Assert.Equal(OperationStatus.RequiresReview, Assert.Single(await OperationsAsync()).Status);
        _demo.ExecuteAsRevit(o => DemoScenario.Live(o, null));
        await _demo.ReceiveAsync(); // a late result is recorded but does not reopen the operation
        Assert.Equal(OperationStatus.RequiresReview, Assert.Single(await OperationsAsync()).Status);
    }

    [Fact]
    public async Task RevitTransactionFailure_IsRecordedAsFailed_AndNothingCompletes()
    {
        await PrepareAndApproveAsync();
        await SendAsync();

        const string message = "The transaction ended as RolledBack; the model was not changed.";
        _demo.RespondAsRevit(p => (PackageOutcome.Failed, message,
            [.. p.Operations.Select(o => new OperationResult(o.OperationId, OperationOutcome.Failed, null, null, message))], p.TargetModel));
        await _demo.ReceiveAsync();

        var operation = Assert.Single(await OperationsAsync());
        Assert.Equal((OperationStatus.Failed, message), (operation.Status, operation.Message));
        var record = Assert.Single(await Run(s => s.ListExecutionsAsync(_demo.Project.Id, CancellationToken.None)));
        Assert.Equal(ExecutionOutcome.Failed, record.Outcome);
    }

    [Fact]
    public async Task ModelNotOpenInRevit_IsBlocked_AndCanBePreparedAgain()
    {
        await PrepareAndApproveAsync();
        await SendAsync();

        _demo.RespondAsRevit(p => (PackageOutcome.Rejected, "The target model is not open in this Revit session; nothing was changed.",
            [.. p.Operations.Select(o => new OperationResult(o.OperationId, OperationOutcome.Blocked, null, null, "Not open."))], null));
        await _demo.ReceiveAsync();

        Assert.Equal(OperationStatus.Blocked, Assert.Single(await OperationsAsync()).Status);
        Assert.Equal(1, (await PrepareAsync()).Proposed); // a closed operation does not prevent a fresh proposal
    }

    [Fact]
    public async Task MalformedOrForeignResults_AreRejected_AndTheOperationStaysExecuting()
    {
        await PrepareAndApproveAsync();
        await SendAsync();
        Directory.CreateDirectory(_demo.FromRevit);
        await File.WriteAllTextAsync(Path.Combine(_demo.FromRevit, "revit-execution-result-bad.json"),
            """{"header":{"contractType":"corefinity.revit-execution-result","schemaVersion":"1.0"}}""", TestContext.Current.CancellationToken);
        _demo.RespondAsRevit(p => (PackageOutcome.Completed, "ok", [new OperationResult(Guid.NewGuid(), OperationOutcome.Completed, null, "5500 L/s", "ok")], p.TargetModel));

        var outcome = await _demo.ReceiveAsync();

        Assert.Equal(2, outcome.Lines.Count(l => l.Contains("rejected", StringComparison.Ordinal)));
        Assert.Equal(OperationStatus.Executing, Assert.Single(await OperationsAsync()).Status);
        Assert.Empty(await Run(s => s.ListExecutionsAsync(_demo.Project.Id, CancellationToken.None)));
        Assert.Equal(2, Directory.GetFiles(Path.Combine(_demo.FromRevit, "rejected")).Length);
    }

    [Fact]
    public async Task ElementDeletedInANewerSnapshot_MakesTheOperationStale_BeforeSending()
    {
        await PrepareAndApproveAsync();
        _demo.WriteSnapshot(elements: [DemoScenario.Element("uid-ahu-02", 1002, "ahu-02", "3500 L/s")]);
        await _demo.ReceiveAsync();

        Assert.Contains("missing", await SendAsync(), StringComparison.Ordinal);
        Assert.Equal(OperationStatus.Stale, Assert.Single(await OperationsAsync()).Status);
    }

    [Fact]
    public async Task InvalidMappings_AreRefused()
    {
        await MapAirflowAsync();

        await Assert.ThrowsAsync<DomainException>(MapAirflowAsync);
        await Assert.ThrowsAsync<DomainException>(() => Run(s => s.SetMappingAsync(_demo.Project.Id, "Not A Key!", "CF_X", CancellationToken.None)));
        await Assert.ThrowsAsync<DomainException>(() => Run(s => s.SetMappingAsync(_demo.Project.Id, "cooling-capacity", "  ", CancellationToken.None)));
    }
}
