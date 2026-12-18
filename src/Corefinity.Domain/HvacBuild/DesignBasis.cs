using Corefinity.Domain.Common;

namespace Corefinity.Domain.HvacBuild;

/// <summary>
/// A project's HVAC design basis (D-032): the inputs and standards the design is made on, as an engineer would write
/// them in a Basis of Design — site climate, indoor conditions, space types with their ventilation and internal
/// gains, envelope, system and duct rules. Kept as the JSON the application writes; one per project, versioned on
/// every change so a design can say which basis it used.
/// </summary>
public sealed class DesignBasis : Entity<DesignBasisId>
{
    public const int ContentMaxLength = 1024 * 1024;

    private DesignBasis(DesignBasisId id)
        : base(id)
    {
        Content = null!;
        UpdatedBy = null!;
    }

    public ProjectId ProjectId { get; private set; }

    public int Revision { get; private set; }

    public string Content { get; private set; }

    public string UpdatedBy { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static DesignBasis Create(ProjectId projectId, string content, string by, DateTimeOffset at) =>
        new(DesignBasisId.New())
        {
            ProjectId = projectId,
            Revision = 1,
            Content = Guard.RequiredText(content, "Design basis", ContentMaxLength),
            UpdatedBy = Guard.RequiredText(by, "Updated by", 256),
            UpdatedAtUtc = Guard.Utc(at, "Update time"),
        };

    public void Update(string content, string by, DateTimeOffset at)
    {
        Content = Guard.RequiredText(content, "Design basis", ContentMaxLength);
        UpdatedBy = Guard.RequiredText(by, "Updated by", 256);
        UpdatedAtUtc = Guard.Utc(at, "Update time");
        Revision++;
    }
}
