using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;

using Corefinity.Contracts.Revit;

namespace Corefinity.Revit.Addin.Building;

/// <summary>Lists what the HVAC builder can use in a model (D-030). Read-only; API thread only.</summary>
internal static class CatalogReader
{
    public const string MechanicalEquipment = "Mechanical Equipment";
    public const string AirTerminals = "Air Terminals";

    public static (IReadOnlyList<CatalogLevel> Levels, IReadOnlyList<CatalogFamilyType> Types, IReadOnlyList<CatalogDuctType> Ducts, IReadOnlyList<string> Systems) Read(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var levels = new FilteredElementCollector(document).OfClass(typeof(Level)).Cast<Level>()
            .OrderBy(l => l.Elevation)
            .Select(l => new CatalogLevel(l.Name, Math.Round(UnitUtils.ConvertFromInternalUnits(l.Elevation, UnitTypeId.Millimeters), 1)))
            .ToList();
        var types = Symbols(document, BuiltInCategory.OST_MechanicalEquipment).Select(s => Describe(s, MechanicalEquipment))
            .Concat(Symbols(document, BuiltInCategory.OST_DuctTerminal).Select(s => Describe(s, AirTerminals)))
            .OrderBy(t => t.Category, StringComparer.Ordinal).ThenBy(t => t.FamilyName, StringComparer.OrdinalIgnoreCase).ThenBy(t => t.TypeName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var ducts = new FilteredElementCollector(document).OfClass(typeof(DuctType)).Cast<DuctType>()
            .Select(d => new CatalogDuctType(d.Name, d.Shape.ToString()))
            .OrderBy(d => d.Shape, StringComparer.Ordinal).ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var systems = new FilteredElementCollector(document).OfClass(typeof(MechanicalSystemType)).Select(s => s.Name).Order(StringComparer.OrdinalIgnoreCase).ToList();
        return (levels, types, ducts, systems);
    }

    public static IEnumerable<FamilySymbol> Symbols(Document document, BuiltInCategory category) =>
        new FilteredElementCollector(document).OfClass(typeof(FamilySymbol)).OfCategory(category).Cast<FamilySymbol>();

    private static CatalogFamilyType Describe(FamilySymbol symbol, string category) =>
        new(category, symbol.FamilyName, symbol.Name, symbol.Family?.FamilyPlacementType.ToString() ?? "Unknown");
}
