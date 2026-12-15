namespace Corefinity.Domain.Common;

// Each identifier is a separate type so that ids of different aggregates cannot be mixed up.
// They are deliberately written out (no source generator) because the pattern is tiny and explicit.

public readonly record struct ProjectId : IStronglyTypedId<ProjectId>
{
    public ProjectId(Guid value) => Value = StronglyTypedId.Require(value, nameof(ProjectId));

    public Guid Value { get; }

    public static ProjectId New() => new(StronglyTypedId.NewValue());

    public static ProjectId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}

public readonly record struct DocumentId : IStronglyTypedId<DocumentId>
{
    public DocumentId(Guid value) => Value = StronglyTypedId.Require(value, nameof(DocumentId));

    public Guid Value { get; }

    public static DocumentId New() => new(StronglyTypedId.NewValue());

    public static DocumentId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}

public readonly record struct DocumentRevisionId : IStronglyTypedId<DocumentRevisionId>
{
    public DocumentRevisionId(Guid value) => Value = StronglyTypedId.Require(value, nameof(DocumentRevisionId));

    public Guid Value { get; }

    public static DocumentRevisionId New() => new(StronglyTypedId.NewValue());

    public static DocumentRevisionId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}

public readonly record struct SourceReferenceId : IStronglyTypedId<SourceReferenceId>
{
    public SourceReferenceId(Guid value) => Value = StronglyTypedId.Require(value, nameof(SourceReferenceId));

    public Guid Value { get; }

    public static SourceReferenceId New() => new(StronglyTypedId.NewValue());

    public static SourceReferenceId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}

public readonly record struct EngineeringEntityId : IStronglyTypedId<EngineeringEntityId>
{
    public EngineeringEntityId(Guid value) => Value = StronglyTypedId.Require(value, nameof(EngineeringEntityId));

    public Guid Value { get; }

    public static EngineeringEntityId New() => new(StronglyTypedId.NewValue());

    public static EngineeringEntityId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}

public readonly record struct AuditEventId : IStronglyTypedId<AuditEventId>
{
    public AuditEventId(Guid value) => Value = StronglyTypedId.Require(value, nameof(AuditEventId));

    public Guid Value { get; }

    public static AuditEventId New() => new(StronglyTypedId.NewValue());

    public static AuditEventId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}
