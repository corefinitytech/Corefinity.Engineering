using System.Windows;
using System.Windows.Threading;

using Corefinity.Application;
using Corefinity.Application.Common.Abstractions;
using Corefinity.Contracts.Cad;
using Corefinity.Contracts.Extraction;
using Corefinity.Desktop.Services;
using Corefinity.Desktop.ViewModels;
using Corefinity.Desktop.ViewModels.Pages;
using Corefinity.Desktop.Views;
using Corefinity.DocumentProcessing;
using Corefinity.DocumentProcessing.Cad;
using Corefinity.Infrastructure.DependencyInjection;
using Corefinity.Infrastructure.Logging;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Corefinity.Desktop;

/// <summary>
/// Composition root. Builds the generic host (configuration, logging, DI), starts it, then shows the shell.
/// Business logic never lives here or in code-behind.
/// </summary>
public partial class App
{
    private IHost? _host;
    private ILogger<App>? _logger;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        try
        {
            _host = BuildHost(e.Args);
            _logger = _host.Services.GetRequiredService<ILogger<App>>();

            // StartAsync runs options validation registered with ValidateOnStart.
            await _host.StartAsync().ConfigureAwait(true);

            _host.Services.GetRequiredService<ILocalDataLocation>().EnsureCreated();
            await _host.Services.GetRequiredService<IDatabaseInitializer>().InitializeAsync(CancellationToken.None).ConfigureAwait(true);

            var window = _host.Services.GetRequiredService<MainWindow>();
            MainWindow = window;
            window.Show();
            await _host.Services.GetRequiredService<MainWindowViewModel>().StartAsync().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // Startup must report any failure to the user instead of terminating silently.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            if (_logger is not null)
            {
                LogStartupFailed(_logger, ex);
            }
            MessageBox.Show(
                $"Corefinity could not start.\n\n{ex.Message}",
                "Corefinity Engineering",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_host is not null)
        {
            // Bounded, synchronous stop: OnExit cannot be awaited.
            _host.StopAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
            _host.Dispose();
        }

        base.OnExit(e);
    }

    private static IHost BuildHost(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory,
            ApplicationName = "Corefinity.Desktop",
        });

        // Machine-specific overrides that must never be committed (see .gitignore).
        builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: false);

        builder.Logging.ClearProviders();
        builder.Logging.AddDebug();
        builder.Logging.AddEventSourceLogger();
        builder.Logging.AddCorefinityFileLogging(builder.Configuration);

        builder.Services
            .AddCorefinityApplication()
            .AddCorefinityInfrastructure(builder.Configuration);

        // Format adapters are stateless; the Application layer only sees IDocumentExtractor.
        foreach (var extractor in DocumentExtractors.CreateDefault())
        {
            builder.Services.AddSingleton<IDocumentExtractor>(extractor);
        }

        builder.Services.AddSingleton<ICadReader, AcadCadReader>();

        builder.Services.AddSingleton<UseCaseRunner>();
        builder.Services.AddSingleton<ProjectContext>();
        builder.Services.AddSingleton<INavigator, Navigator>();
        builder.Services.AddSingleton<IDialogService, DialogService>();

        // Pages are singletons: their state survives navigation; data is reloaded on each visit.
        builder.Services.AddSingleton<ProjectsViewModel>();
        builder.Services.AddSingleton<DocumentsViewModel>();
        builder.Services.AddSingleton<EngineeringDataViewModel>();
        builder.Services.AddSingleton<ReviewsViewModel>();
        builder.Services.AddSingleton<ChangesViewModel>();
        builder.Services.AddSingleton<HvacBuilderViewModel>();
        builder.Services.AddSingleton<RevitModelViewModel>();
        builder.Services.AddSingleton<OperationsViewModel>();

        builder.Services.AddSingleton<MainWindowViewModel>();
        builder.Services.AddSingleton<MainWindow>();

        return builder.Build();
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        if (_logger is not null)
        {
            LogUiThreadException(_logger, e.Exception);
        }

        MessageBox.Show(
            $"An unexpected error occurred.\n\n{e.Exception.Message}\n\nThe error has been logged.",
            "Corefinity Engineering",
            MessageBoxButton.OK,
            MessageBoxImage.Error);

        // The exception is surfaced, not swallowed: the user is told, and the app keeps running. Every user action
        // runs in its own unit of work, so a fault abandons that action's uncommitted changes and nothing else (D-017).
        e.Handled = true;
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (_logger is not null)
        {
            LogDomainException(_logger, e.ExceptionObject as Exception, e.IsTerminating);
        }
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        if (_logger is not null)
        {
            LogUnobservedTaskException(_logger, e.Exception);
        }
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Critical, Message = "Corefinity failed to start")]
    private static partial void LogStartupFailed(ILogger logger, Exception exception);

    [LoggerMessage(EventId = 2, Level = LogLevel.Error, Message = "Unhandled exception on the UI thread")]
    private static partial void LogUiThreadException(ILogger logger, Exception exception);

    [LoggerMessage(EventId = 3, Level = LogLevel.Critical, Message = "Unhandled exception; terminating = {IsTerminating}")]
    private static partial void LogDomainException(ILogger logger, Exception? exception, bool isTerminating);

    [LoggerMessage(EventId = 4, Level = LogLevel.Error, Message = "Unobserved task exception")]
    private static partial void LogUnobservedTaskException(ILogger logger, Exception exception);
}
