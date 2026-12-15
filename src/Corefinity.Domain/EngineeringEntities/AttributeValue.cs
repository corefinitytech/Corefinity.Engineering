using System.Globalization;

using Corefinity.Domain.Common;

namespace Corefinity.Domain.EngineeringEntities;

/// <summary>
/// A typed attribute value: text, a number with an optional unit, or a boolean.
/// </summary>
/// <remarks>
/// Values are typed rather than free-form JSON (master specification §8) so that comparisons are exact:
/// <c>5000 L/s</c> equals <c>5000.0 L/s</c> but not <c>5000 m3/h</c>. Unit conversion is intentionally not done:
/// a value in a different unit is a different value until an engineer decides otherwise.
/// </remarks>
public sealed record AttributeValue
{
    public const int TextMaxLength = 1000;
    public const int UnitMaxLength = 32;

    private AttributeValue(AttributeValueKind kind, string? text, decimal? number, bool? boolean, string? unit)
    {
        Kind = kind;
        Text = text;
        Number = number;
        Boolean = boolean;
        Unit = unit;
    }

    public AttributeValueKind Kind { get; }

    public string? Text { get; }

    public decimal? Number { get; }

    public bool? Boolean { get; }

    /// <summary>Unit symbol for numbers, as written in the source (for example <c>L/s</c>). Null when unitless.</summary>
    public string? Unit { get; }

    public static AttributeValue FromText(string? text) =>
        new(AttributeValueKind.Text, Guard.RequiredText(text, "Text value", TextMaxLength), null, null, null);

    public static AttributeValue FromNumber(decimal number, string? unit) =>
        new(AttributeValueKind.Number, null, number, null, Guard.OptionalText(unit, "Unit", UnitMaxLength));

    public static AttributeValue FromBoolean(bool value) =>
        new(AttributeValueKind.Boolean, null, null, value, null);

    /// <summary>Re-creates a value from stored columns, validating that they are consistent.</summary>
    public static AttributeValue Restore(AttributeValueKind kind, string? text, decimal? number, bool? boolean, string? unit) =>
        kind switch
        {
            AttributeValueKind.Text when number is null && boolean is null && unit is null => FromText(text),
            AttributeValueKind.Number when number is not null && text is null && boolean is null => FromNumber(number.Value, unit),
            AttributeValueKind.Boolean when boolean is not null && text is null && number is null && unit is null => FromBoolean(boolean.Value),
            _ => throw new DomainException($"Stored attribute value is inconsistent with its kind '{kind}'."),
        };

    /// <summary>Invariant, unit-qualified text such as <c>5000 L/s</c>, used for display and comparison reports.</summary>
    public override string ToString() => Kind switch
    {
        AttributeValueKind.Text => Text!,
        AttributeValueKind.Number => Unit is null
            ? Number!.Value.ToString("G29", CultureInfo.InvariantCulture)
            : $"{Number!.Value.ToString("G29", CultureInfo.InvariantCulture)} {Unit}",
        AttributeValueKind.Boolean => Boolean!.Value ? "true" : "false",
        _ => string.Empty,
    };
}
