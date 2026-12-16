using Autodesk.Revit.DB;

using Corefinity.Contracts.Revit;

namespace Corefinity.Revit.Addin.ModelReading;

/// <summary>Reads element data for a snapshot. Read-only: no transaction is opened. API thread only.</summary>
internal static class SnapshotReader
{
    /// <summary>Upper bound that keeps a snapshot quick to write and import. Larger requests are refused, not truncated.</summary>
    public const int MaxElements = 20000;

    public static IReadOnlyList<ModelElement> Read(Document document, IReadOnlyList<BuiltInCategory> categories)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(categories);
        var elements = new List<ModelElement>();
        foreach (var category in categories)
        {
            using var collector = new FilteredElementCollector(document).OfCategory(category).WhereElementIsNotElementType();
            foreach (var element in collector)
            {
                if (elements.Count >= MaxElements)
                {
                    throw new InvalidOperationException($"The requested categories contain more than {MaxElements} elements. Request fewer categories.");
                }

                elements.Add(ReadElement(document, element));
            }
        }

        return elements;
    }

    public static ModelElement ReadElement(Document document, Element element)
    {
        var type = document.GetElement(element.GetTypeId()) as ElementType;
        var parameters = new List<ElementParameter>();
        foreach (Parameter parameter in element.Parameters)
        {
            var name = parameter.Definition?.Name;
            if (string.IsNullOrEmpty(name))
            {
                continue;
            }

            parameters.Add(new ElementParameter(name, Map(parameter.StorageType), ReadValue(parameter), parameter.IsReadOnly, parameter.IsShared, IsBuiltIn(parameter)));
        }

        parameters.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        return new ModelElement(
            element.UniqueId,
            element.Id.Value,
            element.Category?.Name ?? "(no category)",
            type?.FamilyName,
            type?.Name,
            element.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString(),
            parameters);
    }

    /// <summary>Text as stored for text parameters; Revit's display string (with units) for everything else.</summary>
    public static string? ReadValue(Parameter parameter)
    {
        ArgumentNullException.ThrowIfNull(parameter);
        if (!parameter.HasValue)
        {
            return null;
        }

        return parameter.StorageType == StorageType.String ? parameter.AsString() : parameter.AsValueString();
    }

    public static bool IsBuiltIn(Parameter parameter) =>
        parameter.Definition is InternalDefinition definition && definition.BuiltInParameter != BuiltInParameter.INVALID;

    public static ParameterStorage Map(StorageType storage) => storage switch
    {
        StorageType.String => ParameterStorage.Text,
        StorageType.Integer => ParameterStorage.WholeNumber,
        StorageType.Double => ParameterStorage.Number,
        StorageType.ElementId => ParameterStorage.ElementReference,
        _ => ParameterStorage.None,
    };
}
