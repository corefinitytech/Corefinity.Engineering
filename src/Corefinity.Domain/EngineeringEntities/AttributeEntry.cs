namespace Corefinity.Domain.EngineeringEntities;

/// <summary>A named, typed value held by an <see cref="EngineeringEntity"/>.</summary>
public sealed class AttributeEntry
{
    public const int SetByMaxLength = 200;
    public const int ReasonMaxLength = 2000;

    internal AttributeEntry(AttributeKey key, AttributeValue value, DateTimeOffset updatedAtUtc, EngineerDecision? decision)
    {
        Key = key;
        Value = value;
        UpdatedAtUtc = updatedAtUtc;
        SetBy = decision?.SetBy;
        Reason = decision?.Reason;
    }

    // Persistence constructor.
    private AttributeEntry()
    {
        Key = null!;
        Value = null!;
    }

    public AttributeKey Key { get; private set; }

    public AttributeValue Value { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>Set when an engineer typed the value instead of confirming one read from a document (D-029).</summary>
    public string? SetBy { get; private set; }

    /// <summary>Why the engineer typed this value. Present exactly when <see cref="SetBy"/> is.</summary>
    public string? Reason { get; private set; }

    public bool IsEngineerValue => SetBy is not null;

    internal void Update(AttributeValue value, DateTimeOffset updatedAtUtc, EngineerDecision? decision)
    {
        Value = value;
        UpdatedAtUtc = updatedAtUtc;
        SetBy = decision?.SetBy;
        Reason = decision?.Reason;
    }
}

/// <summary>Who typed a final value and why (D-029). Both are required: an unexplained value has no provenance.</summary>
public sealed record EngineerDecision
{
    public EngineerDecision(string setBy, string reason)
    {
        SetBy = Corefinity.Domain.Common.Guard.RequiredText(setBy, "Engineer", AttributeEntry.SetByMaxLength);
        Reason = Corefinity.Domain.Common.Guard.RequiredText(reason, "Reason for the final value", AttributeEntry.ReasonMaxLength);
    }

    public string SetBy { get; }

    public string Reason { get; }
}
