using Corefinity.Domain.Common;

namespace Corefinity.Domain.EngineeringEntities;

/// <summary>
/// A project object of any discipline (equipment, valve, duct, structural member, space, …).
/// </summary>
/// <remarks>
/// Every entity has the same identity and classification fields; discipline-specific data lives in typed
/// <see cref="AttributeEntry"/>s keyed by configurable <see cref="AttributeKey"/>s, so new disciplines need
/// configuration rather than new tables (master specification §8). Classification is free text so that each
/// customer's taxonomy can be used without changing code.
/// </remarks>
public sealed class EngineeringEntity : Entity<EngineeringEntityId>
{
    public const int CategoryMaxLength = 100;
    public const int TypeNameMaxLength = 200;
    public const int DescriptionMaxLength = 1000;

    private readonly List<AttributeEntry> _attributes = [];

    private EngineeringEntity(EngineeringEntityId id, ProjectId projectId, EntityTag tag, string category, DateTimeOffset createdAtUtc)
        : base(id)
    {
        ProjectId = projectId;
        Tag = tag;
        NormalizedTag = tag.Normalized;
        Category = category;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = createdAtUtc;
    }

    public ProjectId ProjectId { get; private set; }

    public EntityTag Tag { get; private set; }

    /// <summary>The tag's normalized form, held separately so persistence can enforce uniqueness per project.</summary>
    public string NormalizedTag { get; private set; }

    /// <summary>Broad classification, for example <c>Equipment</c> or <c>Valve</c>.</summary>
    public string Category { get; private set; }

    /// <summary>Narrower type within the category, for example <c>Air Handling Unit</c>.</summary>
    public string? TypeName { get; private set; }

    public string? Description { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public IReadOnlyList<AttributeEntry> Attributes => _attributes;

    public static EngineeringEntity Create(
        ProjectId projectId,
        EntityTag tag,
        string category,
        string? typeName,
        string? description,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(tag);
        return new EngineeringEntity(
            EngineeringEntityId.New(),
            projectId,
            tag,
            Guard.RequiredText(category, "Category", CategoryMaxLength),
            Guard.Utc(nowUtc, "Creation time"))
        {
            TypeName = Guard.OptionalText(typeName, "Type name", TypeNameMaxLength),
            Description = Guard.OptionalText(description, "Description", DescriptionMaxLength),
        };
    }

    public void Classify(string category, string? typeName, DateTimeOffset nowUtc)
    {
        Category = Guard.RequiredText(category, "Category", CategoryMaxLength);
        TypeName = Guard.OptionalText(typeName, "Type name", TypeNameMaxLength);
        Touch(nowUtc);
    }

    public AttributeEntry? FindAttribute(AttributeKey key) => _attributes.FirstOrDefault(a => a.Key == key);

    /// <summary>Adds or replaces the value of an attribute. Returns the attribute.</summary>
    public AttributeEntry SetAttribute(AttributeKey key, AttributeValue value, DateTimeOffset nowUtc) => SetAttribute(key, value, nowUtc, null);

    /// <summary>Adds or replaces an attribute with a value an engineer typed, recording who and why (D-029).</summary>
    public AttributeEntry SetEngineerValue(AttributeKey key, AttributeValue value, EngineerDecision decision, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(decision);
        return SetAttribute(key, value, nowUtc, decision);
    }

    private AttributeEntry SetAttribute(AttributeKey key, AttributeValue value, DateTimeOffset nowUtc, EngineerDecision? decision)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(value);
        var now = Touch(nowUtc);

        var existing = FindAttribute(key);
        if (existing is null)
        {
            existing = new AttributeEntry(key, value, now, decision);
            _attributes.Add(existing);
        }
        else
        {
            existing.Update(value, now, decision);
        }

        return existing;
    }

    public bool RemoveAttribute(AttributeKey key, DateTimeOffset nowUtc)
    {
        var existing = FindAttribute(key);
        if (existing is null)
        {
            return false;
        }

        Touch(nowUtc);
        return _attributes.Remove(existing);
    }

    private DateTimeOffset Touch(DateTimeOffset nowUtc)
    {
        var now = Guard.Utc(nowUtc, "Update time");
        if (now < UpdatedAtUtc)
        {
            throw new DomainException("Update time must not be earlier than the previous update.");
        }

        UpdatedAtUtc = now;
        return now;
    }
}
