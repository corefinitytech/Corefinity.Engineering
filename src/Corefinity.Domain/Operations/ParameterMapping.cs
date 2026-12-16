using Corefinity.Domain.Common;
using Corefinity.Domain.EngineeringEntities;

namespace Corefinity.Domain.Operations;

/// <summary>
/// Which Revit text parameter carries a confirmed attribute, per project (for example airflow → CF_Airflow). Set by an
/// engineer; nothing is written to a model for an attribute without a mapping (D-027). This is project configuration,
/// so customer-specific parameter names never appear in code.
/// </summary>
public sealed class ParameterMapping : Entity<ParameterMappingId>
{
    public const int ParameterNameMaxLength = 256;
    public const int ByMaxLength = 200;

    private ParameterMapping(ParameterMappingId id)
        : base(id)
    {
        AttributeKey = null!;
        ParameterName = null!;
        CreatedBy = null!;
    }

    public ProjectId ProjectId { get; private set; }

    public AttributeKey AttributeKey { get; private set; }

    public string ParameterName { get; private set; }

    public string CreatedBy { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static ParameterMapping Create(ProjectId projectId, AttributeKey attributeKey, string parameterName, string createdBy, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(attributeKey);
        var name = Guard.RequiredText(parameterName, "Revit parameter name", ParameterNameMaxLength);
        if (string.Equals(name, "Mark", StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException("Mark identifies elements for Corefinity; it cannot be a target parameter.");
        }

        return new ParameterMapping(ParameterMappingId.New())
        {
            ProjectId = projectId,
            AttributeKey = attributeKey,
            ParameterName = name,
            CreatedBy = Guard.RequiredText(createdBy, "Created by", ByMaxLength),
            CreatedAtUtc = Guard.Utc(at, "Creation time"),
        };
    }
}
