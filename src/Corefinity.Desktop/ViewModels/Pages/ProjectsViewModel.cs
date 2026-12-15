using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Corefinity.Application.Projects;
using Corefinity.Desktop.Services;
using Corefinity.Domain.Projects;

namespace Corefinity.Desktop.ViewModels.Pages;

/// <summary>Lists projects, creates new ones and opens one as the working project.</summary>
public sealed partial class ProjectsViewModel(UseCaseRunner runner, ProjectContext projectContext, INavigator navigator) : PageViewModel(runner)
{
    public override string Title => "Projects";

    public ObservableCollection<ProjectSummary> Projects { get; } = [];

    public ObservableCollection<AuditEntry> History { get; } = [];

    public ProjectContext ProjectContext { get; } = projectContext;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand), nameof(ArchiveCommand), nameof(ReactivateCommand))]
    private ProjectSummary? _selectedProject;

    [ObservableProperty]
    private string _newCode = string.Empty;

    [ObservableProperty]
    private string _newName = string.Empty;

    [ObservableProperty]
    private string? _newClientName;

    [ObservableProperty]
    private string? _newDescription;

    public override Task OnNavigatedToAsync() => ExecuteAsync(ReloadAsync);

    [RelayCommand]
    private Task CreateAsync() => ExecuteAsync(async () =>
    {
        var created = await Runner.RunAsync<IProjectService, ProjectSummary>(
            (s, ct) => s.CreateAsync(new CreateProjectRequest(NewCode, NewName, NewDescription, NewClientName), ct)).ConfigureAwait(true);
        NewCode = string.Empty;
        NewName = string.Empty;
        NewClientName = null;
        NewDescription = null;
        await ReloadAsync().ConfigureAwait(true);
        SelectedProject = Projects.FirstOrDefault(p => p.Id == created.Id);
    }, "Project created.");

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private Task OpenAsync() => ExecuteAsync(async () =>
    {
        ProjectContext.Current = SelectedProject;
        await navigator.NavigateToAsync<DocumentsViewModel>().ConfigureAwait(true);
    });

    [RelayCommand(CanExecute = nameof(CanArchive))]
    private Task ArchiveAsync() => ExecuteAsync(async () =>
    {
        var id = SelectedProject!.Id;
        await Runner.RunAsync<IProjectService, ProjectSummary>((s, ct) => s.ArchiveAsync(id, ct)).ConfigureAwait(true);
        await ReloadAsync(id).ConfigureAwait(true);
    }, "Project archived. It stays readable but cannot be changed.");

    [RelayCommand(CanExecute = nameof(CanReactivate))]
    private Task ReactivateAsync() => ExecuteAsync(async () =>
    {
        var id = SelectedProject!.Id;
        await Runner.RunAsync<IProjectService, ProjectSummary>((s, ct) => s.ReactivateAsync(id, ct)).ConfigureAwait(true);
        await ReloadAsync(id).ConfigureAwait(true);
    }, "Project reactivated.");

    private bool HasSelection() => SelectedProject is not null;

    private bool CanArchive() => SelectedProject is { Status: ProjectStatus.Active };

    private bool CanReactivate() => SelectedProject is { Status: ProjectStatus.Archived };

    partial void OnSelectedProjectChanged(ProjectSummary? value) => _ = LoadHistoryAsync(value);

    private async Task LoadHistoryAsync(ProjectSummary? project)
    {
        History.Clear();
        if (project is null)
        {
            return;
        }

        var entries = await Runner.RunAsync<IProjectService, IReadOnlyList<AuditEntry>>((s, ct) => s.GetHistoryAsync(project.Id, 100, ct)).ConfigureAwait(true);
        foreach (var entry in entries)
        {
            History.Add(entry);
        }
    }

    private async Task ReloadAsync() => await ReloadAsync(SelectedProject?.Id).ConfigureAwait(true);

    private async Task ReloadAsync(Domain.Common.ProjectId? keepSelected)
    {
        var list = await Runner.RunAsync<IProjectService, IReadOnlyList<ProjectSummary>>((s, ct) => s.ListAsync(ct)).ConfigureAwait(true);
        Projects.Clear();
        foreach (var project in list)
        {
            Projects.Add(project);
        }

        SelectedProject = Projects.FirstOrDefault(p => p.Id == keepSelected) ?? SelectedProject;

        // Keep the working project's header in sync with any change made here (e.g. archiving).
        if (ProjectContext.Current is { } current)
        {
            ProjectContext.Current = Projects.FirstOrDefault(p => p.Id == current.Id);
        }
    }
}
