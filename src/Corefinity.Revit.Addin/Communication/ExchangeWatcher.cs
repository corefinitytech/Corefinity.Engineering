using Autodesk.Revit.UI;

using Corefinity.Contracts.Revit;
using Corefinity.Revit.Addin.Logging;

namespace Corefinity.Revit.Addin.Communication;

/// <summary>
/// Watches the inbox for new request files. It never touches the Revit API: its only action is to raise the
/// ExternalEvent, and Revit runs the handler on its API thread when it is idle.
/// </summary>
internal sealed class ExchangeWatcher : IDisposable
{
    private readonly System.IO.FileSystemWatcher _watcher;
    private readonly ExternalEvent _event;

    public ExchangeWatcher(string inbox, ExternalEvent externalEvent)
    {
        _event = externalEvent;
        Directory.CreateDirectory(inbox);
        _watcher = new System.IO.FileSystemWatcher(inbox, "*.json") { NotifyFilter = NotifyFilters.FileName, IncludeSubdirectories = false };
        _watcher.Created += (_, _) => Raise();
        _watcher.Renamed += (_, e) =>
        {
            if (!e.FullPath.EndsWith(RevitExchangeFolder.TemporarySuffix, StringComparison.OrdinalIgnoreCase))
            {
                Raise();
            }
        };
        _watcher.EnableRaisingEvents = true;
    }

    public void Raise()
    {
        var request = _event.Raise();
        if (request is not ExternalEventRequest.Accepted and not ExternalEventRequest.Pending)
        {
            AddinLog.Warning($"Revit did not accept the exchange event ({request}). Use Corefinity > Process requests.");
        }
    }

    public void Dispose()
    {
        _watcher.Dispose();
        _event.Dispose();
    }
}
