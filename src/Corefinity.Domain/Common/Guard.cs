namespace Corefinity.Domain.Common;

/// <summary>Invariant checks that raise <see cref="DomainException"/> with consistent messages.</summary>
public static class Guard
{
    /// <summary>Returns the trimmed value; rejects null, blank or over-long text.</summary>
    public static string RequiredText(string? value, string fieldName, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainException($"{fieldName} is required.");
        }

        var trimmed = value.Trim();
        return trimmed.Length > maxLength
            ? throw new DomainException($"{fieldName} must be at most {maxLength} characters.")
            : trimmed;
    }

    /// <summary>Returns the trimmed value, or null for null/blank input; rejects over-long text.</summary>
    public static string? OptionalText(string? value, string fieldName, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length > maxLength
            ? throw new DomainException($"{fieldName} must be at most {maxLength} characters.")
            : trimmed;
    }

    /// <summary>Rejects timestamps that are unset or not expressed in UTC.</summary>
    public static DateTimeOffset Utc(DateTimeOffset value, string fieldName) =>
        value == default
            ? throw new DomainException($"{fieldName} is required.")
            : value.Offset != TimeSpan.Zero
                ? throw new DomainException($"{fieldName} must be expressed in UTC.")
                : value;

    public static int Positive(int value, string fieldName) =>
        value < 1 ? throw new DomainException($"{fieldName} must be 1 or greater.") : value;

    public static int NonNegative(int value, string fieldName) =>
        value < 0 ? throw new DomainException($"{fieldName} must not be negative.") : value;

    public static T Defined<T>(T value, string fieldName)
        where T : struct, Enum =>
        Enum.IsDefined(value) ? value : throw new DomainException($"{fieldName} has an unsupported value '{value}'.");
}
