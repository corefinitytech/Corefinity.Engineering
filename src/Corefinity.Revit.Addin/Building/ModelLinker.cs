using Autodesk.Revit.DB;

using Corefinity.Revit.Addin.Logging;

namespace Corefinity.Revit.Addin.Building;

/// <summary>
/// Links Revit models into the active model, origin to origin, so their rooms can be read and designed for (D-031).
/// A model already linked (same file) is left as it is. Each link is its own transaction.
/// </summary>
internal static class ModelLinker
{
    public static IReadOnlyList<string> Link(Document document, IReadOnlyList<string> paths)
    {
        var linked = new List<string>();
        foreach (var path in paths.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!File.Exists(path))
            {
                throw new InvalidOperationException($"The model to link was not found: {path}");
            }

            var full = Path.GetFullPath(path);
            var existing = new FilteredElementCollector(document).OfClass(typeof(RevitLinkType)).Cast<RevitLinkType>()
                .Any(t => string.Equals(LinkPath(t), full, StringComparison.OrdinalIgnoreCase));
            if (existing)
            {
                continue;
            }

            using var transaction = new Transaction(document, $"Corefinity: link {Path.GetFileName(full)}");
            transaction.Start();
            var result = RevitLinkType.Create(document, ModelPathUtils.ConvertUserVisiblePathToModelPath(full), new RevitLinkOptions(false));
            if (result.ElementId == ElementId.InvalidElementId)
            {
                transaction.RollBack();
                throw new InvalidOperationException($"Revit could not link {full} ({result.LoadResult}).");
            }

            RevitLinkInstance.Create(document, result.ElementId, ImportPlacement.Origin);
            transaction.Commit();
            AddinLog.Info($"Linked {full} origin to origin.");
            linked.Add(Path.GetFileName(full));
        }

        return linked;
    }

    private static string? LinkPath(RevitLinkType type)
    {
        var reference = type.GetExternalFileReference();
        return reference is null ? null : ModelPathUtils.ConvertModelPathToUserVisiblePath(reference.GetAbsolutePath());
    }
}
