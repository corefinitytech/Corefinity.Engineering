using System.Text.RegularExpressions;

using Corefinity.Domain.Common;

namespace Corefinity.Domain.Documents;

/// <summary>
/// SHA-256 digest of a file's exact bytes, as 64 lower-case hexadecimal characters.
/// Identifies revision content: two imports with the same hash are the same content.
/// </summary>
/// <remarks>The domain only validates the format. Computing the digest is an infrastructure concern.</remarks>
public sealed partial record ContentHash
{
    public const string Algorithm = "SHA-256";
    public const int Length = 64;

    private ContentHash(string value) => Value = value;

    public string Value { get; }

    public static ContentHash FromHex(string? value) =>
        value is not null && Pattern().IsMatch(value)
            ? new ContentHash(value)
            : throw new DomainException($"Content hash must be a {Algorithm} digest of {Length} lower-case hexadecimal characters.");

    public override string ToString() => Value;

    [GeneratedRegex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
