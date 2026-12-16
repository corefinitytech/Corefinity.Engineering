using System.Globalization;
using System.Text;

namespace Corefinity.Revit.Addin.Logging;

/// <summary>
/// Plain append-only log next to the desktop logs (<c>%LOCALAPPDATA%\Corefinity\Engineering\Logs</c>). The add-in
/// avoids logging packages so that it carries no dependencies into Revit's process beyond Corefinity.Contracts.
/// </summary>
internal static class AddinLog
{
    private static readonly object Gate = new();

    public static string Folder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        "Corefinity", "Engineering", "Logs");

    public static void Info(string message) => Write("INF", message);

    public static void Warning(string message) => Write("WRN", message);

    public static void Error(string message, Exception? exception = null) =>
        Write("ERR", exception is null ? message : $"{message}{Environment.NewLine}{exception}");

    private static void Write(string level, string message)
    {
        try
        {
            var now = DateTimeOffset.Now;
            var line = string.Create(CultureInfo.InvariantCulture, $"{now:yyyy-MM-dd HH:mm:ss.fff zzz} [{level}] Revit add-in: {message}{Environment.NewLine}");
            lock (Gate)
            {
                Directory.CreateDirectory(Folder);
                File.AppendAllText(Path.Combine(Folder, string.Create(CultureInfo.InvariantCulture, $"revit-addin-{now:yyyyMMdd}.log")), line, Encoding.UTF8);
            }
        }
        catch (IOException)
        {
            // Logging must never break Revit. The failure is visible as a missing log line.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
