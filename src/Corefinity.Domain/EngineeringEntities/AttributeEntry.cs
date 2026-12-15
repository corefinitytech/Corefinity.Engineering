namespace Corefinity.Domain.EngineeringEntities;

/// <summary>A named, typed value held by an <see cref="EngineeringEntity"/>.</summary>
public sealed class AttributeEntry
{
    internal AttributeEntry(AttributeKey key, AttributeValue value, DateTimeOffset updatedAtUtc)
    {
        Key = key;
        Value = value;
        UpdatedAtUtc = updatedAtUtc;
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

    internal void Update(AttributeValue value, DateTimeOffset updatedAtUtc)
    {
        Value = value;
        UpdatedAtUtc = updatedAtUtc;
    }
}
