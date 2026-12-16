using Corefinity.Contracts.Common;

namespace Corefinity.AI.Contracts;

/// <summary>Access to the JSON Schemas published in the repository's <c>schemas/</c> folder (embedded at build).</summary>
public static class ContractSchemas
{
    /// <summary>Returns the schema text for a contract type and version, or null when this build has none.</summary>
    public static string? Find(string contractType, ContractSchemaVersion version)
    {
        var name = contractType switch
        {
            AiContractTypes.ObservationPackage => "observation-package",
            AiContractTypes.ExtractionRequest => "extraction-request",
            _ => null,
        };
        if (name is null)
        {
            return null;
        }

        using var stream = typeof(ContractSchemas).Assembly.GetManifestResourceStream($"schemas/{name}.{version}.schema.json");
        if (stream is null)
        {
            return null;
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static string Get(string contractType, ContractSchemaVersion version) =>
        Find(contractType, version) ?? throw new InvalidOperationException($"No schema is embedded for {contractType} {version}.");

}
