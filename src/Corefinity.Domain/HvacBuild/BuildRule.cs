using Corefinity.Domain.Common;

namespace Corefinity.Domain.HvacBuild;

/// <summary>What the HVAC builder makes in Revit for something on the drawing (D-030).</summary>
public enum BuildElementKind
{
    /// <summary>A block becomes a Mechanical Equipment instance (AHU, HRU, ARU, FCU, fan…).</summary>
    Equipment = 1,

    /// <summary>A block becomes an Air Terminal instance (diffuser, grille, register).</summary>
    AirTerminal = 2,

    /// <summary>Lines and polylines on a layer become ducts along their centrelines.</summary>
    Duct = 3,
}

/// <summary>
/// One project rule of the HVAC builder (D-030): which drawing block (equipment, air terminal) or layer (duct) becomes
/// which Revit family type or duct type, at which height above the level. Rules are project configuration, entered by
/// an engineer, so no customer's layer or block names appear in code.
/// </summary>
public sealed class BuildRule : Entity<BuildRuleId>
{
    public const int SourceMaxLength = 256;
    public const int NameMaxLength = 256;
    public const int ByMaxLength = 200;
    public const double MaxOffsetMm = 100_000;
    public const double MaxSizeMm = 10_000;

    private BuildRule(BuildRuleId id)
        : base(id)
    {
        Source = null!;
        NormalizedSource = null!;
        TypeName = null!;
        UpdatedBy = null!;
    }

    public ProjectId ProjectId { get; private set; }

    public BuildElementKind Kind { get; private set; }

    /// <summary>The block name (equipment, air terminal) or layer name (duct) as the drawing spells it.</summary>
    public string Source { get; private set; }

    /// <summary>Upper-case, trimmed: drawings differ in case only.</summary>
    public string NormalizedSource { get; private set; }

    /// <summary>The Revit family name. Required for equipment and air terminals; not used for ducts.</summary>
    public string? FamilyName { get; private set; }

    /// <summary>The family type name (equipment, air terminal) or the duct type name (duct).</summary>
    public string TypeName { get; private set; }

    /// <summary>The duct system type (for example Supply Air). Ducts only.</summary>
    public string? SystemTypeName { get; private set; }

    /// <summary>Height above the level: instance offset, or the duct's middle elevation.</summary>
    public double OffsetMm { get; private set; }

    public double? WidthMm { get; private set; }

    public double? HeightMm { get; private set; }

    public double? DiameterMm { get; private set; }

    /// <summary>Tag prefix for items without a tag on the drawing, for example FCU gives FCU-01, FCU-02.</summary>
    public string? TagPrefix { get; private set; }

    public string UpdatedBy { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static string Normalize(string source) => Guard.RequiredText(source, "Block or layer name", SourceMaxLength).ToUpperInvariant();

    public static BuildRule Create(ProjectId projectId, BuildRuleSpec spec, string by, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var rule = new BuildRule(BuildRuleId.New()) { ProjectId = projectId, Kind = Guard.Defined(spec.Kind, "Kind") };
        rule.Apply(spec, by, at);
        return rule;
    }

    public void Update(BuildRuleSpec spec, string by, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (spec.Kind != Kind)
        {
            throw new DomainException("A rule's kind cannot change; delete it and add a new one.");
        }

        Apply(spec, by, at);
    }

    private void Apply(BuildRuleSpec spec, string by, DateTimeOffset at)
    {
        Source = Guard.RequiredText(spec.Source, Kind == BuildElementKind.Duct ? "Layer" : "Block name", SourceMaxLength);
        NormalizedSource = Normalize(Source);
        TypeName = Guard.RequiredText(spec.TypeName, Kind == BuildElementKind.Duct ? "Duct type" : "Family type", NameMaxLength);
        OffsetMm = Range(spec.OffsetMm, "Height above level", -MaxOffsetMm, MaxOffsetMm) ?? 0;
        TagPrefix = Guard.OptionalText(spec.TagPrefix, "Tag prefix", 16);
        if (Kind == BuildElementKind.Duct)
        {
            FamilyName = null;
            SystemTypeName = Guard.RequiredText(spec.SystemTypeName, "Duct system type", NameMaxLength);
            WidthMm = Range(spec.WidthMm, "Duct width", 1, MaxSizeMm);
            HeightMm = Range(spec.HeightMm, "Duct height", 1, MaxSizeMm);
            DiameterMm = Range(spec.DiameterMm, "Duct diameter", 1, MaxSizeMm);
            var rectangular = WidthMm is not null && HeightMm is not null;
            if (rectangular == (DiameterMm is not null) || (WidthMm is null) != (HeightMm is null))
            {
                throw new DomainException("Give a duct either a width and a height (rectangular) or a diameter (round).");
            }
        }
        else
        {
            FamilyName = Guard.RequiredText(spec.FamilyName, "Family", NameMaxLength);
            SystemTypeName = null;
            WidthMm = HeightMm = DiameterMm = null;
        }

        UpdatedBy = Guard.RequiredText(by, "Updated by", ByMaxLength);
        UpdatedAtUtc = Guard.Utc(at, "Update time");
    }

    private static double? Range(double? value, string field, double min, double max)
    {
        if (value is null)
        {
            return null;
        }

        if (double.IsNaN(value.Value) || value < min || value > max)
        {
            throw new DomainException($"{field} must be between {min} and {max} mm.");
        }

        return Math.Round(value.Value, 3);
    }
}

/// <summary>The fields of a rule as an engineer entered them.</summary>
public sealed record BuildRuleSpec(
    BuildElementKind Kind,
    string Source,
    string? FamilyName,
    string TypeName,
    string? SystemTypeName,
    double? OffsetMm,
    double? WidthMm,
    double? HeightMm,
    double? DiameterMm,
    string? TagPrefix);
