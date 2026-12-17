using Corefinity.Application;
using Corefinity.Application.Common.Abstractions;
using Corefinity.Contracts.Cad;
using Corefinity.Contracts.Extraction;
using Corefinity.DocumentProcessing;
using Corefinity.DocumentProcessing.Cad;
using Corefinity.Infrastructure.DependencyInjection;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Corefinity.Infrastructure.Tests.Workflows;

/// <summary>
/// The real application + infrastructure composition over a temporary data root and a real SQLite file.
/// Use cases are resolved per scope, exactly as the desktop does.
/// </summary>
public sealed class TestHost : IAsyncDisposable
{
    private TestHost(string root, ServiceProvider provider, FakeTimeProvider clock)
    {
        Root = root;
        Provider = provider;
        Clock = clock;
    }

    public string Root { get; }

    public ServiceProvider Provider { get; }

    public FakeTimeProvider Clock { get; }

    public string InputsPath => Path.Combine(Root, "inputs");

    public static async Task<TestHost> StartAsync(Action<IServiceCollection>? configure = null)
    {
        var root = Path.Combine(Path.GetTempPath(), "corefinity-tests", Guid.NewGuid().ToString("N"));
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Corefinity:Storage:RootPath"] = root,
            ["Corefinity:Exchange:RootPath"] = Path.Combine(root, "exchange"),
        }).Build();

        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));
        var services = new ServiceCollection()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddCorefinityApplication()
            .AddCorefinityInfrastructure(configuration)
            .AddSingleton<TimeProvider>(clock);
        foreach (var extractor in DocumentExtractors.CreateDefault())
        {
            services.AddSingleton<IDocumentExtractor>(extractor); // as the desktop composition root does
        }

        services.AddSingleton<ICadReader, AcadCadReader>();

        configure?.Invoke(services);
        var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        provider.GetRequiredService<ILocalDataLocation>().EnsureCreated();
        Directory.CreateDirectory(Path.Combine(root, "inputs"));
        await provider.GetRequiredService<IDatabaseInitializer>().InitializeAsync(CancellationToken.None);
        return new TestHost(root, provider, clock);
    }

    public async Task<TResult> RunAsync<TService, TResult>(Func<TService, Task<TResult>> action)
        where TService : notnull
    {
        await using var scope = Provider.CreateAsyncScope();
        var result = await action(scope.ServiceProvider.GetRequiredService<TService>());
        Clock.Advance(TimeSpan.FromMinutes(1));
        return result;
    }

    public string WriteInput(string fileName, string content)
    {
        var path = Path.Combine(InputsPath, fileName);
        File.WriteAllText(path, content);
        return path;
    }

    public string WriteInput(string fileName, byte[] content)
    {
        var path = Path.Combine(InputsPath, fileName);
        File.WriteAllBytes(path, content);
        return path;
    }

    public async ValueTask DisposeAsync()
    {
        await Provider.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(Root))
        {
            foreach (var file in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(Root, recursive: true);
        }
    }
}
