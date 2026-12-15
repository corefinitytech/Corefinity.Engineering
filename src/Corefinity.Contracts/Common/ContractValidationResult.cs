namespace Corefinity.Contracts.Common;

/// <summary>A single reason a contract package was rejected.</summary>
/// <param name="Path">JSON-style path of the offending member, for example <c>header.schemaVersion</c>.</param>
/// <param name="Code">Stable machine-readable error code.</param>
/// <param name="Message">Human-readable explanation.</param>
public sealed record ContractValidationError(string Path, string Code, string Message);

/// <summary>Outcome of validating a contract package. Never thrown: invalid input is an expected case.</summary>
public sealed class ContractValidationResult
{
    public static readonly ContractValidationResult Valid = new([]);

    public ContractValidationResult(IReadOnlyList<ContractValidationError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        Errors = errors;
    }

    public IReadOnlyList<ContractValidationError> Errors { get; }

    public bool IsValid => Errors.Count == 0;
}
