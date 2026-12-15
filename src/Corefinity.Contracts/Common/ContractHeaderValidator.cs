using System.Text.RegularExpressions;

namespace Corefinity.Contracts.Common;

/// <summary>
/// Validates the <see cref="ContractHeader"/> of an incoming package against what the reader expects.
/// Payload validation (including JSON Schema) is the responsibility of each contract family.
/// </summary>
public static partial class ContractHeaderValidator
{
    public static ContractValidationResult Validate(
        ContractHeader? header,
        string expectedContractType,
        ContractSchemaVersion supportedVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedContractType);

        if (header is null)
        {
            return new ContractValidationResult([
                new ContractValidationError("header", ContractErrorCodes.Missing, "The contract header is missing."),
            ]);
        }

        var errors = new List<ContractValidationError>();

        if (string.IsNullOrWhiteSpace(header.ContractType) || !ContractTypePattern().IsMatch(header.ContractType))
        {
            errors.Add(new("header.contractType", ContractErrorCodes.InvalidFormat,
                "Contract type must be a lower-case, dot/hyphen separated identifier such as 'corefinity.operation-proposal'."));
        }
        else if (!string.Equals(header.ContractType, expectedContractType, StringComparison.Ordinal))
        {
            errors.Add(new("header.contractType", ContractErrorCodes.UnexpectedContractType,
                $"Expected contract type '{expectedContractType}' but received '{header.ContractType}'."));
        }

        if (header.SchemaVersion == default)
        {
            errors.Add(new("header.schemaVersion", ContractErrorCodes.Missing, "Schema version is missing."));
        }
        else if (!header.SchemaVersion.IsReadableBy(supportedVersion))
        {
            errors.Add(new("header.schemaVersion", ContractErrorCodes.UnsupportedSchemaVersion,
                $"Schema version {header.SchemaVersion} cannot be read by a reader supporting {supportedVersion}."));
        }

        if (header.PackageId == Guid.Empty)
        {
            errors.Add(new("header.packageId", ContractErrorCodes.Missing, "Package id must not be empty."));
        }

        if (header.ProjectId == Guid.Empty)
        {
            errors.Add(new("header.projectId", ContractErrorCodes.Missing, "Project id must not be empty."));
        }

        if (header.CreatedAtUtc == default)
        {
            errors.Add(new("header.createdAtUtc", ContractErrorCodes.Missing, "Creation timestamp is missing."));
        }
        else if (header.CreatedAtUtc.Offset != TimeSpan.Zero)
        {
            errors.Add(new("header.createdAtUtc", ContractErrorCodes.InvalidFormat, "Creation timestamp must be expressed in UTC."));
        }

        return errors.Count == 0 ? ContractValidationResult.Valid : new ContractValidationResult(errors);
    }

    [GeneratedRegex("^[a-z][a-z0-9]*(?:[.-][a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex ContractTypePattern();
}

/// <summary>Stable error codes used in <see cref="ContractValidationError.Code"/>.</summary>
public static class ContractErrorCodes
{
    public const string Missing = "missing";
    public const string InvalidFormat = "invalid-format";
    public const string UnexpectedContractType = "unexpected-contract-type";
    public const string UnsupportedSchemaVersion = "unsupported-schema-version";
}
