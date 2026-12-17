using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Corefinity.Application.Common.Diagnostics;
using Corefinity.Desktop.Services;
using Corefinity.Desktop.ViewModels.Pages;

namespace Corefinity.Desktop.ViewModels;

/// <summary>One entry in the left navigation.</summary>
public sealed record NavigationItem(string Label, Type PageType, bool RequiresProject);

/// <summary>Shell: navigation, the open project and environment facts for the status bar.</summary>
public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly INavigator _navigator;

    public MainWindowViewModel(IApplicationEnvironmentService environmentService, INavigator navigator, ProjectContext projectContext)
    {
        ArgumentNullException.ThrowIfNull(environmentService);
        ArgumentNullException.ThrowIfNull(navigator);
        _navigator = navigator;
        ProjectContext = projectContext;

        var info = environmentService.GetEnvironmentInfo();
        StatusText = $"Corefinity {info.ProductVersion} · {info.RuntimeVersion} · data: {info.LocalDataRoot} · contract schema {info.ContractSchemaVersion}";

        _navigator.CurrentPageChanged += (_, _) =>
        {
            CurrentPage = _navigator.CurrentPage;
            SelectedItem = NavigationItems.FirstOrDefault(i => i.PageType == CurrentPage?.GetType());
        };
    }

    public string Title { get; } = "Corefinity Engineering";

    public string StatusText { get; }

    public ProjectContext ProjectContext { get; }

    /// <summary>Only screens the current milestone implements (master specification §14).</summary>
    public IReadOnlyList<NavigationItem> NavigationItems { get; } =
    [
        new("Projects", typeof(ProjectsViewModel), false),
        new("Documents", typeof(DocumentsViewModel), true),
        new("Engineering Data", typeof(EngineeringDataViewModel), true),
        new("Review Changes", typeof(ChangesViewModel), true),
        new("Conflicts and Reviews", typeof(ReviewsViewModel), true),
        new("Revit Model", typeof(RevitModelViewModel), true),
        new("Model Operations", typeof(OperationsViewModel), true),
        new("HVAC Builder", typeof(HvacBuilderViewModel), true),
    ];

    [ObservableProperty]
    private PageViewModel? _currentPage;

    [ObservableProperty]
    private NavigationItem? _selectedItem;

    [RelayCommand]
    private Task NavigateAsync(NavigationItem? item) =>
        item is null || item.PageType == CurrentPage?.GetType() ? Task.CompletedTask : _navigator.NavigateToAsync(item.PageType);

    public Task StartAsync() => _navigator.NavigateToAsync<ProjectsViewModel>();
}
