using CommunityToolkit.Mvvm.ComponentModel;

using Corefinity.Application.Projects;

namespace Corefinity.Desktop.Services;

/// <summary>The project the user is working in. Pages that need a project read it from here.</summary>
public sealed partial class ProjectContext : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProject))]
    private ProjectSummary? _current;

    public bool HasProject => Current is not null;
}
