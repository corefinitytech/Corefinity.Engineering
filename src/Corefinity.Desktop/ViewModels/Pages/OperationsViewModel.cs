using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Corefinity.Application.Integrations;
using Corefinity.Application.Operations;
using Corefinity.Desktop.Services;

namespace Corefinity.Desktop.ViewModels.Pages;

/// <summary>
/// §15 steps 8–11: map attributes to Revit text parameters, prepare operations, approve each one explicitly, send them
/// to Revit and record what Revit reports back.
/// </summary>
public sealed partial class OperationsViewModel(UseCaseRunner runner, ProjectContext projectContext, IDialogService dialogs) : PageViewModel(runner)
{
    public override string Title => "Model Operations";

    public override bool RequiresProject => true;

    public ProjectContext ProjectContext { get; } = projectContext;

    public ObservableCollection<ParameterMappingView> Mappings { get; } = [];

    public ObservableCollection<OperationView> Operations { get; } = [];

    public ObservableCollection<ExecutionRecordView> Executions { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddMappingCommand))]
    private string? _newAttributeKey;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddMappingCommand))]
    private string? _newParameterName;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveMappingCommand))]
    private ParameterMappingView? _selectedMapping;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApproveCommand), nameof(RejectCommand), nameof(SetAsideCommand))]
    private OperationView? _selectedOperation;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SetAsideCommand))]
    private string? _comment;

    public override Task OnNavigatedToAsync() => ExecuteAsync(ReloadAsync);

    [RelayCommand(CanExecute = nameof(CanAddMapping))]
    private Task AddMappingAsync() => ExecuteAsync(async () =>
    {
        var project = ProjectContext.Current!;
        var line = await Runner.RunAsync<IOperationService, string>((s, ct) => s.SetMappingAsync(project.Id, NewAttributeKey!, NewParameterName!, ct)).ConfigureAwait(true);
        NewAttributeKey = NewParameterName = null;
        await ReloadAsync().ConfigureAwait(true);
        StatusMessage = line;
    });

    private bool CanAddMapping() => ProjectContext.Current is not null && !string.IsNullOrWhiteSpace(NewAttributeKey) && !string.IsNullOrWhiteSpace(NewParameterName);

    [RelayCommand(CanExecute = nameof(CanRemoveMapping))]
    private Task RemoveMappingAsync() => ExecuteAsync(async () =>
    {
        var mapping = SelectedMapping!;
        var line = await Runner.RunAsync<IOperationService, string>((s, ct) => s.RemoveMappingAsync(mapping.Id, ct)).ConfigureAwait(true);
        await ReloadAsync().ConfigureAwait(true);
        StatusMessage = line;
    });

    private bool CanRemoveMapping() => SelectedMapping is not null;

    [RelayCommand]
    private Task PrepareAsync() => ExecuteAsync(async () =>
    {
        var project = ProjectContext.Current!;
        var outcome = await Runner.RunAsync<IOperationService, PlanOutcome>((s, ct) => s.PrepareAsync(project.Id, ct)).ConfigureAwait(true);
        await ReloadAsync().ConfigureAwait(true);
        StatusMessage = outcome.Summary;
    });

    [RelayCommand(CanExecute = nameof(CanApprove))]
    private Task ApproveAsync() => ExecuteAsync(async () =>
    {
        var operation = SelectedOperation!;
        var nl = Environment.NewLine;
        if (!dialogs.Confirm("Approve model change",
            $"Target: {operation.Target}{nl}Element UniqueId: {operation.ElementUniqueId}{nl}{nl}" +
            $"Previous value: '{operation.ExpectedPreviousValue ?? string.Empty}'{nl}New value: '{operation.NewValue}'{nl}{nl}" +
            $"Supporting source: {operation.SupportingSources}{nl}{nl}" +
            "Approve this exact change? It is applied only if Revit still holds the previous value when it runs."))
        {
            return;
        }

        var line = await Runner.RunAsync<IOperationService, string>((s, ct) => s.ApproveAsync(operation.Id, Comment, ct)).ConfigureAwait(true);
        Comment = null;
        await ReloadAsync().ConfigureAwait(true);
        StatusMessage = line;
    });

    private bool CanApprove() => SelectedOperation?.CanApprove == true;

    [RelayCommand(CanExecute = nameof(CanReject))]
    private Task RejectAsync() => ExecuteAsync(async () =>
    {
        var operation = SelectedOperation!;
        var line = await Runner.RunAsync<IOperationService, string>((s, ct) => s.RejectAsync(operation.Id, Comment, ct)).ConfigureAwait(true);
        Comment = null;
        await ReloadAsync().ConfigureAwait(true);
        StatusMessage = line;
    });

    private bool CanReject() => SelectedOperation?.CanReject == true;

    [RelayCommand(CanExecute = nameof(CanSetAside))]
    private Task SetAsideAsync() => ExecuteAsync(async () =>
    {
        var operation = SelectedOperation!;
        var line = await Runner.RunAsync<IOperationService, string>((s, ct) => s.SetAsideAsync(operation.Id, Comment!, ct)).ConfigureAwait(true);
        Comment = null;
        await ReloadAsync().ConfigureAwait(true);
        StatusMessage = line;
    });

    private bool CanSetAside() => SelectedOperation?.CanSetAside == true && !string.IsNullOrWhiteSpace(Comment);

    [RelayCommand]
    private Task SendAsync() => ExecuteAsync(async () =>
    {
        var project = ProjectContext.Current!;
        var line = await Runner.RunAsync<IOperationService, string>((s, ct) => s.SendApprovedAsync(project.Id, ct)).ConfigureAwait(true);
        await ReloadAsync().ConfigureAwait(true);
        StatusMessage = line;
    });

    [RelayCommand]
    private Task ReceiveAsync() => ExecuteAsync(async () =>
    {
        var project = ProjectContext.Current!;
        var outcome = await Runner.RunAsync<IRevitIntegrationService, ExchangeOutcome>((s, ct) => s.ReceiveAsync(project.Id, ct)).ConfigureAwait(true);
        await ReloadAsync().ConfigureAwait(true);
        StatusMessage = outcome.Summary;
    });

    private async Task ReloadAsync()
    {
        var selectedId = SelectedOperation?.Id;
        Mappings.Clear();
        Operations.Clear();
        Executions.Clear();
        if (ProjectContext.Current is not { } project)
        {
            return;
        }

        foreach (var mapping in await Runner.RunAsync<IOperationService, IReadOnlyList<ParameterMappingView>>((s, ct) => s.ListMappingsAsync(project.Id, ct)).ConfigureAwait(true))
        {
            Mappings.Add(mapping);
        }

        foreach (var operation in await Runner.RunAsync<IOperationService, IReadOnlyList<OperationView>>((s, ct) => s.ListOperationsAsync(project.Id, ct)).ConfigureAwait(true))
        {
            Operations.Add(operation);
        }

        foreach (var execution in await Runner.RunAsync<IOperationService, IReadOnlyList<ExecutionRecordView>>((s, ct) => s.ListExecutionsAsync(project.Id, ct)).ConfigureAwait(true))
        {
            Executions.Add(execution);
        }

        SelectedOperation = Operations.FirstOrDefault(o => o.Id == selectedId);
    }
}
