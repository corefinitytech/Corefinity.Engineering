namespace Corefinity.Domain.Projects;

/// <summary>Lifecycle of a project. Archived projects are read-only for new imports.</summary>
public enum ProjectStatus
{
    Active = 1,
    Archived = 2,
}
