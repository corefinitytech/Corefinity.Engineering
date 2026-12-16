using Autodesk.Revit.UI;

using Corefinity.Contracts.Revit;
using Corefinity.Revit.Addin.Commands;
using Corefinity.Revit.Addin.Communication;
using Corefinity.Revit.Addin.ExternalEvents;
using Corefinity.Revit.Addin.Logging;

namespace Corefinity.Revit.Addin.Application;

/// <summary>Add-in entry point registered by the .addin manifest. Creates the ribbon and starts watching the exchange folder.</summary>
#pragma warning disable CA1001 // Revit owns this object's lifetime; the watcher is disposed in OnShutdown.
public sealed class CorefinityApplication : IExternalApplication
#pragma warning restore CA1001
{
    private ExchangeWatcher? _watcher;

    internal static ExchangeProcessor? Processor { get; private set; }

    public Result OnStartup(UIControlledApplication application)
    {
        ArgumentNullException.ThrowIfNull(application);
        try
        {
            Processor = new ExchangeProcessor(RevitExchangeFolder.DefaultRoot());
            CreateRibbon(application);
            _watcher = new ExchangeWatcher(Processor.Inbox, ExternalEvent.Create(new ExchangeEventHandler(Processor)));
            AddinLog.Info($"Started. Exchange folder: {Processor.Root}");
            return Result.Succeeded;
        }
#pragma warning disable CA1031 // Revit reports a failed add-in; the log says why.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            AddinLog.Error("Start-up failed.", ex);
            return Result.Failed;
        }
    }

    public Result OnShutdown(UIControlledApplication application)
    {
        _watcher?.Dispose();
        AddinLog.Info("Stopped.");
        return Result.Succeeded;
    }

    private static void CreateRibbon(UIControlledApplication application)
    {
        const string tab = "Corefinity";
        application.CreateRibbonTab(tab);
        var panel = application.CreateRibbonPanel(tab, "Engineering exchange");
        var assembly = typeof(CorefinityApplication).Assembly.Location;
        panel.AddItem(new PushButtonData("CorefinityProcessRequests", "Process\nrequests", assembly, typeof(ProcessRequestsCommand).FullName)
        {
            ToolTip = "Handle the snapshot requests and approved operation packages sent by Corefinity Engineering.",
        });
        panel.AddItem(new PushButtonData("CorefinityShowModelIdentity", "Model\nidentity", assembly, typeof(ShowModelIdentityCommand).FullName)
        {
            ToolTip = "Show how Corefinity identifies the active model.",
        });
    }
}
