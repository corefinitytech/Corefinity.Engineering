namespace Corefinity.Application.Common.Abstractions;

/// <summary>
/// Where Corefinity keeps local, per-user data (project workspaces, logs, future database files).
/// Implemented in Infrastructure so the application layer never depends on concrete file-system policy.
/// </summary>
public interface ILocalDataLocation
{
    /// <summary>Absolute path of the root data directory.</summary>
    string RootPath { get; }

    /// <summary>Absolute path under which project workspaces are stored.</summary>
    string ProjectsPath { get; }

    /// <summary>Absolute path for diagnostic log files.</summary>
    string LogsPath { get; }

    /// <summary>Creates the directories if they do not exist. Safe to call repeatedly.</summary>
    void EnsureCreated();
}
