using System.Collections.ObjectModel;
using System.IO;
using System.Text;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Corefinity.Application.Documents;
using Corefinity.Application.EngineeringData;
using Corefinity.Desktop.Services;
using Corefinity.Domain.Documents;
using Corefinity.Domain.Observations;

namespace Corefinity.Desktop.ViewModels.Pages;

/// <summary>
/// The manual AI exchange (master specification §9): export a request file, let the user take it to an AI of their
/// choice, import the answer. Imported values are listed as proposed interpretations with their sources.
/// </summary>
public sealed partial class EngineeringDataViewModel(UseCaseRunner runner, ProjectContext projectContext, IDialogService dialogs) : PageViewModel(runner)
{
    private const string JsonFilter = "JSON files (*.json)|*.json|All files (*.*)|*.*";

    public override string Title => "Engineering Data";

    public override bool RequiresProject => true;

    public ProjectContext ProjectContext { get; } = projectContext;

    public ObservableCollection<InterpretationView> Interpretations { get; } = [];

    public ObservableCollection<ContractImportView> Imports { get; } = [];

    public ObservableCollection<EngineeringEntityView> Entities { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AcceptCommand), nameof(RejectCommand))]
    private InterpretationView? _selectedInterpretation;

    [ObservableProperty]
    private EngineeringEntityView? _selectedEntity;

    /// <summary>Optional reason recorded with the next accept or reject.</summary>
    [ObservableProperty]
    private string? _reviewComment;

    [ObservableProperty]
    private string? _exportScope;

    public override Task OnNavigatedToAsync() => ExecuteAsync(ReloadAsync);

    /// <summary>Exports the latest extracted revision of every document. Nothing is sent anywhere.</summary>
    [RelayCommand]
    private Task ExportRequestAsync() => ExecuteAsync(async () =>
    {
        if (ProjectContext.Current is not { } project)
        {
            return;
        }

        var revisions = await LatestExtractedRevisionsAsync(project.Id).ConfigureAwait(true);
        if (revisions.Count == 0)
        {
            ErrorMessage = "No extracted documents yet. Import and extract a schedule or specification first.";
            return;
        }

        var export = await Runner.RunAsync<IObservationPackageService, ExtractionRequestExport>(
            (s, ct) => s.ExportExtractionRequestAsync(project.Id, revisions, ct)).ConfigureAwait(true);
        var path = dialogs.PickSaveFile("Save AI extraction request", JsonFilter, export.SuggestedFileName);
        if (path is null)
        {
            StatusMessage = "Export cancelled. Nothing was saved.";
            return;
        }

        await File.WriteAllTextAsync(path, export.Json, new UTF8Encoding(false)).ConfigureAwait(true);
        StatusMessage = $"Saved a request with {export.SourceCount} extracted locations from {export.DocumentCount} document(s) to {path}. " +
            "Give it to the AI model you are permitted to use, then import its JSON answer here. The application sends nothing itself.";
    });

    [RelayCommand]
    private Task ImportPackageAsync() => ExecuteAsync(async () =>
    {
        if (ProjectContext.Current is not { } project)
        {
            return;
        }

        var path = dialogs.PickFile("Import observation package", JsonFilter);
        if (path is null)
        {
            return;
        }

        if (new FileInfo(path).Length > ObservationPackageLimits.MaxPackageBytes)
        {
            ErrorMessage = $"The file is larger than {ObservationPackageLimits.MaxPackageBytes / (1024 * 1024)} MB and was not imported.";
            return;
        }

        var content = await File.ReadAllBytesAsync(path).ConfigureAwait(true);
        var outcome = await Runner.RunAsync<IObservationPackageService, ObservationImportOutcome>(
            (s, ct) => s.ImportObservationPackageAsync(project.Id, Path.GetFileName(path), content, ct)).ConfigureAwait(true);
        await ReloadAsync().ConfigureAwait(true);

        if (outcome.Status == ContractImportStatus.Accepted)
        {
            StatusMessage = $"Accepted: {outcome.ObservationCount} observation(s) proposed as {outcome.InterpretationCount} interpretation(s)" +
                (outcome.NewConflictCount > 0 ? $"; {outcome.NewConflictCount} new conflict(s) to review under Conflicts and Reviews. " : ". ") +
                "Nothing is confirmed until an engineer reviews it.";
        }
        else
        {
            var shown = string.Join(Environment.NewLine, outcome.Errors.Take(8).Select(e => $"• {e.Path}: {e.Message}"));
            var more = outcome.Errors.Count > 8 ? $"{Environment.NewLine}…and {outcome.Errors.Count - 8} more (see the import list)." : string.Empty;
            ErrorMessage = $"The package was rejected; nothing from it was stored.{Environment.NewLine}{shown}{more}";
        }
    });

    [RelayCommand(CanExecute = nameof(CanReview))]
    private Task AcceptAsync() => ExecuteAsync(async () =>
    {
        var value = SelectedInterpretation!;
        if (!dialogs.Confirm("Confirm value",
            $"Confirm {value.EntityTag} {value.AttributeKey} = {value.Value}?{Environment.NewLine}{Environment.NewLine}" +
            $"Source: {value.SourcesText}{Environment.NewLine}{Environment.NewLine}" +
            "This sets the engineering data value. Other values for this attribute are marked superseded (kept for history)."))
        {
            return;
        }

        var outcome = await Runner.RunAsync<IReviewService, ReviewOutcome>((s, ct) => s.AcceptAsync(value.Id, ReviewComment, ct)).ConfigureAwait(true);
        ReviewComment = null;
        await ReloadAsync().ConfigureAwait(true);
        StatusMessage = outcome.Summary;
    });

    [RelayCommand(CanExecute = nameof(CanReview))]
    private Task RejectAsync() => ExecuteAsync(async () =>
    {
        var value = SelectedInterpretation!;
        var outcome = await Runner.RunAsync<IReviewService, ReviewOutcome>((s, ct) => s.RejectAsync(value.Id, ReviewComment, ct)).ConfigureAwait(true);
        ReviewComment = null;
        await ReloadAsync().ConfigureAwait(true);
        StatusMessage = outcome.Summary;
    });

    private bool CanReview() => SelectedInterpretation is { Status: InterpretationStatus.Proposed };

    private async Task<IReadOnlyList<Domain.Common.DocumentRevisionId>> LatestExtractedRevisionsAsync(Domain.Common.ProjectId projectId)
    {
        var documents = await Runner.RunAsync<IDocumentService, IReadOnlyList<DocumentSummary>>((s, ct) => s.ListAsync(projectId, ct)).ConfigureAwait(true);
        var revisions = documents
            .Select(d => d.Revisions.LastOrDefault(r => r.ProcessingStatus == RevisionProcessingStatus.Extracted))
            .OfType<RevisionSummary>()
            .ToList();
        ExportScope = revisions.Count == 0
            ? "No extracted documents yet."
            : $"A request covers the latest extracted revision of {revisions.Count} document(s).";
        return [.. revisions.Select(r => r.Id)];
    }

    private async Task ReloadAsync()
    {
        Interpretations.Clear();
        Imports.Clear();
        Entities.Clear();
        if (ProjectContext.Current is not { } project)
        {
            return;
        }

        foreach (var item in await Runner.RunAsync<IObservationPackageService, IReadOnlyList<InterpretationView>>((s, ct) => s.ListInterpretationsAsync(project.Id, ct)).ConfigureAwait(true))
        {
            Interpretations.Add(item);
        }

        foreach (var item in await Runner.RunAsync<IObservationPackageService, IReadOnlyList<ContractImportView>>((s, ct) => s.ListImportsAsync(project.Id, ct)).ConfigureAwait(true))
        {
            Imports.Add(item);
        }

        foreach (var item in await Runner.RunAsync<IReviewService, IReadOnlyList<EngineeringEntityView>>((s, ct) => s.ListEntitiesAsync(project.Id, ct)).ConfigureAwait(true))
        {
            Entities.Add(item);
        }

        await LatestExtractedRevisionsAsync(project.Id).ConfigureAwait(true);
    }
}
