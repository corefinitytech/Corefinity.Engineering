using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Corefinity.Application.Documents;
using Corefinity.Application.Extraction;
using Corefinity.Desktop.Services;
using Corefinity.Domain.Documents;

namespace Corefinity.Desktop.ViewModels.Pages;

/// <summary>Registers documents in the open project, imports new revisions and shows what extraction read from them.</summary>
public sealed partial class DocumentsViewModel(UseCaseRunner runner, ProjectContext projectContext, IDialogService dialogs) : PageViewModel(runner)
{
    internal const string ImportFilter =
        "Supported documents (*.csv;*.xlsx;*.docx;*.pdf)|*.csv;*.xlsx;*.docx;*.pdf|All files (*.*)|*.*";

    /// <summary>Source references shown at once. The full set stays in the database; the grid is for inspection.</summary>
    internal const int SourcePageSize = 500;

    public override string Title => "Documents";

    public override bool RequiresProject => true;

    public ProjectContext ProjectContext { get; } = projectContext;

    public ObservableCollection<DocumentSummary> Documents { get; } = [];

    public ObservableCollection<SourceReferenceView> SourceReferences { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddRevisionCommand))]
    private DocumentSummary? _selectedDocument;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExtractCommand))]
    private RevisionSummary? _selectedRevision;

    /// <summary>Optional revision label typed by the user before importing (for example "C02").</summary>
    [ObservableProperty]
    private string? _revisionLabel;

    [ObservableProperty]
    private string? _sourceReferencesCaption;

    public override Task OnNavigatedToAsync() => ExecuteAsync(ReloadAsync);

    [RelayCommand]
    private Task RegisterAsync() => ExecuteAsync(async () =>
    {
        var path = dialogs.PickFile("Register document", ImportFilter);
        if (path is null || ProjectContext.Current is not { } project)
        {
            return;
        }

        var created = await Runner.RunAsync<IDocumentService, DocumentSummary>(
            (s, ct) => s.RegisterAsync(new RegisterDocumentRequest(project.Id, path, null, RevisionLabel), ct)).ConfigureAwait(true);
        RevisionLabel = null;
        var outcome = await ExtractRevisionAsync(created.LatestRevision!.Id).ConfigureAwait(true);
        await ReloadAsync(created.Id, outcome.RevisionId).ConfigureAwait(true);
        StatusMessage = $"Registered '{created.Title}' (revision 1). {Describe(outcome)}";
    });

    [RelayCommand(CanExecute = nameof(CanAddRevision))]
    private Task AddRevisionAsync() => ExecuteAsync(async () =>
    {
        var document = SelectedDocument!;
        var path = dialogs.PickFile($"New revision of '{document.Title}'", ImportFilter);
        if (path is null)
        {
            return;
        }

        var updated = await Runner.RunAsync<IDocumentService, DocumentSummary>(
            (s, ct) => s.AddRevisionAsync(new AddRevisionRequest(document.Id, path, RevisionLabel), ct)).ConfigureAwait(true);
        RevisionLabel = null;
        var outcome = await ExtractRevisionAsync(updated.LatestRevision!.Id).ConfigureAwait(true);
        await ReloadAsync(updated.Id, outcome.RevisionId).ConfigureAwait(true);
        StatusMessage = $"Imported revision {updated.LatestRevision?.Number} of '{updated.Title}'. Earlier revisions are kept. {Describe(outcome)}";
    });

    private bool CanAddRevision() => SelectedDocument is not null;

    /// <summary>Retries extraction of a revision that failed or was imported before its format was supported.</summary>
    [RelayCommand(CanExecute = nameof(CanExtract))]
    private Task ExtractAsync() => ExecuteAsync(async () =>
    {
        var revision = SelectedRevision!;
        var outcome = await ExtractRevisionAsync(revision.Id).ConfigureAwait(true);
        await ReloadAsync(SelectedDocument?.Id, revision.Id).ConfigureAwait(true);
        StatusMessage = Describe(outcome);
    });

    private bool CanExtract() => SelectedRevision is { ProcessingStatus: not RevisionProcessingStatus.Extracted };

    partial void OnSelectedDocumentChanged(DocumentSummary? value) => SelectedRevision = value?.LatestRevision;

    partial void OnSelectedRevisionChanged(RevisionSummary? value) => _ = ShowSourceReferencesAsync(value);

    /// <summary>Selection-driven load: must not reset the status of the action that changed the selection.</summary>
    private async Task ShowSourceReferencesAsync(RevisionSummary? revision)
    {
        try
        {
            await LoadSourceReferencesAsync(revision).ConfigureAwait(true);
        }
        catch (Exception ex) when (UseCaseRunner.IsExpected(ex))
        {
            ErrorMessage = ex.Message;
        }
    }

    private Task<ExtractionOutcome> ExtractRevisionAsync(Domain.Common.DocumentRevisionId revisionId) =>
        Runner.RunAsync<IExtractionService, ExtractionOutcome>((s, ct) => s.ExtractAsync(revisionId, ct));

    internal static string Describe(ExtractionOutcome outcome) => outcome.Status switch
    {
        RevisionProcessingStatus.Extracted =>
            $"Extracted {outcome.CellCount} cell(s) in {outcome.TableCount} table(s) and {outcome.ParagraphCount} paragraph(s)"
            + (outcome.Warnings.Count > 0 ? $" with {outcome.Warnings.Count} warning(s); see the revision message." : "."),
        RevisionProcessingStatus.NotSupported => "Stored, but this format is not interpreted yet.",
        RevisionProcessingStatus.Failed => $"Extraction failed: {outcome.FailureReason}",
        _ => outcome.Status.ToString(),
    };

    private int _sourceLoadVersion;

    private async Task LoadSourceReferencesAsync(RevisionSummary? revision)
    {
        var version = ++_sourceLoadVersion;
        SourceReferences.Clear();
        if (revision is null || revision.ProcessingStatus != RevisionProcessingStatus.Extracted)
        {
            SourceReferencesCaption = revision is null ? null : "Nothing extracted from this revision.";
            return;
        }

        var (items, total) = await Runner.RunAsync<IExtractionService, (IReadOnlyList<SourceReferenceView>, int)>(
            (s, ct) => s.ListSourceReferencesAsync(revision.Id, 0, SourcePageSize, ct)).ConfigureAwait(true);
        if (version != _sourceLoadVersion)
        {
            return; // The selection changed while loading; a newer load owns the grid.
        }

        foreach (var item in items)
        {
            SourceReferences.Add(item);
        }

        SourceReferencesCaption = total > items.Count
            ? $"Showing the first {items.Count} of {total} source references of revision {revision.Number}."
            : $"{total} source reference(s) in revision {revision.Number}.";
    }

    private Task ReloadAsync() => ReloadAsync(SelectedDocument?.Id, SelectedRevision?.Id);

    private async Task ReloadAsync(Domain.Common.DocumentId? documentId, Domain.Common.DocumentRevisionId? revisionId)
    {
        Documents.Clear();
        if (ProjectContext.Current is not { } project)
        {
            return;
        }

        var list = await Runner.RunAsync<IDocumentService, IReadOnlyList<DocumentSummary>>((s, ct) => s.ListAsync(project.Id, ct)).ConfigureAwait(true);
        foreach (var document in list)
        {
            Documents.Add(document);
        }

        SelectedDocument = Documents.FirstOrDefault(d => d.Id == documentId);
        if (SelectedDocument is not null && revisionId is not null)
        {
            SelectedRevision = SelectedDocument.Revisions.FirstOrDefault(r => r.Id == revisionId) ?? SelectedDocument.LatestRevision;
        }
    }
}
