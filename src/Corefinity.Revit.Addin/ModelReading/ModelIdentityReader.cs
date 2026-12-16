using Autodesk.Revit.DB;

using Corefinity.Contracts.Revit;

namespace Corefinity.Revit.Addin.ModelReading;

/// <summary>Reads the identity of a model document (master specification §11, "Model identity"). API thread only.</summary>
internal static class ModelIdentityReader
{
    public static RevitModelIdentity Read(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var version = Document.GetDocumentVersion(document);
        return new RevitModelIdentity(
            document.CreationGUID,
            document.Title,
            string.IsNullOrEmpty(document.PathName) ? null : document.PathName,
            document.IsWorkshared,
            version?.VersionGUID,
            version?.NumberOfSaves);
    }

    public static RevitHost Host(Autodesk.Revit.ApplicationServices.Application application) =>
        new(application.VersionNumber, application.VersionBuild, application.SubVersionNumber,
            typeof(ModelIdentityReader).Assembly.GetName().Version?.ToString() ?? "unknown");

    /// <summary>Open project documents (not families, not linked) whose creation GUID matches.</summary>
    public static Document? FindOpenModel(Autodesk.Revit.ApplicationServices.Application application, Guid creationGuid)
    {
        foreach (Document document in application.Documents)
        {
            if (!document.IsFamilyDocument && !document.IsLinked && document.CreationGUID == creationGuid)
            {
                return document;
            }
        }

        return null;
    }
}
