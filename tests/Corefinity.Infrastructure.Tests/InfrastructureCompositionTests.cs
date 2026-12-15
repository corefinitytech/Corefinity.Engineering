using Corefinity.Application;
using Corefinity.Application.Common.Abstractions;
using Corefinity.Application.Common.Diagnostics;
using Corefinity.Infrastructure.DependencyInjection;
using Corefinity.Infrastructure.FileStorage;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Corefinity.Infrastructure.Tests;

public sealed class InfrastructureCompositionTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "corefinity-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }

    private static ServiceProvider BuildProvider(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddCorefinityApplication()
            .AddCorefinityInfrastructure(configuration);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    [Fact]
    public void Composition_ResolvesApplicationServicesThroughInfrastructure()
    {
        using var provider = BuildProvider(new() { ["Corefinity:Storage:RootPath"] = _tempRoot });

        var info = provider.GetRequiredService<IApplicationEnvironmentService>().GetEnvironmentInfo();

        Assert.Equal(_tempRoot, info.LocalDataRoot);
        Assert.Same(TimeProvider.System, provider.GetRequiredService<TimeProvider>());
    }

    [Fact]
    public void EnsureCreated_CreatesRootProjectsAndLogsDirectories()
    {
        using var provider = BuildProvider(new() { ["Corefinity:Storage:RootPath"] = _tempRoot });
        var location = provider.GetRequiredService<ILocalDataLocation>();

        location.EnsureCreated();
        location.EnsureCreated();

        Assert.True(Directory.Exists(location.ProjectsPath));
        Assert.True(Directory.Exists(location.LogsPath));
        Assert.Equal(Path.Combine(_tempRoot, "Projects"), location.ProjectsPath);
    }

    [Fact]
    public void DefaultRoot_IsUnderLocalApplicationData()
    {
        using var provider = BuildProvider([]);

        var root = provider.GetRequiredService<ILocalDataLocation>().RootPath;

        Assert.EndsWith(Path.Combine("Corefinity", "Engineering"), root, StringComparison.Ordinal);
        Assert.True(Path.IsPathFullyQualified(root));
    }

    [Theory]
    [InlineData("relative/data")]
    [InlineData("   ")]
    public void InvalidRootPath_FailsOptionsValidation(string rootPath)
    {
        using var provider = BuildProvider(new() { ["Corefinity:Storage:RootPath"] = rootPath });

        var ex = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<LocalStorageOptions>>().Value);
        Assert.Contains("RootPath", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RootPath_ExpandsEnvironmentVariables()
    {
        var variable = "COREFINITY_TEST_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(variable, _tempRoot);
        try
        {
            var token = $"%{variable}%"; // Environment.ExpandEnvironmentVariables uses %VAR% on every platform.
            using var provider = BuildProvider(new() { ["Corefinity:Storage:RootPath"] = Path.Combine(token, "nested") });

            Assert.Equal(Path.Combine(_tempRoot, "nested"), provider.GetRequiredService<ILocalDataLocation>().RootPath);
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, null);
        }
    }
}
