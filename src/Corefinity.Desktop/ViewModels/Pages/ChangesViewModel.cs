using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Corefinity.Application.EngineeringData;
using Corefinity.Application.Integrations;
using Corefinity.Desktop.Services;

namespace Corefinity.Desktop.ViewModels.Pages;

/// <summary>
/// Review changes (D-029): one card per pending change, current → proposed, with Approve, Deny and Mark. Competing
/// values are listed with their sources, and the engineer picks or types the final value before approving.
/// </summary>
public sealed partial class ChangesViewModel(UseCaseRunner runner, ProjectContext projectContext, IDialogService dialogs) : PageViewModel(runner)
{
    public override string Title => "Review Changes";

    public override bool RequiresProject => true;

    public ProjectContext ProjectContext { get; } = projectContext;

    public ObservableCollection<ChangeRowViewModel> Changes { get; } = [];

    [ObservableProperty]
    private string _summary = string.Empty;

    [ObservableProperty]
    private bool _showMarkedOnly;

    private IReadOnlyList<ChangeView> _all = [];

    public override Task OnNavigatedToAsync() => ExecuteAsync(ReloadAsync);

    partial void OnShowMarkedOnlyChanged(bool value) => Fill();

    [RelayCommand]
    private Task ApproveAsync(ChangeRowViewModel? row) => ExecuteAsync(async () =>
    {
        if (row is null || ProjectContext.Current is not { } project)
        {
            return;
        }

        var change = row.Change;
        var final = row.FinalValue?.Trim() ?? string.Empty;
        var stated = change.Candidates.FirstOrDefault(c => string.Equals(c.Value, final, StringComparison.Ordinal));
        var basis = stated is not null
            ? $"Source:{Environment.NewLine}{stated.SourcesText}"
            : $"No document states this value. Your reason is recorded with it:{Environment.NewLine}{row.Reason}";
        if (!dialogs.Confirm("Approve change",
            $"Change {change.Tag} {change.AttributeKey}{Environment.NewLine}{Environment.NewLine}" +
            $"from: {change.CurrentValue ?? "(none)"}{Environment.NewLine}to:     {final}{Environment.NewLine}{Environment.NewLine}{basis}"))
        {
            return;
        }

        var outcome = await Runner.RunAsync<IChangeReviewService, ReviewOutcome>(
            (s, ct) => s.ApproveAsync(project.Id, change.Tag, change.AttributeKey, final, row.Reason, ct)).ConfigureAwait(true);
        await ReloadAsync().ConfigureAwait(true);
        StatusMessage = outcome.Summary;
    });

    [RelayCommand]
    private Task DenyAsync(ChangeRowViewModel? row) => ExecuteAsync(async () =>
    {
        if (row is null || ProjectContext.Current is not { } project)
        {
            return;
        }

        var change = row.Change;
        if (!dialogs.Confirm("Deny change",
            $"Deny the change to {change.Tag} {change.AttributeKey}?{Environment.NewLine}{Environment.NewLine}" +
            $"Every proposed value is rejected (kept for history) and the current value stays: {change.CurrentValue ?? "(none)"}."))
        {
            return;
        }

        var outcome = await Runner.RunAsync<IChangeReviewService, ReviewOutcome>(
            (s, ct) => s.DenyAsync(project.Id, change.Tag, change.AttributeKey, row.Reason, ct)).ConfigureAwait(true);
        await ReloadAsync().ConfigureAwait(true);
        StatusMessage = outcome.Summary;
    });

    [RelayCommand]
    private Task ToggleMarkAsync(ChangeRowViewModel? row) => ExecuteAsync(async () =>
    {
        if (row is null || ProjectContext.Current is not { } project)
        {
            return;
        }

        var change = row.Change;
        var marking = !change.IsMarked;
        var outcome = await Runner.RunAsync<IChangeReviewService, ReviewOutcome>(
            (s, ct) => s.SetMarkAsync(project.Id, change.Tag, change.AttributeKey, marking, row.Reason, ct)).ConfigureAwait(true);
        var shown = marking ? " " + await ShowAsync(project.Id, change).ConfigureAwait(true) : string.Empty;
        await ReloadAsync().ConfigureAwait(true);
        StatusMessage = outcome.Summary + shown;
    });

    /// <summary>Selects and zooms to the change's element in Revit (owner's request: Mark takes you to the component).</summary>
    [RelayCommand]
    private Task ShowInRevitAsync(ChangeRowViewModel? row) => ExecuteAsync(async () =>
    {
        if (row is null || ProjectContext.Current is not { } project)
        {
            return;
        }

        StatusMessage = await ShowAsync(project.Id, row.Change).ConfigureAwait(true);
    });

    private Task<string> ShowAsync(Corefinity.Domain.Common.ProjectId projectId, ChangeView change) =>
        Runner.RunAsync<IRevitIntegrationService, string>(
            (s, ct) => s.ShowInRevitAsync(projectId, change.Tag, $"{change.Tag} {change.AttributeKey}", ct));

    private async Task ReloadAsync()
    {
        if (ProjectContext.Current is not { } project)
        {
            _all = [];
            Fill();
            return;
        }

        _all = await Runner.RunAsync<IChangeReviewService, IReadOnlyList<ChangeView>>((s, ct) => s.ListChangesAsync(project.Id, ct)).ConfigureAwait(true);
        Fill();
    }

    private void Fill()
    {
        // Keep what the engineer typed in rows that are still pending.
        var typed = Changes.ToDictionary(r => (r.Change.Tag, r.Change.AttributeKey), r => (r.FinalValue, r.Reason));
        Changes.Clear();
        foreach (var change in _all.Where(c => !ShowMarkedOnly || c.IsMarked))
        {
            var row = new ChangeRowViewModel(change);
            if (typed.TryGetValue((change.Tag, change.AttributeKey), out var kept))
            {
                row.FinalValue = kept.FinalValue;
                row.Reason = kept.Reason;
            }

            Changes.Add(row);
        }

        Summary = _all.Count == 0
            ? "No pending changes. Changes appear here after an observation package is imported."
            : $"{_all.Count} pending change(s): {_all.Count(c => c.IsConflict)} with conflicting values, {_all.Count(c => c.IsMarked)} marked.";
    }
}

/// <summary>One change card. Holds what the engineer types before approving.</summary>
public sealed partial class ChangeRowViewModel : ObservableObject
{
    public ChangeRowViewModel(ChangeView change)
    {
        Change = change;
        _finalValue = change.SuggestedFinalValue;
    }

    public ChangeView Change { get; }

    /// <summary>The value Approve writes. Starts as the (first) proposed value; can be picked from a candidate or typed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTypedValue))]
    private string? _finalValue;

    /// <summary>Reason or comment. Required when the final value is not one a document states.</summary>
    [ObservableProperty]
    private string? _reason;

    public bool IsTypedValue => !Change.Candidates.Any(c => string.Equals(c.Value, FinalValue?.Trim(), StringComparison.Ordinal));

    public string MarkButtonText => Change.IsMarked ? "Unmark" : "Mark";

    [RelayCommand]
    private void UseCandidate(ChangeCandidate? candidate)
    {
        if (candidate is not null)
        {
            FinalValue = candidate.Value;
        }
    }
}
