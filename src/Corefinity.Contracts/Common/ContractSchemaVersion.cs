using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Corefinity.Contracts.Common;

/// <summary>
/// The schema version of a contract, expressed as <c>MAJOR.MINOR</c>.
/// </summary>
/// <remarks>
/// <para>A MAJOR change is breaking (field removed, renamed, meaning changed, new required field).
/// A MINOR change is additive and optional.</para>
/// <para>A reader that supports version X.Y accepts any payload with the same MAJOR and MINOR &lt;= Y.
/// A payload from a newer MINOR may contain fields the reader does not know; because contract
/// deserialization rejects unknown members, such payloads are refused rather than partially read.</para>
/// </remarks>
[JsonConverter(typeof(ContractSchemaVersionJsonConverter))]
public readonly record struct ContractSchemaVersion : IComparable<ContractSchemaVersion>
{
    public ContractSchemaVersion(int major, int minor)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(major, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(minor);
        Major = major;
        Minor = minor;
    }

    public int Major { get; }

    public int Minor { get; }

    /// <summary>Returns true when a reader supporting <paramref name="supported"/> can read a payload of this version.</summary>
    public bool IsReadableBy(ContractSchemaVersion supported) =>
        Major == supported.Major && Minor <= supported.Minor;

    public int CompareTo(ContractSchemaVersion other)
    {
        var major = Major.CompareTo(other.Major);
        return major != 0 ? major : Minor.CompareTo(other.Minor);
    }

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}");

    public static ContractSchemaVersion Parse(string value) =>
        TryParse(value, out var version)
            ? version
            : throw new FormatException($"'{value}' is not a valid contract schema version. Expected MAJOR.MINOR, for example '1.0'.");

    public static bool TryParse([NotNullWhen(true)] string? value, out ContractSchemaVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var parts = value.Split('.');
        if (parts.Length != 2
            || !TryParseComponent(parts[0], out var major)
            || !TryParseComponent(parts[1], out var minor)
            || major < 1)
        {
            return false;
        }

        version = new ContractSchemaVersion(major, minor);
        return true;
    }

    public static bool operator <(ContractSchemaVersion left, ContractSchemaVersion right) => left.CompareTo(right) < 0;

    public static bool operator >(ContractSchemaVersion left, ContractSchemaVersion right) => left.CompareTo(right) > 0;

    public static bool operator <=(ContractSchemaVersion left, ContractSchemaVersion right) => left.CompareTo(right) <= 0;

    public static bool operator >=(ContractSchemaVersion left, ContractSchemaVersion right) => left.CompareTo(right) >= 0;

    private static bool TryParseComponent(string text, out int component) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out component)
        // Reject leading zeros ("01") so each version has exactly one textual form.
        && (text.Length == 1 || text[0] != '0');
}

/// <summary>Serializes <see cref="ContractSchemaVersion"/> as a JSON string such as <c>"1.0"</c>.</summary>
public sealed class ContractSchemaVersionJsonConverter : JsonConverter<ContractSchemaVersion>
{
    public override ContractSchemaVersion Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("Contract schema version must be a JSON string such as \"1.0\".");
        }

        var text = reader.GetString();
        return ContractSchemaVersion.TryParse(text, out var version)
            ? version
            : throw new JsonException($"'{text}' is not a valid contract schema version. Expected MAJOR.MINOR.");
    }

    public override void Write(Utf8JsonWriter writer, ContractSchemaVersion value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value.ToString());
    }
}
