using System.Collections.Concurrent;
using System.Text.Json;

using Corefinity.Application.Common.Abstractions;
using Corefinity.Contracts.Common;

using LateApexEarlySpeed.Json.Schema;
using LateApexEarlySpeed.Json.Schema.Common;

namespace Corefinity.Infrastructure.Contracts;

/// <summary>
/// JSON Schema validation with LateApexEarlySpeed.Json.Schema (BSD-3-Clause, D-011). Schemas come only from the
/// application's embedded, self-contained schema files: no external or HTTP references are ever added or resolved.
/// </summary>
internal sealed class JsonSchemaValidator : IJsonSchemaValidator
{
    public const string SchemaErrorCode = "schema";

    private static readonly JsonSchemaOptions Options = new()
    {
        ValidateFormat = true,
        OutputFormat = OutputFormat.List,
        RegexMatchTimeout = TimeSpan.FromSeconds(1),
    };

    private readonly ConcurrentDictionary<string, JsonValidator> _validators = new(StringComparer.Ordinal);

    public IReadOnlyList<ContractValidationError> Validate(string schemaJson, string instanceJson, int maxErrors)
    {
        ArgumentException.ThrowIfNullOrEmpty(schemaJson);
        ArgumentNullException.ThrowIfNull(instanceJson);

        var validator = _validators.GetOrAdd(schemaJson, static schema => new JsonValidator(schema));
        ValidationResult result;
        try
        {
            result = validator.Validate(instanceJson, Options);
        }
        catch (JsonException ex)
        {
            return [new ContractValidationError("$", ContractErrorCodes.InvalidFormat, $"The file is not valid JSON: {ex.Message}")];
        }

        if (result.IsValid)
        {
            return [];
        }

        return
        [
            .. result.ValidationErrors
                .Select(e => new ContractValidationError(
                    string.IsNullOrEmpty(e.InstanceLocation?.ToString()) ? "$" : e.InstanceLocation!.ToString(),
                    SchemaErrorCode,
                    $"{e.ErrorMessage} (keyword '{e.Keyword}')"))
                .DistinctBy(e => (e.Path, e.Message))
                .Take(maxErrors),
        ];
    }
}
