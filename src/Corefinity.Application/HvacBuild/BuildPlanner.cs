using System.Globalization;
using System.Text.RegularExpressions;

using Corefinity.Contracts.Cad;
using Corefinity.Domain.HvacBuild;

namespace Corefinity.Application.HvacBuild;

/// <summary>
/// Turns a drawing and the project's rules into build items (D-030). Deterministic and explainable: a block becomes an
/// instance only if a rule names its block name; a line becomes ducts only if a rule names its layer. Duct runs are
/// split where another run on the same layer starts or ends on them, so tees can be made there.
/// </summary>
public static partial class BuildPlanner
{
    /// <summary>How far a text may be from a block to be its tag.</summary>
    public const double TagSearchRadiusMm = 1500;

    /// <summary>Points closer than this are the same point.</summary>
    public const double JoinToleranceMm = 5;

    /// <summary>Shorter duct pieces are dropped.</summary>
    public const double MinimumDuctMm = 50;

    private static readonly string[] TagAttributeNames = ["TAG", "MARK", "NAME", "ID", "EQUIPMENT_TAG", "EQUIPMENTTAG", "NUMBER"];

    public static BuildDraft Plan(CadLayout layout, IReadOnlyList<BuildRule> rules, double originXMm, double originYMm)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(rules);
        var items = new List<BuildItem>();
        var notes = new List<string>();
        var usedTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var usedLabels = new HashSet<CadLabel>();
        var sequence = 0;

        var blockRules = rules.Where(r => r.Kind != BuildElementKind.Duct).ToDictionary(r => r.NormalizedSource, StringComparer.Ordinal);
        foreach (var group in layout.Blocks.GroupBy(b => b.Name.Trim().ToUpperInvariant()).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            if (!blockRules.TryGetValue(group.Key, out var rule))
            {
                notes.Add($"Block '{group.First().Name}' ({group.Count()}) has no rule; not built.");
                continue;
            }

            var counter = 0;
            foreach (var block in group.OrderBy(b => Math.Round(b.Position.Y, 0)).ThenBy(b => Math.Round(b.Position.X, 0)))
            {
                var tag = TagFromAttributes(block) ?? TagFromLabels(block, layout.Labels, usedLabels);
                if (tag is not null && !usedTags.Add(tag))
                {
                    notes.Add($"Tag {tag} appears more than once; the second '{block.Name}' gets a new tag.");
                    tag = null;
                }

                if (tag is null && Prefix(rule) is { } prefix)
                {
                    do
                    {
                        tag = string.Create(CultureInfo.InvariantCulture, $"{prefix}-{++counter:00}");
                    }
                    while (!usedTags.Add(tag));
                }

                items.Add(BuildItem.Instance(++sequence, rule, tag, block.Position.X + originXMm, block.Position.Y + originYMm, block.RotationDegrees));
            }
        }

        var ductRules = rules.Where(r => r.Kind == BuildElementKind.Duct).ToDictionary(r => r.NormalizedSource, StringComparer.Ordinal);
        foreach (var layer in layout.Polylines.GroupBy(p => p.Layer.Trim().ToUpperInvariant()).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            if (!ductRules.TryGetValue(layer.Key, out var rule))
            {
                continue;
            }

            var segments = layer.SelectMany(p => p.Points.Zip(p.Points.Skip(1), (a, b) => (A: a, B: b)))
                .Where(s => s.A.DistanceTo(s.B) >= MinimumDuctMm)
                .ToList();
            var pieces = Split(segments);
            var dropped = 0;
            foreach (var (a, b) in pieces)
            {
                if (a.DistanceTo(b) < MinimumDuctMm)
                {
                    dropped++;
                    continue;
                }

                items.Add(BuildItem.Duct(++sequence, rule, null, a.X + originXMm, a.Y + originYMm, b.X + originXMm, b.Y + originYMm));
            }

            if (dropped > 0)
            {
                notes.Add($"{dropped} duct piece(s) on '{rule.Source}' shorter than {MinimumDuctMm} mm were left out.");
            }
        }

