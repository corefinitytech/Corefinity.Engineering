using Corefinity.Domain.Common;

namespace Corefinity.Domain.HvacBuild;

public enum BuildPlanStatus
{
    /// <summary>Made from a drawing; can be reviewed, approved or discarded.</summary>
    Draft = 1,

    /// <summary>An engineer approved it; it can be sent to Revit.</summary>
    Approved = 2,

    /// <summary>The build package is in the exchange folder; waiting for Revit's result.</summary>
    Sent = 3,

    /// <summary>Revit built every item and read it back.</summary>
    Completed = 4,

    /// <summary>Revit committed the build, but some items were not built or not read back as requested.</summary>
    PartiallyCompleted = 5,

    /// <summary>Revit refused the package before changing anything (missing level, family type, duct type…).</summary>
    Rejected = 6,

    /// <summary>The transaction failed; nothing was changed.</summary>
    Failed = 7,

    /// <summary>Set aside by an engineer without sending.</summary>
    Discarded = 8,
}

public enum BuildItemStatus
{
    Planned = 1,
    Built = 2,
    NotBuilt = 3,
}

/// <summary>
/// What the HVAC builder will make in one Revit model from one drawing (D-030): the items, where, of which type, and
/// what Revit reported. An engineer approves the whole plan before it is sent; Revit builds it in one transaction or
/// not at all. A plan is never resent: make a new plan from the drawing instead.
/// </summary>
public sealed class BuildPlan : Entity<BuildPlanId>
{
    public const int NameMaxLength = 260;
    public const int ByMaxLength = 200;
    public const int MessageMaxLength = 8000;
    public const int MaxItems = 2000;

    private readonly List<BuildItem> _items = [];

    private BuildPlan(BuildPlanId id)
        : base(id)
    {
        DrawingName = null!;
        DrawingHash = null!;
        LevelName = null!;
        CreatedBy = null!;
    }

    public ProjectId ProjectId { get; private set; }

    public RevitModelId RevitModelId { get; private set; }

    public string DrawingName { get; private set; }

    /// <summary>SHA-256 of the drawing file the plan was made from.</summary>
    public string DrawingHash { get; private set; }

    public string LevelName { get; private set; }

    /// <summary>Where the drawing's origin goes in the model, in millimetres from the model's internal origin.</summary>
    public double OriginXMm { get; private set; }

    public double OriginYMm { get; private set; }

    /// <summary>Set for a design from a linked building: Revit creates the level at this elevation if it is missing.</summary>
    public double? LevelElevationMm { get; private set; }

    public BuildPlanStatus Status { get; private set; }

