using Corefinity.Contracts.Common;

namespace Corefinity.Contracts.Revit;

/// <summary>Contract types of the HVAC builder (D-030).</summary>
public static class BuildContractTypes
{
    /// <summary>Desktop → Revit: an engineer-approved plan of elements to create.</summary>
    public const string BuildPackage = "corefinity.revit-build-package";

    /// <summary>Revit → desktop: what was created, with each element's UniqueId.</summary>
    public const string BuildResult = "corefinity.revit-build-result";

    /// <summary>Desktop → Revit: list the levels, family types, duct types and duct systems of the active model.</summary>
    public const string CatalogRequest = "corefinity.revit-catalog-request";

    /// <summary>Revit → desktop: the catalog of the active model.</summary>
    public const string ModelCatalog = "corefinity.revit-model-catalog";
}

public enum BuildItemKind
{
    Equipment = 1,
    AirTerminal = 2,
    Duct = 3,
}

/// <summary>
/// Elements to create in one model, on one level. Coordinates are millimetres from the model's internal origin;
/// heights are above the level. All items are checked first (level, types, systems); if any check fails nothing is
/// created. Otherwise everything is created in one transaction, or nothing is. When the model has no level of that name
/// and <see cref="LevelElevationMm"/> is given, the level is created at that elevation first.
/// </summary>
public sealed record BuildPackage(
    ContractHeader Header,
    RevitModelIdentity TargetModel,
    string LevelName,
    IReadOnlyList<BuildItemSpec> Items,
    double? LevelElevationMm = null);

/// <summary>
/// One element. Equipment and air terminals: <see cref="FamilyName"/> and <see cref="TypeName"/> of a loaded family,
/// placed at (X, Y) with <see cref="RotationDegrees"/>. Ducts: <see cref="TypeName"/> is the duct type and
/// <see cref="SystemTypeName"/> the duct system type, from (X, Y) to (X2, Y2), rectangular (width, height) or round
/// (diameter). <see cref="Mark"/> is written to the element's Mark when given.
/// </summary>
public sealed record BuildItemSpec(
    Guid ItemId,
    BuildItemKind Kind,
    string? Mark,
    string? FamilyName,
    string TypeName,
    string? SystemTypeName,
    double X,
    double Y,
    double? X2,
    double? Y2,
    double OffsetMm,
    double RotationDegrees,
    double? WidthMm,
    double? HeightMm,
    double? DiameterMm,
    double? TopOffsetMm = null);

public sealed record BuildResult(
    ContractHeader Header,
    Guid BuildPackageId,
    RevitHost Host,
    RevitModelIdentity? Model,
    PackageOutcome Outcome,
    string Message,
    IReadOnlyList<BuildItemResult> Items);

/// <summary><see cref="ElementUniqueId"/> is set when the element was created and read back.</summary>
public sealed record BuildItemResult(Guid ItemId, bool Built, string? ElementUniqueId, string Message);

/// <param name="Header">The request header.</param>
/// <param name="LinkModelPaths">Models to link into the active model (origin to origin) before it is read, when not linked yet.</param>
public sealed record CatalogRequest(ContractHeader Header, IReadOnlyList<string>? LinkModelPaths = null);

public sealed record ModelCatalog(
    ContractHeader Header,
    Guid RequestId,
    RevitHost Host,
    RevitModelIdentity Model,
    IReadOnlyList<CatalogLevel> Levels,
    IReadOnlyList<CatalogFamilyType> FamilyTypes,
    IReadOnlyList<CatalogDuctType> DuctTypes,
    IReadOnlyList<string> DuctSystemTypes,
    IReadOnlyList<CatalogRoom>? Rooms = null,
    IReadOnlyList<CatalogBeam>? Beams = null);

/// <summary>
/// A beam (structural framing) of the model or of a linked model, in the host model's coordinates (millimetres): its
/// centre line in plan, the elevation of its underside (soffit) and top, and its width. <see cref="Source"/> is "host"
/// or the link's name. Ducts must pass below the soffit (or through a sleeve the structural engineer accepts).
/// </summary>
public sealed record CatalogBeam(string Source, double X1, double Y1, double X2, double Y2, double BottomMm, double TopMm, double WidthMm);

public sealed record CatalogLevel(string Name, double ElevationMm);

/// <summary>A loaded family type. <see cref="Category"/> is "Mechanical Equipment" or "Air Terminals".</summary>
public sealed record CatalogFamilyType(string Category, string FamilyName, string TypeName, string Placement);

/// <summary>
/// A placed room of the model or of a linked model, in the host model's coordinates (millimetres from its internal
/// origin). <see cref="Source"/> is "host" or the link's name. <see cref="Outline"/> is the outer boundary.
/// <see cref="CeilingMm"/> is the lowest ceiling found in the room, above the room's level. <see cref="Exposures"/> are
/// the room's exterior walls (for cooling loads); null when the add-in did not read them.
/// </summary>
public sealed record CatalogRoom(
    string Source,
    string Id,
    string Number,
    string Name,
    string LevelName,
    double LevelElevationMm,
    double AreaM2,
    double HeightMm,
    double? CeilingMm,
    IReadOnlyList<CatalogPoint> Outline,
    IReadOnlyList<CatalogExposure>? Exposures = null);

public sealed record CatalogPoint(double X, double Y);

/// <summary>
/// One exterior wall of a room: the direction it faces (its outward normal, degrees clockwise from true north as far as
/// the model's true north is set), its gross area over the room's height and the glazed area in it (windows hosted in
/// it, or all of it for a curtain wall).
/// </summary>
public sealed record CatalogExposure(double AzimuthDeg, double WallAreaM2, double GlassAreaM2);

/// <summary><see cref="Shape"/> is Rectangular, Round or Oval.</summary>
public sealed record CatalogDuctType(string Name, string Shape);
