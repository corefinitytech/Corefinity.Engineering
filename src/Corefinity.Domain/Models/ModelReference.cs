using Corefinity.Domain.Common;

namespace Corefinity.Domain.Models;

public enum ModelReferenceStatus
{
    /// <summary>The element was present in the latest snapshot.</summary>
    Active = 1,

    /// <summary>The element was absent from a later snapshot; operations against it are blocked.</summary>
    Missing = 2,

    /// <summary>An engineer removed the link. Kept for history.</summary>
    Unlinked = 3,
}

public enum ModelMatchMethod
{
    /// <summary>The element's Mark equals the entity tag (normalized) and no other element shares it. Confirmed by an engineer.</summary>
    MarkEqualsTag = 1,

    /// <summary>Chosen by an engineer.</summary>
    Manual = 2,
}

/// <summary>
/// Links an engineering entity to one element of one Revit model (master specification §8 "ModelReference").
/// A UniqueId is meaningful only together with its model, so both are always stored.
/// </summary>
public sealed class ModelReference : Entity<ModelReferenceId>
{
    public const int ByMaxLength = 200;

    private ModelReference(ModelReferenceId id)
        : base(id)
    {
        ElementUniqueId = null!;
        LinkedBy = null!;
    }

    public ProjectId ProjectId { get; private set; }

    public EngineeringEntityId EngineeringEntityId { get; private set; }

    public RevitModelId RevitModelId { get; private set; }

    public string ElementUniqueId { get; private set; }

    /// <summary>Last ElementId seen. Informational: ElementIds can change, UniqueIds identify.</summary>
    public long ElementId { get; private set; }

    public ModelMatchMethod MatchMethod { get; private set; }

    public ModelReferenceStatus Status { get; private set; }

    public string LinkedBy { get; private set; }

    public DateTimeOffset LinkedAtUtc { get; private set; }

    public ModelSnapshotId LastCheckedSnapshotId { get; private set; }

    public DateTimeOffset LastCheckedAtUtc { get; private set; }

    public string? UnlinkedBy { get; private set; }

    public DateTimeOffset? UnlinkedAtUtc { get; private set; }

    public bool IsLinked => Status != ModelReferenceStatus.Unlinked;

    public static ModelReference Link(
        ProjectId projectId,
        EngineeringEntityId entityId,
        ModelSnapshot snapshot,
        SnapshotElement element,
        ModelMatchMethod method,
        string linkedBy,
        DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(element);
        if (snapshot.ProjectId != projectId || element.ModelSnapshotId != snapshot.Id)
        {
            throw new DomainException("The element is not from this project's snapshot.");
        }

        var time = Guard.Utc(at, "Link time");
        return new ModelReference(ModelReferenceId.New())
        {
            ProjectId = projectId,
            EngineeringEntityId = entityId,
            RevitModelId = snapshot.RevitModelId,
            ElementUniqueId = element.UniqueId,
            ElementId = element.ElementId,
            MatchMethod = Guard.Defined(method, "Match method"),
            Status = ModelReferenceStatus.Active,
            LinkedBy = Guard.RequiredText(linkedBy, "Linked by", ByMaxLength),
            LinkedAtUtc = time,
            LastCheckedSnapshotId = snapshot.Id,
            LastCheckedAtUtc = snapshot.CapturedAtUtc,
        };
    }

    /// <summary>Checks the link against a newer snapshot: present → Active, absent → Missing. Older snapshots are ignored.</summary>
    public void CheckAgainst(ModelSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (!IsLinked || snapshot.RevitModelId != RevitModelId || snapshot.CapturedAtUtc < LastCheckedAtUtc)
        {
            return;
        }

        var element = snapshot.FindElement(ElementUniqueId);
        Status = element is null ? ModelReferenceStatus.Missing : ModelReferenceStatus.Active;
        if (element is not null)
        {
            ElementId = element.ElementId;
        }

        LastCheckedSnapshotId = snapshot.Id;
        LastCheckedAtUtc = snapshot.CapturedAtUtc;
    }

    public void Unlink(string by, DateTimeOffset at)
    {
        if (!IsLinked)
        {
            throw new DomainException("This link was already removed.");
        }

        UnlinkedBy = Guard.RequiredText(by, "Unlinked by", ByMaxLength);
        UnlinkedAtUtc = Guard.Utc(at, "Unlink time");
        Status = ModelReferenceStatus.Unlinked;
    }
}
