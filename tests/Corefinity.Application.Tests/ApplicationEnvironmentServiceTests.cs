using Corefinity.Application.Common.Abstractions;
using Corefinity.Application.Common.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Corefinity.Application.Tests;

public class ApplicationEnvironmentServiceTests
{
    private sealed class StubDataLocation : ILocalDataLocation
    {
        public string RootPath => "/data/corefinity";

        public string ProjectsPath => "/data/corefinity/Projects";

        public string LogsPath => "/data/corefinity/Logs";

        public void EnsureCreated()
        {
        }
    }

    [Fact]
    public void GetEnvironmentInfo_ReportsDataRootAndContractVersion()
    {
        var services = new ServiceCollection()
            .AddSingleton<ILocalDataLocation, StubDataLocation>()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddCorefinityApplication();
        // Not ValidateOnBuild: use cases need infrastructure (repositories), which this test deliberately omits.
        // Full composition is validated in Corefinity.Infrastructure.Tests.
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        var info = provider.GetRequiredService<IApplicationEnvironmentService>().GetEnvironmentInfo();

        Assert.Equal("/data/corefinity", info.LocalDataRoot);
        Assert.Equal(ApplicationEnvironmentService.CurrentContractSchemaVersion, info.ContractSchemaVersion);
        Assert.False(string.IsNullOrWhiteSpace(info.ProductVersion));
        Assert.StartsWith(".NET", info.RuntimeVersion, StringComparison.Ordinal);
    }
}
