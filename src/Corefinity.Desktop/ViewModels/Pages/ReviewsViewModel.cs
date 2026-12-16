using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Corefinity.Application.EngineeringData;
using Corefinity.Desktop.Services;
using Corefinity.Domain.Conflicts;
using Corefinity.Domain.Observations;

namespace Corefinity.Desktop.ViewModels.Pages;

/// <summary>
/// Conflicts and reviews (master specification §15, steps 5–6): see competing values with their sources, then
/// confirm one, reject one, or leave the issue unresolved with a note.
/// </summary>
public sealed partial class ReviewsViewModel(UseCaseRunner runner, ProjectContext projectContext, IDialogService dialogs) : PageViewModel(runner)
{
    public override string Title => "Conflicts and Reviews";

    public override bool RequiresProject => true;

    public ProjectContext ProjectContext { get; } = projectContext;

    public ObservableCollection<ConflictView> Conflicts { get; } = [];

    /// <summary>Gaps to look into (for the demo data: FCU-03 has no cooling capacity). Shown, never filled in.</summary>
    public ObservableCollection<MissingInformationView> MissingInformation { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddNoteCommand))]
    private ConflictView? _selectedConflict;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AcceptCommand), nameof(RejectCommand))]
    private InterpretationView? _selectedValue;

    /// <summary>Reason recorded with the next review action. Required to leave a conflict unresolved.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddNoteCommand))]
    private string? _comment;

    [ObservableProperty]
    private int _openCount;

    public override Task OnNavigatedToAsync() => ExecuteAsync(() => ReloadAsync(SelectedConflict?.Id));

    partial void OnSelectedConflictChanged(ConflictView? value) => SelectedValue = null;

    [RelayCommand(CanExecute = nameof(CanReview))]
    private Task AcceptAsync() => ExecuteAsync(async () =>
    {
        var value = SelectedValue!;
        if (!dialogs.Confirm("Confirm value",
            $"Confirm {value.EntityTag} {value.AttributeKey} = {value.Value}?{Environment.NewLine}{Environment.NewLine}" +
            $"Source: {string.Join(Environment.NewLine, value.Sources)}{Environment.NewLine}{Environment.NewLine}" +
            "This sets the engineering data value. Other values for this attribute are marked superseded (kept for history)."))
        {
            return;
        }

        var outcome = await Runner.RunAsync<IReviewService, ReviewOutcome>((s, ct) => s.AcceptAsync(value.Id, Comment, ct)).ConfigureAwait(true);
        Comment = null;
        await ReloadAsync(SelectedConflict?.Id).ConfigureAwait(true);
        StatusMessage = outcome.Summary;
    });

    [RelayCommand(CanExecute = nameof(CanReview))]
    private Task RejectAsync() => ExecuteAsync(async () =>
    {
        var value = SelectedValue!;
        var outcome = await Runner.RunAsync<IReviewService, ReviewOutcome>((s, ct) => s.RejectAsync(value.Id, Comment, ct)).ConfigureAwait(true);
        Comment = null;
        await ReloadAsync(SelectedConflict?.Id).ConfigureAwait(true);
        StatusMessage = outcome.Summary;
    });

    private bool CanReview() => SelectedValue is { Status: InterpretationStatus.Proposed };

    [RelayCommand(CanExecute = nameof(CanAddNote))]
    private Task AddNoteAsync() => ExecuteAsync(async () =>
    {
        var conflict = SelectedConflict!;
        var outcome = await Runner.RunAsync<IReviewService, ReviewOutcome>((s, ct) => s.AddConflictNoteAsync(conflict.Id, Comment!, ct)).ConfigureAwait(true);
        Comment = null;
        await ReloadAsync(conflict.Id).ConfigureAwait(true);
        StatusMessage = outcome.Summary;
    });

    private bool CanAddNote() => SelectedConflict is { Status: ConflictStatus.Open } && !string.IsNullOrWhiteSpace(Comment);

    private async Task ReloadAsync(Domain.Common.ConflictId? selectedId)
    {
        Conflicts.Clear();
        MissingInformation.Clear();
        if (ProjectContext.Current is not { } project)
        {
            return;
        }

        foreach (var item in await Runner.RunAsync<IReviewService, IReadOnlyList<MissingInformationView>>((s, ct) => s.ListMissingInformationAsync(project.Id, ct)).ConfigureAwait(true))
        {
            MissingInformation.Add(item);
        }

        foreach (var conflict in await Runner.RunAsync<IReviewService, IReadOnlyList<ConflictView>>((s, ct) => s.ListConflictsAsync(project.Id, ct)).ConfigureAwait(true))
        {
            Conflicts.Add(conflict);
        }

        OpenCount = Conflicts.Count(c => c.Status == ConflictStatus.Open);
        SelectedConflict = Conflicts.FirstOrDefault(c => c.Id == selectedId) ?? Conflicts.FirstOrDefault(c => c.Status == ConflictStatus.Open);
    }
}
