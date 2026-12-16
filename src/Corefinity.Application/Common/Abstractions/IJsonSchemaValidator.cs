using Corefinity.Contracts.Common;

namespace Corefinity.Application.Common.Abstractions;

/// <summary>Validates a JSON document against a JSON Schema (draft 2020-12). Implemented in infrastructure (D-011).</summary>
public interface IJsonSchemaValidator
{
    /// <summary>Returns at most <paramref name="maxErrors"/> errors; empty when the instance is valid.</summary>
    IReadOnlyList<ContractValidationError> Validate(string schemaJson, string instanceJson, int maxErrors);
}
