using System.Globalization;

using Corefinity.Contracts.Revit;
using Corefinity.Domain.Common;
using Corefinity.Domain.HvacBuild;

namespace Corefinity.Application.HvacBuild;

public sealed record DrawingSummary(
    string Name,
    string Units,
    IReadOnlyList<DrawingBlockSummary> Blocks,
    IReadOnlyList<DrawingLayerSummary> LineLayers,
    int TextCount,
    IReadOnlyList<string> Warnings);

public sealed record DrawingBlockSummary(string Name, string Layers, int Count, string? Attributes);

public sealed record DrawingLayerSummary(string Layer, int LineCount, double LengthMetres);

public sealed record BuildRuleView(
    BuildRuleId Id,
    BuildElementKind Kind,
    string Source,
    string? FamilyName,
    string TypeName,
    string? SystemTypeName,
    double OffsetMm,
    double? WidthMm,
    double? HeightMm,
    double? DiameterMm,
    string? TagPrefix)
{
    public string KindText => Kind switch
    {
        BuildElementKind.Equipment => "Equipment",
        BuildElementKind.AirTerminal => "Air terminal",
        _ => "Duct",
    };

    public string Target => Kind == BuildElementKind.Duct
        ? $"{TypeName} · {SystemTypeName} · {Size}"
        : $"{FamilyName} : {TypeName}";

    public string Size => DiameterMm is { } d
        ? string.Create(CultureInfo.InvariantCulture, $"Ø{d:0.#}")
        : string.Create(CultureInfo.InvariantCulture, $"{WidthMm:0.#}x{HeightMm:0.#}");

    public static BuildRuleView From(BuildRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return new BuildRuleView(rule.Id, rule.Kind, rule.Source, rule.FamilyName, rule.TypeName, rule.SystemTypeName, rule.OffsetMm,
            rule.WidthMm, rule.HeightMm, rule.DiameterMm, rule.TagPrefix);
    }

    public string Describe() => string.Create(CultureInfo.InvariantCulture,
        $"{(Kind == BuildElementKind.Duct ? "layer" : "block")} '{Source}' → {KindText} {Target}, {OffsetMm:0.#} mm above the level");
}

public sealed record CatalogView(
    DateTimeOffset CapturedAtUtc,
    IReadOnlyList<string> Levels,
    IReadOnlyList<CatalogFamilyType> FamilyTypes,
    IReadOnlyList<CatalogDuctType> DuctTypes,
    IReadOnlyList<string> DuctSystemTypes);

public sealed record CreatePlanRequest(ProjectId ProjectId, string DrawingPath, RevitModelId ModelId, string LevelName, double OriginXMm, double OriginYMm);

public sealed record CreatePlanOutcome(BuildPlanId PlanId, string Summary, IReadOnlyList<string> Notes);

/// <summary>A project's design basis and which saved revision it is (0 = the default, never saved).</summary>
public sealed record DesignBasisView(HvacDesign.DesignBasisDocument Document, int Revision, string? UpdatedBy, DateTimeOffset? UpdatedAtUtc);

public sealed record DesignOutcome(string Summary, IReadOnlyList<HvacDesign.RoomDesign> Rooms, IReadOnlyList<string> Notes, IReadOnlyList<BuildPlanId> PlanIds)
{
    /// <summary>The design checked against its standards.</summary>
    public IReadOnlyList<HvacDesign.DesignCheck> Checks { get; init; } = [];
}

public sealed record BuildPlanView(
    BuildPlanId Id,
    string DrawingName,
    string ModelTitle,
    string LevelName,
    BuildPlanStatus Status,
    string Contents,
    string CreatedBy,
    DateTimeOffset CreatedAtUtc,
    string? ApprovedBy,
    string? ResultMessage)
{
    public bool CanApprove => Status == BuildPlanStatus.Draft;

    public bool CanSend => Status == BuildPlanStatus.Approved;

    public bool CanDiscard => Status is BuildPlanStatus.Draft or BuildPlanStatus.Approved;
}

public sealed record BuildItemView(
    int Sequence,
    string Kind,
    string? Tag,
    string Source,
    string Type,
    string Location,
    string Status,
    string? ElementUniqueId,
    string? Message)
{
    public static BuildItemView From(BuildItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var kind = item.Kind switch
        {
            BuildElementKind.Equipment => "Equipment",
            BuildElementKind.AirTerminal => "Air terminal",
            _ => "Duct",
        };
        var type = item.Kind == BuildElementKind.Duct
            ? $"{item.TypeName} · {item.SystemTypeName} · " + (item.DiameterMm is { } d
                ? string.Create(CultureInfo.InvariantCulture, $"Ø{d:0.#}")
                : string.Create(CultureInfo.InvariantCulture, $"{item.WidthMm:0.#}x{item.HeightMm:0.#}"))
            : $"{item.FamilyName} : {item.TypeName}";
        var location = item.Kind == BuildElementKind.Duct
            ? string.Create(CultureInfo.InvariantCulture, $"({item.X:0}, {item.Y:0}) → ({item.X2:0}, {item.Y2:0}), {item.LengthMm / 1000:0.##} m at {item.OffsetMm:0} mm")
            : string.Create(CultureInfo.InvariantCulture, $"({item.X:0}, {item.Y:0}) at {item.OffsetMm:0} mm, {item.RotationDegrees:0.#}°");
        return new BuildItemView(item.Sequence, kind, item.Tag, item.Source, type, location, item.Status.ToString(), item.ElementUniqueId, item.Message);
    }
}
