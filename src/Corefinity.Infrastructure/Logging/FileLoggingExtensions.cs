using Corefinity.Infrastructure.FileStorage;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Serilog;
using Serilog.Events;
using Serilog.Extensions.Logging;

namespace Corefinity.Infrastructure.Logging;

/// <summary>
/// Persistent, rolling log files under <c>&lt;data root&gt;\Logs</c> (D-009). Application code still logs only
/// through Microsoft.Extensions.Logging; Serilog is an implementation detail of this provider.
/// </summary>
public static class FileLoggingExtensions
{
    public static ILoggingBuilder AddCorefinityFileLogging(this ILoggingBuilder logging, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(logging);
        ArgumentNullException.ThrowIfNull(configuration);

        var options = configuration.GetSection(LocalStorageOptions.SectionName).Get<LocalStorageOptions>() ?? new LocalStorageOptions();
        if (new LocalStorageOptionsValidator().Validate(null, options).Failed)
        {
            // Startup validation reports the configuration error to the user; don't fail earlier here.
            return logging;
        }

        var root = LocalDataLocation.ResolveRoot(options.RootPath);
        var logger = new LoggerConfiguration()
            .MinimumLevel.Verbose() // Filtering is done by Microsoft.Extensions.Logging configuration.
            .Enrich.FromLogContext()
            .WriteTo.File(
                Path.Combine(root, "Logs", "corefinity-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 30,
                fileSizeLimitBytes: 20 * 1024 * 1024,
                rollOnFileSizeLimit: true,
                restrictedToMinimumLevel: LogEventLevel.Verbose,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}",
                formatProvider: System.Globalization.CultureInfo.InvariantCulture)
            .CreateLogger();

        // Registered as a plain provider (not AddSerilog, which adds a Trace-level filter) so the
        // "Logging" configuration section filters file output exactly like every other provider.
        logging.Services.AddSingleton<ILoggerProvider>(new SerilogLoggerProvider(logger, dispose: true));
        return logging;
    }
}
