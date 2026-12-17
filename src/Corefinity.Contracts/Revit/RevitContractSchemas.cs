namespace Corefinity.Contracts.Revit;

/// <summary>The published JSON Schemas of the Revit contracts (repository <c>schemas/revit</c>, embedded at build).</summary>
public static class RevitContractSchemas
{
    public static string Get(string contractType)
    {
        var name = contractType switch
        {
            RevitContractTypes.SnapshotRequest => "revit-snapshot-request",
            RevitContractTypes.ModelSnapshot => "revit-model-snapshot",
            RevitContractTypes.OperationPackage => "revit-operation-package",
            RevitContractTypes.ExecutionResult => "revit-execution-result",
            RevitContractTypes.ShowElementsRequest => "revit-show-elements-request",
            BuildContractTypes.BuildPackage => "revit-build-package",
            BuildContractTypes.BuildResult => "revit-build-result",
            BuildContractTypes.CatalogRequest => "revit-catalog-request",
            BuildContractTypes.ModelCatalog => "revit-model-catalog",
            _ => throw new ArgumentOutOfRangeException(nameof(contractType), contractType, "Not a Revit contract type."),
        };
        using var stream = typeof(RevitContractSchemas).Assembly.GetManifestResourceStream($"schemas/{name}.{RevitContractTypes.Version}.schema.json")
            ?? throw new InvalidOperationException($"The schema for {contractType} is not embedded.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
