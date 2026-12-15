using System.Text.RegularExpressions;

using Corefinity.Domain.Common;

namespace Corefinity.Domain.EngineeringEntities;

/// <summary>
/// Identifies an attribute of an engineering entity, for example <c>airflow</c> or <c>cooling-capacity</c>.
/// Keys are lower-case identifiers so they can be configured per customer and compared exactly.
/// </summary>
public sealed partial record AttributeKey
{
    public const int MaxLength = 64;

    private AttributeKey(string value) => Value = value;

    public string Value { get; }

    public static AttributeKey Create(string? value)
    {
        var text = Guard.RequiredText(value, "Attribute key", MaxLength);
        return Pattern().IsMatch(text)
            ? new AttributeKey(text)
            : throw new DomainException($"Attribute key '{text}' must be lower-case letters, digits, '-', '_' or '.', starting with a letter.");
    }

    public override string ToString() => Value;

    [GeneratedRegex("^[a-z][a-z0-9._-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
