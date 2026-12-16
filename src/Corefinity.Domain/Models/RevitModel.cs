using Corefinity.Domain.Common;

namespace Corefinity.Domain.Models;

/// <summary>
/// A Revit model known to a project (master specification §8 "ModelReference", §11 "Model identity"). The model is
/// identified by its document creation GUID, which survives renames and moves; title and path are kept for people.
/// The last-seen version fingerprint tells whether the model was saved since a snapshot.
/// </summary>
public sealed class RevitModel : Entity<RevitModelId>
{
    public const int TitleMaxLength = 260;
    public const int PathMaxLength = 1024;

    private RevitModel(RevitModelId id, ProjectId projectId, Guid documentCreationGuid, DateTimeOffset registeredAtUtc)
        : base(id)
    {
        ProjectId = projectId;
        DocumentCreationGuid = documentCreationGuid;
        RegisteredAtUtc = registeredAtUtc;
        Title = string.Empty;
    }

    public ProjectId ProjectId { get; private set; }

    /// <summary>Revit's Document.CreationGUID. Unique per model file lineage; the key of this record within a project.</summary>
    public Guid DocumentCreationGuid { get; private set; }

    public string Title { get; private set; }

    public string? PathName { get; private set; }

    public bool IsWorkshared { get; private set; }

    public DateTimeOffset RegisteredAtUtc { get; private set; }

    public ModelSnapshotId? LatestSnapshotId { get; private set; }

    public DateTimeOffset? LatestSnapshotAtUtc { get; private set; }

    public Guid? LatestVersionGuid { get; private set; }

    public int? LatestNumberOfSaves { get; private set; }

    public static RevitModel Register(ProjectId projectId, Guid documentCreationGuid, string title, string? pathName, bool isWorkshared, DateTimeOffset registeredAtUtc)
    {
        if (documentCreationGuid == Guid.Empty)
        {
            throw new DomainException("A Revit model needs its document creation GUID.");
        }

        var model = new RevitModel(RevitModelId.New(), projectId, documentCreationGuid, Guard.Utc(registeredAtUtc, "Registration time"));
        model.Describe(title, pathName, isWorkshared);
        return model;
    }

    /// <summary>Records the identity details seen in a newer snapshot (the title or path may change; the GUID cannot).</summary>
    public void RecordSnapshot(ModelSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.RevitModelId != Id)
        {
            throw new DomainException("The snapshot belongs to another model.");
        }

        if (LatestSnapshotAtUtc is { } latest && snapshot.CapturedAtUtc < latest)
        {
            return; // An older snapshot imported late does not replace the latest one.
        }

        Describe(snapshot.ModelTitle, snapshot.ModelPathName, snapshot.IsWorkshared);
        LatestSnapshotId = snapshot.Id;
        LatestSnapshotAtUtc = snapshot.CapturedAtUtc;
        LatestVersionGuid = snapshot.VersionGuid;
        LatestNumberOfSaves = snapshot.NumberOfSaves;
    }

    private void Describe(string title, string? pathName, bool isWorkshared)
    {
        Title = Guard.RequiredText(title, "Model title", TitleMaxLength);
        PathName = Guard.OptionalText(pathName, "Model path", PathMaxLength);
        IsWorkshared = isWorkshared;
    }
}