    public string CreatedBy { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public string? ApprovedBy { get; private set; }

    public DateTimeOffset? ApprovedAtUtc { get; private set; }

    public Guid? PackageId { get; private set; }

    public DateTimeOffset? SentAtUtc { get; private set; }

    public string? ResultMessage { get; private set; }

    public DateTimeOffset? ResultAtUtc { get; private set; }

    public IReadOnlyList<BuildItem> Items => _items;

    public static BuildPlan Create(
        ProjectId projectId,
        RevitModelId modelId,
        string drawingName,
        string drawingHash,
        string levelName,
        double originXMm,
        double originYMm,
        IEnumerable<BuildItem> items,
        string createdBy,
        DateTimeOffset at,
        double? levelElevationMm = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        var plan = new BuildPlan(BuildPlanId.New())
        {
            ProjectId = projectId,
            RevitModelId = modelId,
            DrawingName = Guard.RequiredText(drawingName, "Drawing name", NameMaxLength),
            DrawingHash = Guard.RequiredText(drawingHash, "Drawing hash", 64),
            LevelName = Guard.RequiredText(levelName, "Level", BuildRule.NameMaxLength),
            OriginXMm = Finite(originXMm, "Origin X"),
            OriginYMm = Finite(originYMm, "Origin Y"),
            LevelElevationMm = levelElevationMm is { } elevation ? Finite(elevation, "Level elevation") : null,
            Status = BuildPlanStatus.Draft,
            CreatedBy = Guard.RequiredText(createdBy, "Created by", ByMaxLength),
            CreatedAtUtc = Guard.Utc(at, "Creation time"),
        };
        plan._items.AddRange(items);
        if (plan._items.Count is 0 or > MaxItems)
        {
            throw new DomainException($"A build plan needs 1 to {MaxItems} items. Check the rules match blocks and layers on the drawing.");
        }

        if (plan._items.Select(i => i.ItemId).Distinct().Count() != plan._items.Count)
        {
            throw new DomainException("An item appears twice in the plan.");
        }

        return plan;
    }

    public void Approve(string by, DateTimeOffset at)
    {
        Require(BuildPlanStatus.Draft, "approved");
        ApprovedBy = Guard.RequiredText(by, "Approved by", ByMaxLength);
        ApprovedAtUtc = Guard.Utc(at, "Approval time");
        Status = BuildPlanStatus.Approved;
    }

    public void Discard()
    {
        if (Status is not (BuildPlanStatus.Draft or BuildPlanStatus.Approved))
        {
            throw new DomainException("Only a plan that has not been sent can be discarded.");
        }

        Status = BuildPlanStatus.Discarded;
    }

    public void MarkSent(Guid packageId, DateTimeOffset at)
    {
        Require(BuildPlanStatus.Approved, "sent");
        if (packageId == Guid.Empty)
        {
            throw new DomainException("A package id is required.");
        }

        PackageId = packageId;
        SentAtUtc = Guard.Utc(at, "Send time");
        Status = BuildPlanStatus.Sent;
    }

    /// <summary>Records Revit's result. Items not named in the result are marked not built.</summary>
    public void ApplyResult(BuildPlanStatus outcome, string message, IReadOnlyDictionary<Guid, (bool Built, string? UniqueId, string? Message)> items, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(items);
        Require(BuildPlanStatus.Sent, "given a result");
        if (outcome is not (BuildPlanStatus.Completed or BuildPlanStatus.PartiallyCompleted or BuildPlanStatus.Rejected or BuildPlanStatus.Failed))
        {
            throw new DomainException("Not a result status.");
        }

        foreach (var item in _items)
        {
            if (items.TryGetValue(item.ItemId, out var result))
            {
                item.SetResult(result.Built && outcome is BuildPlanStatus.Completed or BuildPlanStatus.PartiallyCompleted, result.UniqueId, result.Message);
            }
            else
            {
                item.SetResult(false, null, "Not in Revit's result.");
            }
        }

        Status = outcome;
        ResultMessage = Guard.RequiredText(message, "Result message", MessageMaxLength);
        ResultAtUtc = Guard.Utc(at, "Result time");
    }

    private void Require(BuildPlanStatus expected, string verb)
    {
        if (Status != expected)
        {
            throw new DomainException($"This plan is {Status}; only a {expected} plan can be {verb}.");
        }
    }

    private static double Finite(double value, string field) =>
        double.IsFinite(value) && Math.Abs(value) <= 10_000_000 ? Math.Round(value, 3) : throw new DomainException($"{field} must be within 10 km.");
}

/// <summary>
/// One element to build. Equipment and air terminals use <see cref="X"/>, <see cref="Y"/> and the rotation; a duct
/// runs from (<see cref="X"/>, <see cref="Y"/>) to (<see cref="X2"/>, <see cref="Y2"/>). Millimetres, drawing frame.
/// </summary>
public sealed class BuildItem
{
    public const int TagMaxLength = 64;
    public const int MessageMaxLength = 2000;

    private BuildItem()
    {
        Source = null!;
        TypeName = null!;
    }

    public Guid ItemId { get; private set; }

    public int Sequence { get; private set; }

    public BuildElementKind Kind { get; private set; }

    public string? Tag { get; private set; }

    /// <summary>The block or layer it came from.</summary>
    public string Source { get; private set; }

    public string? FamilyName { get; private set; }

    public string TypeName { get; private set; }

    public string? SystemTypeName { get; private set; }

    public double X { get; private set; }

    public double Y { get; private set; }

    public double? X2 { get; private set; }

    public double? Y2 { get; private set; }

    public double OffsetMm { get; private set; }

    public double RotationDegrees { get; private set; }

    public double? WidthMm { get; private set; }

    public double? HeightMm { get; private set; }

    public double? DiameterMm { get; private set; }

    /// <summary>
    /// For a vertical duct (a riser): the height of its top end above the plan's level, mm; its bottom end is at
    /// <see cref="OffsetMm"/> and both ends share (<see cref="X"/>, <see cref="Y"/>). Null for a horizontal duct.
    /// </summary>
    public double? TopOffsetMm { get; private set; }

    public BuildItemStatus Status { get; private set; }

    public string? ElementUniqueId { get; private set; }

    public string? Message { get; private set; }

    public double? LengthMm => TopOffsetMm is { } top ? Math.Abs(top - OffsetMm)
        : X2 is { } x2 && Y2 is { } y2 ? Math.Sqrt(((x2 - X) * (x2 - X)) + ((y2 - Y) * (y2 - Y))) : null;

    public static BuildItem Instance(int sequence, BuildRule rule, string? tag, double x, double y, double rotationDegrees)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (rule.Kind == BuildElementKind.Duct)
        {
            throw new DomainException("A duct rule makes ducts, not instances.");
        }

