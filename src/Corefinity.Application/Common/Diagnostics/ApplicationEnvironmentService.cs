using System.Reflection;
using System.Runtime.InteropServices;

using Corefinity.Application.Common.Abstractions;
using Corefinity.Contracts.Common;

using Microsoft.Extensions.Logging;

namespace Corefinity.Application.Common.Diagnostics;

/// <summary>Reports <see cref="ApplicationEnvironmentInfo"/>.</summary>
public interface IApplicationEnvironmentService
{
    ApplicationEnvironmentInfo GetEnvironmentInfo();
}

internal sealed partial class ApplicationEnvironmentService(
    ILocalDataLocation dataLocation,
    ILogger<ApplicationEnvironmentService> logger) : IApplicationEnvironmentService
{
    /// <summary>Schema version written by this build. Bumped only with a recorded decision.</summary>
    internal static readonly ContractSchemaVersion CurrentContractSchemaVersion = new(1, 0);

    public ApplicationEnvironmentInfo GetEnvironmentInfo()
    {
        var version = typeof(ApplicationEnvironmentService).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

        var info = new ApplicationEnvironmentInfo(
            version,
            RuntimeInformation.FrameworkDescription,
            dataLocation.RootPath,
            CurrentContractSchemaVersion);

        LogEnvironment(logger, info.ProductVersion, info.RuntimeVersion, info.LocalDataRoot, info.ContractSchemaVersion);
        return info;
    }

    [LoggerMessage(EventId = 1000, Level = LogLevel.Information,
        Message = "Corefinity {ProductVersion} on {RuntimeVersion}; data root {LocalDataRoot}; contract schema {ContractSchemaVersion}")]
    private static partial void LogEnvironment(ILogger logger, string productVersion, string runtimeVersion, string localDataRoot, ContractSchemaVersion contractSchemaVersion);
}
