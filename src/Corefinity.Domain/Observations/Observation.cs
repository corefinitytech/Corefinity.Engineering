using Corefinity.Domain.Common;
using Corefinity.Domain.EngineeringEntities;

namespace Corefinity.Domain.Observations;

/// <summary>
/// A claim that one or more source locations state a value for an attribute of a tagged item, for example
/// "the schedule row for AHU-01 gives an airflow of 5000 L/s" (master specification §8).
/// </summary>
/// <remarks>
/// An observation records what a producer read, with its provenance and confidence. It is immutable and never
/// changes the engineering model by itself: its value reaches an entity only through a reviewed
/// <see cref="Interpretation"/>.
/// </remarks>
public sealed class Observation : Entity<ObservationId>
{
    public const int CategoryMaxLength = 100;
    public const int TypeNameMaxLength = 200;
    public const int NoteMaxLength = 1000;
    public const int MaxSources = 20;

    private readonly List<ObservationSource> _sources = [];

    private Observation(
        ObservationId id,
        ProjectId projectId,
        ContractImportId contractImportId,
        EntityTag entityTag,
        string? entityCategory,
        string? entityTypeName,
        AttributeKey attributeKey,
        AttributeValue value,
        decimal? confidence,
        string? note,
        DateTimeOffset observedAtUtc)
        : base(id)
    {
        ProjectId = projectId;
        ContractImportId = contractImportId;
        EntityTag = entityTag;
        NormalizedTag = entityTag.Normalized;
        EntityCategory = entityCategory;
        EntityTypeName = entityTypeName;
        AttributeKey = attributeKey;
        Value = value;
        Confidence = confidence;
        Note = note;
        ObservedAtUtc = observedAtUtc;
    }

    // For EF Core materialization of owned/complex members.
    private Observation()
        : base(default)
    {
        EntityTag = null!;
        NormalizedTag = null!;
        AttributeKey = null!;
        Value = null!;
    }

    public ProjectId ProjectId { get; private set; }

    /// <summary>The package this observation arrived in.</summary>
    public ContractImportId ContractImportId { get; private set; }

    public EntityTag EntityTag { get; private set; }

    /// <summary>The tag as compared and indexed (see <see cref="EntityTag.Normalized"/>).</summary>
    public string NormalizedTag { get; private set; }

    /// <summary>Suggested classification, for example "Air Handling Unit". Free text, not a confirmed fact.</summary>
    public string? EntityCategory { get; private set; }

    public string? EntityTypeName { get; private set; }

    public AttributeKey AttributeKey { get; private set; }

    public AttributeValue Value { get; private set; }

    /// <summary>The producer's own confidence between 0 and 1, when it gave one. Informational only.</summary>
    public decimal? Confidence { get; private set; }

    public string? Note { get; private set; }

    public DateTimeOffset ObservedAtUtc { get; private set; }

    /// <summary>Where the value was read. Always at least one location.</summary>
    public IReadOnlyList<ObservationSource> Sources => _sources;

    public IReadOnlyList<SourceReferenceId> SourceReferenceIds => [.. _sources.Select(s => s.SourceReferenceId)];

    public static Observation Create(
        ProjectId projectId,
        ContractImportId contractImportId,
        EntityTag entityTag,
        string? entityCategory,
        string? entityTypeName,
        AttributeKey attributeKey,
        AttributeValue value,
        decimal? confidence,
        string? note,
        IReadOnlyCollection<SourceReferenceId> sourceReferenceIds,
        DateTimeOffset observedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(sourceReferenceIds);
        if (confidence is < 0m or > 1m)
        {
            throw new DomainException("Confidence must be between 0 and 1.");
        }

        var sources = sourceReferenceIds.Distinct().ToList();
        if (sources.Count == 0)
        {
            throw new DomainException("An observation must cite at least one source location.");
        }

        if (sources.Count > MaxSources)
        {
            throw new DomainException($"An observation may cite at most {MaxSources} source locations.");
        }

        var observation = new Observation(
            ObservationId.New(),
            projectId,
            contractImportId,
            entityTag ?? throw new DomainException("Entity tag is required."),
            Guard.OptionalText(entityCategory, "Entity category", CategoryMaxLength),
            Guard.OptionalText(entityTypeName, "Entity type", TypeNameMaxLength),
            attributeKey ?? throw new DomainException("Attribute key is required."),
            value ?? throw new DomainException("Value is required."),
            confidence,
            Guard.OptionalText(note, "Note", NoteMaxLength),
            Guard.Utc(observedAtUtc, "Observation time"));
        observation._sources.AddRange(sources.Select(id => new ObservationSource(id)));
        return observation;
    }
}

/// <summary>One cited source location of an observation.</summary>
public sealed record ObservationSource(SourceReferenceId SourceReferenceId);
