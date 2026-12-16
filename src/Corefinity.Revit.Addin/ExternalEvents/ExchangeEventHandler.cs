using Autodesk.Revit.UI;

using Corefinity.Revit.Addin.Communication;
using Corefinity.Revit.Addin.Logging;

namespace Corefinity.Revit.Addin.ExternalEvents;

/// <summary>
/// Runs exchange processing on the Revit API thread when the folder watcher raises the event
/// (master specification §11: ExternalEvent for requests from external desktop workflows).
/// </summary>
internal sealed class ExchangeEventHandler(ExchangeProcessor processor) : IExternalEventHandler
{
    public void Execute(UIApplication app)
    {
        try
        {
            foreach (var line in processor.ProcessPending(app))
            {
                AddinLog.Info(line);
            }
        }
#pragma warning disable CA1031 // An exception escaping an external event handler would surface inside Revit; log it instead.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            AddinLog.Error("Exchange processing failed.", ex);
        }
    }

    public string GetName() => "Corefinity exchange";
}
