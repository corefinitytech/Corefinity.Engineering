using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

using Corefinity.Revit.Addin.Application;

namespace Corefinity.Revit.Addin.Commands;

/// <summary>Manual fallback for the folder watcher: handle every pending request now.</summary>
[Transaction(TransactionMode.Manual)]
public sealed class ProcessRequestsCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        ArgumentNullException.ThrowIfNull(commandData);
        var processor = CorefinityApplication.Processor;
        if (processor is null)
        {
            message = "The Corefinity add-in did not start. See the log in %LOCALAPPDATA%\\Corefinity\\Engineering\\Logs.";
            return Result.Failed;
        }

        var lines = processor.ProcessPending(commandData.Application);
        TaskDialog.Show("Corefinity", lines.Count == 0
            ? $"No pending requests in {processor.Inbox}."
            : string.Join(Environment.NewLine, lines));
        return Result.Succeeded;
    }
}
