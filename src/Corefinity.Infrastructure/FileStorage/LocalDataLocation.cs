using Corefinity.Application.Common.Abstractions;

using Microsoft.Extensions.Options;

namespace Corefinity.Infrastructure.FileStorage;

internal sealed class LocalDataLocation : ILocalDataLocation
{
    public LocalDataLocation(IOptions<LocalStorageOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        RootPath = ResolveRoot(options.Value.RootPath);
        ProjectsPath = Path.Combine(RootPath, "Projects");
        LogsPath = Path.Combine(RootPath, "Logs");
    }

    public string RootPath { get; }

    public string ProjectsPath { get; }

    public string LogsPath { get; }

    public void EnsureCreated()
    {
        Directory.CreateDirectory(RootPath);
        Directory.CreateDirectory(ProjectsPath);
        Directory.CreateDirectory(LogsPath);
    }

    internal static string ResolveRoot(string? configured)
    {
        if (configured is not null)
        {
            return Path.GetFullPath(Environment.ExpandEnvironmentVariables(configured));
        }

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
        if (string.IsNullOrEmpty(localAppData))
        {
            throw new InvalidOperationException(
                $"The local application data folder is not available. Configure {LocalStorageOptions.SectionName}:RootPath explicitly.");
        }

        return Path.Combine(localAppData, "Corefinity", "Engineering");
    }
}
