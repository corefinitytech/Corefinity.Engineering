using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

using Corefinity.Revit.Addin.ModelReading;

namespace Corefinity.Revit.Addin.Commands;

/// <summary>Read-only: shows the identity values that Corefinity records for the active model.</summary>
[Transaction(TransactionMode.ReadOnly)]
public sealed class ShowModelIdentityCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        ArgumentNullException.ThrowIfNull(commandData);
        var document = commandData.Application.ActiveUIDocument?.Document;
        if (document is null)
        {
            message = "Open a model first.";
            return Result.Cancelled;
        }

        var identity = ModelIdentityReader.Read(document);
        TaskDialog.Show("Corefinity model identity",
            $"Title: {identity.Title}{Environment.NewLine}" +
            $"Creation GUID: {identity.DocumentCreationGuid}{Environment.NewLine}" +
            $"Path: {identity.PathName ?? "(not saved)"}{Environment.NewLine}" +
            $"Workshared: {identity.IsWorkshared}{Environment.NewLine}" +
            $"Version GUID: {identity.VersionGuid?.ToString() ?? "(none)"}{Environment.NewLine}" +
            $"Number of saves: {identity.NumberOfSaves?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "(none)"}");
        return Result.Succeeded;
    }
}
