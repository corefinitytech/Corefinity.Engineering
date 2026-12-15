using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Corefinity.Application.Documents;
using Corefinity.Desktop.Services;

namespace Corefinity.Desktop.ViewModels.Pages;

/// <summary>Registers documents in the open project and imports new revisions.</summary>
public sealed partial class DocumentsViewModel(UseCaseRunner runner, ProjectContext projectContext, IDialogService dialogs) : PageViewModel(runner)
{
    internal const string ImportFilter =
        "Supported documents (*.csv;*.xlsx;*.docx;*.pdf)|*.csv;*.xlsx;*.docx;*.pdf|All files (*.*)|*.*";

    public override string Title => "Documents";

    public override bool RequiresProject => true;

    public ProjectContext ProjectContext { get; } = projectContext;

    public ObservableCollection<DocumentSummary> Documents { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddRevisionCommand))]
    private DocumentSummary? _selectedDocument;

    /// <summary>Optional revision label typed by the user before importing (for example "C02").</summary>
    [ObservableProperty]
    private string? _revisionLabel;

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
        await ReloadAsync().ConfigureAwait(true);
        SelectedDocument = Documents.FirstOrDefault(d => d.Id == created.Id);
        StatusMessage = $"Registered '{created.Title}' (revision 1).";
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
        await ReloadAsync().ConfigureAwait(true);
        SelectedDocument = Documents.FirstOrDefault(d => d.Id == updated.Id);
        StatusMessage = $"Imported revision {updated.LatestRevision?.Number} of '{updated.Title}'. Earlier revisions are kept.";
    });

    private bool CanAddRevision() => SelectedDocument is not null;

    private async Task ReloadAsync()
    {
        Documents.Clear();
        if (ProjectContext.Current is not { } project)
        {
            return;
        }

        var selectedId = SelectedDocument?.Id;
        var list = await Runner.RunAsync<IDocumentService, IReadOnlyList<DocumentSummary>>((s, ct) => s.ListAsync(project.Id, ct)).ConfigureAwait(true);
        foreach (var document in list)
        {
            Documents.Add(document);
        }

        SelectedDocument = Documents.FirstOrDefault(d => d.Id == selectedId);
    }
}