        foreach (var rule in rules.Where(r => r.Kind == BuildElementKind.Duct && !layout.Polylines.Any(p => string.Equals(p.Layer.Trim(), r.NormalizedSource, StringComparison.OrdinalIgnoreCase))))
        {
            notes.Add($"No lines on layer '{rule.Source}' in this drawing.");
        }

        return new BuildDraft(items, notes);
    }

    /// <summary>Splits each segment where an end of another segment lies on its inside.</summary>
    public static IReadOnlyList<(CadPoint A, CadPoint B)> Split(IReadOnlyList<(CadPoint A, CadPoint B)> segments)
    {
        ArgumentNullException.ThrowIfNull(segments);
        var ends = segments.SelectMany(s => new[] { s.A, s.B }).ToList();
        var result = new List<(CadPoint, CadPoint)>();
        foreach (var (a, b) in segments)
        {
            var length = a.DistanceTo(b);
            var cuts = ends
                .Select(p => (Point: p, T: Project(a, b, p)))
                .Where(c => c.T > JoinToleranceMm / length && c.T < 1 - (JoinToleranceMm / length) && Distance(a, b, c.Point, c.T) <= JoinToleranceMm)
                .Select(c => c.T)
                .Distinct()
                .Order()
                .ToList();
            var previous = a;
            foreach (var t in cuts)
            {
                var point = new CadPoint(a.X + ((b.X - a.X) * t), a.Y + ((b.Y - a.Y) * t));
                if (previous.DistanceTo(point) > JoinToleranceMm)
                {
                    result.Add((previous, point));
                    previous = point;
                }
            }

            result.Add((previous, b));
        }

        return result;
    }

    private static double Project(CadPoint a, CadPoint b, CadPoint p)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        return (((p.X - a.X) * dx) + ((p.Y - a.Y) * dy)) / ((dx * dx) + (dy * dy));
    }

    private static double Distance(CadPoint a, CadPoint b, CadPoint p, double t) =>
        p.DistanceTo(new CadPoint(a.X + ((b.X - a.X) * t), a.Y + ((b.Y - a.Y) * t)));

    private static string? TagFromAttributes(CadBlock block)
    {
        foreach (var name in TagAttributeNames)
        {
            if (block.Attributes.TryGetValue(name, out var value) && Clean(value) is { } tag)
            {
                return tag;
            }
        }

        return null;
    }

    private static string? TagFromLabels(CadBlock block, IReadOnlyList<CadLabel> labels, HashSet<CadLabel> used)
    {
        var nearest = labels
            .Where(l => !used.Contains(l) && TagPattern().IsMatch(l.Text.Trim()) && l.Position.DistanceTo(block.Position) <= TagSearchRadiusMm)
            .OrderBy(l => l.Position.DistanceTo(block.Position))
            .FirstOrDefault();
        if (nearest is null)
        {
            return null;
        }

        used.Add(nearest);
        return Clean(nearest.Text);
    }

    private static string? Clean(string value)
    {
        var text = value.Trim();
        return text.Length is > 0 and <= BuildItem.TagMaxLength ? text : null;
    }

    /// <summary>The rule's prefix; for equipment without one, the letters of the block name's first word (FCU, AHU).</summary>
    private static string? Prefix(BuildRule rule)
    {
        if (rule.TagPrefix is { } prefix)
        {
            return prefix;
        }

        if (rule.Kind != BuildElementKind.Equipment)
        {
            return null;
        }

        var letters = new string([.. rule.Source.TakeWhile(c => c != ' ' && c != '_' && c != '-').Where(char.IsLetter).Take(6)]).ToUpperInvariant();
        return letters.Length > 0 ? letters : "EQ";
    }

    [GeneratedRegex(@"^[A-Za-z]{1,6}[- ]?\d{1,4}[A-Za-z]?$", RegexOptions.CultureInvariant)]
    private static partial Regex TagPattern();
}

/// <summary>The items of a plan, and what the planner left out and why.</summary>
public sealed record BuildDraft(IReadOnlyList<BuildItem> Items, IReadOnlyList<string> Notes);
