using Corefinity.Domain.Common;
using Corefinity.Domain.EngineeringEntities;

namespace Corefinity.Domain.Models;

/// <summary>How Revit stores a parameter value. Mirrors Revit's StorageType.</summary>
public enum ModelParameterStorage
{
    None = 0,
    Text = 1,
    WholeNumber = 2,
    Number = 3,
    ElementReference = 4,
}

/// <summary>
/// The state of a model's elements as read by the add-in at one moment. Immutable once imported: it is evidence of
/// what the model said, used to prepare operations and to detect stale state.
/// </summary>
public sealed class ModelSnapshot : Entity<ModelSnapshotId>
{
    public const int HostMaxLength = 200;
    public const int CategoriesMaxLength = 2000;
    public const int ImportedByMaxLength = 200;

    private readonly List<SnapshotElement> _elements = [];

    private ModelSnapshot(ModelSnapshotId id)
        : base(id)
    {
        ModelTitle = null!;
        ContentHash = null!;
        HostVersion = null!;
        Categories = null!;
        ImportedBy = null!;
    }

    public ProjectId ProjectId { get; private set; }

    public RevitModelId RevitModelId { get; private set; }

    /// <summary>The snapshot package id; importing the same package twice is refused.</summary>
    public Guid PackageId { get; private set; }

    public string ContentHash { get; private set; }

    public DateTimeOffset CapturedAtUtc { get; private set; }

    public DateTimeOffset ImportedAtUtc { get; private set; }

    public string ImportedBy { get; private set; }

    public string HostVersion { get; private set; }

    public string ModelTitle { get; private set; }

    public string? ModelPathName { get; private set; }

    public bool IsWorkshared { get; private set; }

    public Guid? VersionGuid { get; private set; }

    public int? NumberOfSaves { get; private set; }

    /// <summary>Comma-separated Revit category names that were read.</summary>
    public string Categories { get; private set; }

    public int ElementCount { get; private set; }

    public IReadOnlyList<SnapshotElement> Elements => _elements;

    public static ModelSnapshot Capture(
        RevitModel model,
        Guid packageId,
        string contentHash,
        DateTimeOffset capturedAtUtc,
        DateTimeOffset importedAtUtc,
        string importedBy,
        string hostVersion,
        string modelTitle,
        string? modelPathName,
        bool isWorkshared,
        Guid? versionGuid,
        int? numberOfSaves,
        IEnumerable<string> categories,
        IEnumerable<SnapshotElementData> elements)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(elements);
        if (packageId == Guid.Empty)
        {
            throw new DomainException("A snapshot needs its package id.");
        }

        var snapshot = new ModelSnapshot(ModelSnapshotId.New())
        {
            ProjectId = model.ProjectId,
            RevitModelId = model.Id,
            PackageId = packageId,
            ContentHash = Guard.RequiredText(contentHash, "Content hash", 64),
            CapturedAtUtc = Guard.Utc(capturedAtUtc, "Capture time"),
            ImportedAtUtc = Guard.Utc(importedAtUtc, "Import time"),
            ImportedBy = Guard.RequiredText(importedBy, "Imported by", ImportedByMaxLength),
            HostVersion = Guard.RequiredText(hostVersion, "Revit version", HostMaxLength),
            ModelTitle = Guard.RequiredText(modelTitle, "Model title", RevitModel.TitleMaxLength),
            ModelPathName = Guard.OptionalText(modelPathName, "Model path", RevitModel.PathMaxLength),
            IsWorkshared = isWorkshared,
            VersionGuid = versionGuid,
            NumberOfSaves = numberOfSaves,
            Categories = Guard.RequiredText(string.Join(", ", categories), "Categories", CategoriesMaxLength),
        };

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var data in elements)
        {
            if (!seen.Add(data.UniqueId))
            {
                throw new DomainException($"Element {data.UniqueId} appears twice in the snapshot.");
            }

            snapshot._elements.Add(new SnapshotElement(snapshot.Id, data));
        }

        snapshot.ElementCount = snapshot._elements.Count;
        return snapshot;
    }

    public SnapshotElement? FindElement(string uniqueId) => _elements.FirstOrDefault(e => e.UniqueId == uniqueId);
}

public sealed record SnapshotElementData(
    string UniqueId,
    long ElementId,
    string Category,
    string? FamilyName,
    string? TypeName,
    string? Mark,
    IReadOnlyList<SnapshotParameter> Parameters);

/// <summary>An element as it was in a snapshot.</summary>
public sealed class SnapshotElement : Entity<SnapshotElementId>
{
    public const int UniqueIdMaxLength = 100;
    public const int NameMaxLength = 256;

    private readonly List<SnapshotParameter> _parameters = [];

    internal SnapshotElement(ModelSnapshotId snapshotId, SnapshotElementData data)
        : base(SnapshotElementId.New())
    {
        ArgumentNullException.ThrowIfNull(data);
        ModelSnapshotId = snapshotId;
        UniqueId = Guard.RequiredText(data.UniqueId, "Element UniqueId", UniqueIdMaxLength);
        ElementId = data.ElementId;
        Category = Guard.RequiredText(data.Category, "Category", NameMaxLength);
        FamilyName = Guard.OptionalText(data.FamilyName, "Family", NameMaxLength);
        TypeName = Guard.OptionalText(data.TypeName, "Type", NameMaxLength);
        Mark = Guard.OptionalText(data.Mark, "Mark", NameMaxLength);
        NormalizedMark = NormalizeMark(Mark);
        if (data.Parameters.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != data.Parameters.Count)
        {
            // Revit allows two parameters with one name; they cannot be targeted safely by name, so keep neither value.
            _parameters.AddRange(data.Parameters.GroupBy(p => p.Name, StringComparer.Ordinal)
                .Select(g => g.Count() == 1 ? g.Single() : g.First() with { Value = null, IsAmbiguous = true }));
        }
        else
        {
            _parameters.AddRange(data.Parameters);
        }
    }

    private SnapshotElement()
        : base(default)
    {
        UniqueId = null!;
        Category = null!;
    }

    public ModelSnapshotId ModelSnapshotId { get; private set; }

    public string UniqueId { get; private set; }

    public long ElementId { get; private set; }

    public string Category { get; private set; }

    public string? FamilyName { get; private set; }

    public string? TypeName { get; private set; }

    public string? Mark { get; private set; }

    /// <summary>The Mark normalized like an <see cref="EntityTag"/>, for matching; null when the Mark is empty or not a valid tag.</summary>
    public string? NormalizedMark { get; private set; }

    public IReadOnlyList<SnapshotParameter> Parameters => _parameters;

    public SnapshotParameter? FindParameter(string name) => _parameters.FirstOrDefault(p => p.Name == name);

    public static string? NormalizeMark(string? mark)
    {
        if (string.IsNullOrWhiteSpace(mark) || mark.Trim().Length > EntityTag.MaxLength)
        {
            return null;
        }

        return EntityTag.Create(mark).Normalized;
    }
}

/// <summary>A parameter value as Revit displayed it. <see cref="IsAmbiguous"/> marks a name used by more than one parameter.</summary>
public sealed record SnapshotParameter(
    string Name,
    ModelParameterStorage Storage,
    string? Value,
    bool IsReadOnly,
    bool IsShared,
    bool IsBuiltIn,
    bool IsAmbiguous = false)
{
    public const int ValueMaxLength = 4000;

    /// <summary>Whether Corefinity may ever write it: a writable, unambiguous text project or shared parameter.</summary>
    public bool IsWritableText => Storage == ModelParameterStorage.Text && !IsReadOnly && !IsBuiltIn && !IsAmbiguous;
}
