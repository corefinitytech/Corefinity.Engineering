using Corefinity.Contracts.Common;

namespace Corefinity.AI.Contracts;

/// <summary>Contract types and the schema versions this build reads and writes.</summary>
public static class AiContractTypes
{
    public const string ExtractionRequest = "corefinity.extraction-request";
    public const string ObservationPackage = "corefinity.observation-package";

    public static ContractSchemaVersion ExtractionRequestVersion { get; } = new(1, 0);

    public static ContractSchemaVersion ObservationPackageVersion { get; } = new(1, 0);
}
