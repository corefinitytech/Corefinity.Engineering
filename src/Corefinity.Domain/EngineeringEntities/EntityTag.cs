using System.Text.RegularExpressions;

using Corefinity.Domain.Common;

namespace Corefinity.Domain.EngineeringEntities;

/// <summary>
/// The project tag of an engineering entity, such as <c>AHU-01</c>. Display text keeps the source's spelling;
/// <see cref="Normalized"/> (upper-case, whitespace removed) is what identifies the entity within a project,
/// so <c>ahu-01</c>, <c>AHU-01</c> and <c>AHU - 01</c> refer to the same entity.
/// </summary>
public sealed partial record EntityTag
{
    public const int MaxLength = 64;

    private EntityTag(string value, string normalized)
    {
        Value = value;
        Normalized = normalized;
    }

    public string Value { get; }

    public string Normalized { get; }

    public static EntityTag Create(string? value)
    {
        var text = Guard.RequiredText(value, "Entity tag", MaxLength);
        var normalized = Whitespace().Replace(text, string.Empty).ToUpperInvariant();
        return new EntityTag(text, normalized);
    }

    /// <summary>Tags are equal when their normalized forms are equal.</summary>
    public bool Equals(EntityTag? other) => other is not null && string.Equals(Normalized, other.Normalized, StringComparison.Ordinal);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Normalized);

    public override string ToString() => Value;

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Whitespace();
}
