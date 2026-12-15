using System.Text.RegularExpressions;

using Corefinity.Domain.Common;

namespace Corefinity.Domain.Projects;

/// <summary>
/// Short, human-facing project identifier (for example <c>QA-2026-014</c>), unique within a Corefinity installation.
/// Stored upper-case so that codes compare without culture or case surprises.
/// </summary>
public sealed partial record ProjectCode
{
    public const int MaxLength = 32;

    private ProjectCode(string value) => Value = value;

    public string Value { get; }

    public static ProjectCode Create(string? value)
    {
        var text = Guard.RequiredText(value, "Project code", MaxLength).ToUpperInvariant();
        return Pattern().IsMatch(text)
            ? new ProjectCode(text)
            : throw new DomainException("Project code may contain only letters, digits, '-', '_' and '.', and must start with a letter or digit.");
    }

    public override string ToString() => Value;

    [GeneratedRegex("^[A-Z0-9][A-Z0-9._-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
