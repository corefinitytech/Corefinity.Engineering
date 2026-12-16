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

public readonly record struct ContractImportId : IStronglyTypedId<ContractImportId>
{
    public ContractImportId(Guid value) => Value = StronglyTypedId.Require(value, nameof(ContractImportId));

    public Guid Value { get; }

    public static ContractImportId New() => new(StronglyTypedId.NewValue());

    public static ContractImportId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}

public readonly record struct ObservationId : IStronglyTypedId<ObservationId>
{
    public ObservationId(Guid value) => Value = StronglyTypedId.Require(value, nameof(ObservationId));

    public Guid Value { get; }

    public static ObservationId New() => new(StronglyTypedId.NewValue());

    public static ObservationId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}

public readonly record struct InterpretationId : IStronglyTypedId<InterpretationId>
{
    public InterpretationId(Guid value) => Value = StronglyTypedId.Require(value, nameof(InterpretationId));

    public Guid Value { get; }

    public static InterpretationId New() => new(StronglyTypedId.NewValue());

    public static InterpretationId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}

public readonly record struct ConflictId : IStronglyTypedId<ConflictId>
{
    public ConflictId(Guid value) => Value = StronglyTypedId.Require(value, nameof(ConflictId));

    public Guid Value { get; }

    public static ConflictId New() => new(StronglyTypedId.NewValue());

    public static ConflictId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}