        return new BuildItem
        {
            ItemId = Guid.NewGuid(),
            Sequence = sequence,
            Kind = rule.Kind,
            Tag = Guard.OptionalText(tag, "Tag", TagMaxLength),
            Source = rule.Source,
            FamilyName = rule.FamilyName,
            TypeName = rule.TypeName,
            X = Math.Round(x, 3),
            Y = Math.Round(y, 3),
            OffsetMm = rule.OffsetMm,
            RotationDegrees = Math.Round(((rotationDegrees % 360) + 360) % 360, 6),
            Status = BuildItemStatus.Planned,
        };
    }

    /// <summary>An item made by the HVAC designer rather than from a drawing rule.</summary>
    public static BuildItem Designed(
        int sequence,
        BuildElementKind kind,
        string? tag,
        string source,
        string? familyName,
        string typeName,
        string? systemTypeName,
        double x,
        double y,
        double? x2,
        double? y2,
        double offsetMm,
        double rotationDegrees,
        double? widthMm,
        double? heightMm,
        double? topOffsetMm = null)
    {
        var vertical = kind == BuildElementKind.Duct && topOffsetMm is { } top && Math.Abs(top - offsetMm) >= 1;
        if (kind == BuildElementKind.Duct && !vertical && (x2 is null || y2 is null || Math.Abs(x2.Value - x) + Math.Abs(y2.Value - y) < 1))
        {
            throw new DomainException("A duct needs two different end points.");
        }

        if (vertical && (x2 is null || y2 is null || Math.Abs(x2.Value - x) + Math.Abs(y2.Value - y) >= 1))
        {
            throw new DomainException("A riser's two ends share one point in plan.");
        }

        if (kind != BuildElementKind.Duct && string.IsNullOrWhiteSpace(familyName))
        {
            throw new DomainException("Equipment and air terminals need a family.");
        }

        return new BuildItem
        {
            ItemId = Guid.NewGuid(),
            Sequence = sequence,
            Kind = kind,
            Tag = Guard.OptionalText(tag, "Tag", TagMaxLength),
            Source = Guard.RequiredText(source, "Source", BuildRule.NameMaxLength),
            FamilyName = kind == BuildElementKind.Duct ? null : familyName,
            TypeName = Guard.RequiredText(typeName, "Type", BuildRule.NameMaxLength),
            SystemTypeName = kind == BuildElementKind.Duct ? systemTypeName : null,
            X = Math.Round(x, 3),
            Y = Math.Round(y, 3),
            X2 = kind == BuildElementKind.Duct ? Math.Round(x2!.Value, 3) : null,
            Y2 = kind == BuildElementKind.Duct ? Math.Round(y2!.Value, 3) : null,
            OffsetMm = Math.Round(offsetMm, 1),
            RotationDegrees = Math.Round(((rotationDegrees % 360) + 360) % 360, 6),
            WidthMm = kind == BuildElementKind.Duct ? widthMm : null,
            HeightMm = kind == BuildElementKind.Duct ? heightMm : null,
            TopOffsetMm = vertical ? Math.Round(topOffsetMm!.Value, 1) : null,
            Status = BuildItemStatus.Planned,
        };
    }

    public static BuildItem Duct(int sequence, BuildRule rule, string? tag, double x1, double y1, double x2, double y2)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (rule.Kind != BuildElementKind.Duct)
        {
            throw new DomainException("Only a duct rule makes ducts.");
        }

        if (Math.Abs(x2 - x1) + Math.Abs(y2 - y1) < 1)
        {
            throw new DomainException("A duct needs two different end points.");
        }

        return new BuildItem
        {
            ItemId = Guid.NewGuid(),
            Sequence = sequence,
            Kind = BuildElementKind.Duct,
            Tag = Guard.OptionalText(tag, "Tag", TagMaxLength),
            Source = rule.Source,
            TypeName = rule.TypeName,
            SystemTypeName = rule.SystemTypeName,
            X = Math.Round(x1, 3),
            Y = Math.Round(y1, 3),
            X2 = Math.Round(x2, 3),
            Y2 = Math.Round(y2, 3),
            OffsetMm = rule.OffsetMm,
            WidthMm = rule.WidthMm,
            HeightMm = rule.HeightMm,
            DiameterMm = rule.DiameterMm,
            Status = BuildItemStatus.Planned,
        };
    }

    internal void SetResult(bool built, string? uniqueId, string? message)
    {
        Status = built ? BuildItemStatus.Built : BuildItemStatus.NotBuilt;
        ElementUniqueId = built ? Guard.OptionalText(uniqueId, "Element id", 100) : null;
        Message = Guard.OptionalText(message is { Length: > MessageMaxLength } ? message[..MessageMaxLength] : message, "Message", MessageMaxLength);
    }
}
