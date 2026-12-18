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

public readonly record struct RevitModelId : IStronglyTypedId<RevitModelId>
{
    public RevitModelId(Guid value) => Value = StronglyTypedId.Require(value, nameof(RevitModelId));

    public Guid Value { get; }

    public static RevitModelId New() => new(StronglyTypedId.NewValue());

    public static RevitModelId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}

public readonly record struct ModelSnapshotId : IStronglyTypedId<ModelSnapshotId>
{
    public ModelSnapshotId(Guid value) => Value = StronglyTypedId.Require(value, nameof(ModelSnapshotId));

    public Guid Value { get; }

    public static ModelSnapshotId New() => new(StronglyTypedId.NewValue());

    public static ModelSnapshotId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}

public readonly record struct SnapshotElementId : IStronglyTypedId<SnapshotElementId>
{
    public SnapshotElementId(Guid value) => Value = StronglyTypedId.Require(value, nameof(SnapshotElementId));

    public Guid Value { get; }

    public static SnapshotElementId New() => new(StronglyTypedId.NewValue());

    public static SnapshotElementId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}

public readonly record struct ModelReferenceId : IStronglyTypedId<ModelReferenceId>
{
    public ModelReferenceId(Guid value) => Value = StronglyTypedId.Require(value, nameof(ModelReferenceId));

    public Guid Value { get; }

    public static ModelReferenceId New() => new(StronglyTypedId.NewValue());

    public static ModelReferenceId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}

public readonly record struct ParameterMappingId : IStronglyTypedId<ParameterMappingId>
{
    public ParameterMappingId(Guid value) => Value = StronglyTypedId.Require(value, nameof(ParameterMappingId));

    public Guid Value { get; }

    public static ParameterMappingId New() => new(StronglyTypedId.NewValue());

    public static ParameterMappingId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}

public readonly record struct ModelOperationId : IStronglyTypedId<ModelOperationId>
{
    public ModelOperationId(Guid value) => Value = StronglyTypedId.Require(value, nameof(ModelOperationId));

    public Guid Value { get; }

    public static ModelOperationId New() => new(StronglyTypedId.NewValue());

    public static ModelOperationId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}

public readonly record struct ExecutionRecordId : IStronglyTypedId<ExecutionRecordId>
{
    public ExecutionRecordId(Guid value) => Value = StronglyTypedId.Require(value, nameof(ExecutionRecordId));

    public Guid Value { get; }

    public static ExecutionRecordId New() => new(StronglyTypedId.NewValue());

    public static ExecutionRecordId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}

public readonly record struct ReviewMarkId : IStronglyTypedId<ReviewMarkId>
{
    public ReviewMarkId(Guid value) => Value = StronglyTypedId.Require(value, nameof(ReviewMarkId));

    public Guid Value { get; }

    public static ReviewMarkId New() => new(StronglyTypedId.NewValue());

    public static ReviewMarkId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}

public readonly record struct BuildRuleId : IStronglyTypedId<BuildRuleId>
{
    public BuildRuleId(Guid value) => Value = StronglyTypedId.Require(value, nameof(BuildRuleId));

    public Guid Value { get; }

    public static BuildRuleId New() => new(StronglyTypedId.NewValue());

    public static BuildRuleId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}

public readonly record struct BuildPlanId : IStronglyTypedId<BuildPlanId>
{
    public BuildPlanId(Guid value) => Value = StronglyTypedId.Require(value, nameof(BuildPlanId));

    public Guid Value { get; }

    public static BuildPlanId New() => new(StronglyTypedId.NewValue());

    public static BuildPlanId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}

public readonly record struct ModelCatalogRecordId : IStronglyTypedId<ModelCatalogRecordId>
{
    public ModelCatalogRecordId(Guid value) => Value = StronglyTypedId.Require(value, nameof(ModelCatalogRecordId));

    public Guid Value { get; }

    public static ModelCatalogRecordId New() => new(StronglyTypedId.NewValue());

    public static ModelCatalogRecordId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}

public readonly record struct DesignBasisId : IStronglyTypedId<DesignBasisId>
{
    public DesignBasisId(Guid value) => Value = StronglyTypedId.Require(value, nameof(DesignBasisId));

    public Guid Value { get; }

    public static DesignBasisId New() => new(StronglyTypedId.NewValue());

    public static DesignBasisId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}
