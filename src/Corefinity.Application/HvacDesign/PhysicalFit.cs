using System.Globalization;

using Corefinity.Contracts.Revit;

namespace Corefinity.Application.HvacDesign;

/// <summary>
/// Fits a level's ducts into the space above its ceilings (D-034): below the floor above, below the soffit of every
/// beam over the level's rooms and inside the ceiling void when the design basis gives one. Ducts run in layers
/// (supply, return, exhaust) above the ceiling with the terminal drop below them and 100 mm between layers; the
/// deepest duct the space allows is the level's duct depth limit, and equal friction then widens the ducts to carry
/// the same air.
/// </summary>
internal static class PhysicalFit
{
    /// <summary>Clearance kept under a beam soffit or the floor above, mm.</summary>
    internal const double ClearanceMm = 50;

    /// <summary>Space between duct layers, mm.</summary>
    internal const double LayerGapMm = 100;

    /// <summary>Shallowest duct the designer makes, mm.</summary>
    internal const double MinDepthMm = 150;

    /// <summary>Lowest ceiling the designer assumes where the model has none, mm.</summary>
    internal const double MinAssumedCeilingMm = 2400;

    /// <summary>
    /// Share of the beam length over a level's rooms that may sit lower than the soffit the ducts are fitted under:
    /// ducts are fitted to the typical structure, and the deeper beams (transfer beams, girders) are listed by the clash
    /// check for local coordination (a sleeve, a local drop or a reroute).
    /// </summary>
    internal const double DeepBeamShare = 0.25;

    /// <summary>
    /// The settings for one level with the duct depth limit that fits, and a note saying what set it (null when the
    /// design basis depth already fits).
    /// </summary>
    public static HvacDesignSettings Fit(IReadOnlyList<CatalogRoom> rooms, ref CatalogLevelSpan span, IReadOnlyList<CatalogBeam> beams, HvacDesignSettings s, out string? note,
        int extraLayers = 0)
    {
        note = null;
        var served = rooms.Where(r => DesignRules.Classify(r.Name, s.RoomTypes) is { Served: true }).ToList();
        if (served.Count == 0)
        {
            return s;
        }

        var (top, why) = Top(served, span, beams, s);
        if (top is null)
        {
            return s;
        }

        // Supply below, return or exhaust above it (a room has one or the other). The outdoor air branch from a riser
        // runs above them only from the shaft to the plant: it is not fitted level-wide, and the checks list it where it
        // does not fit.
        var layers = 2 + extraLayers;
        double Depth(double ceiling) => Math.Floor((top.Value - ceiling - HvacDesigner.TerminalDropMm - ((layers - 1) * LayerGapMm)) / layers / 50) * 50;
        var fit = Depth(span.CeilingMm);
        if (fit >= s.DuctHeightMm)
        {
            return s;
        }

        // Where the model has no ceiling the ceiling height is the designer's own assumption: lower it, not below
        // MinAssumedCeilingMm, until the ducts fit (a coordination proposal, stated in the note).
        var lowered = string.Empty;
        if (served.Any(r => r.CeilingMm is not > 1800))
        {
            var assumed = s.DefaultCeilingMm;
            var trial = s;
            while (assumed - 100 >= MinAssumedCeilingMm && Depth(Ceiling(served, trial)) < s.DuctHeightMm)
            {
                assumed -= 100;
                trial = s with { DefaultCeilingMm = assumed };
            }

            if (assumed < s.DefaultCeilingMm)
            {
                var basis = s.DefaultCeilingMm;
                s = trial;
                span = span with { CeilingMm = Ceiling(served, s) };
                fit = Depth(span.CeilingMm);
                lowered = string.Create(CultureInfo.InvariantCulture, $" Rooms without a ceiling in the model get an assumed ceiling of {assumed:0} mm (basis {basis:0} mm) to leave room for the ducts: confirm with the architect.");
            }
        }

        if (fit >= s.DuctHeightMm)
        {
            note = lowered.Trim();
            return s;
        }

        if (fit < MinDepthMm)
        {
            // Squeezing the ducts flatter than this would only trade the clash for ducts that cannot carry their air:
            // keep them sized to the basis (design friction and velocity hold) and state the space they need.
            var needed = (layers * s.DuctHeightMm) + ((layers - 1) * LayerGapMm) + HvacDesigner.TerminalDropMm;
            note = string.Create(CultureInfo.InvariantCulture,
                $"Not enough space above the ceiling: {why} leaves {top - span.CeilingMm:0} mm over the {span.CeilingMm:0} mm ceiling, and {layers} layer(s) of {s.DuctHeightMm:0} mm ducts need {needed:0} mm. The ducts keep their design size and are listed by the clash checks: raise the structure, lower the ceiling, run the mains between the beams or route them elsewhere.") + lowered;
            return s;
        }

        note = string.Create(CultureInfo.InvariantCulture,
            $"Ducts at most {fit:0} mm deep on this level to fit {layers} layer(s) under {why} ({top:0} mm above the level; ceiling {span.CeilingMm:0} mm); they may be up to {ShallowAspect:0}:1 wide to keep the design friction.") + lowered;
        return s with { DuctHeightMm = fit, MaxAspect = ShallowAspect };
    }

    /// <summary>
    /// Widest aspect ratio a duct takes where the void limits its depth. 4:1 is the usual economy limit; wider ducts
    /// cost more sheet metal and stiffening but carry the air at the design friction in a shallow void.
    /// </summary>
    internal const double ShallowAspect = 8;

    private static double Ceiling(IReadOnlyList<CatalogRoom> served, HvacDesignSettings s) => served.Max(r => HvacDesigner.CeilingOf(r, s));

    /// <summary>The highest a duct's top may be on the level (mm above the level), and what limits it.</summary>
    internal static (double? Top, string Why) Top(IReadOnlyList<CatalogRoom> served, CatalogLevelSpan span, IReadOnlyList<CatalogBeam> beams, HvacDesignSettings s)
    {
        double? top = null;
        var why = string.Empty;
        void Lower(double value, string reason)
        {
            if (top is null || value < top)
            {
                top = value;
                why = reason;
            }
        }

        if (span.NextLevelMm is { } next)
        {
            Lower(next - span.ElevationMm - ClearanceMm, "the floor above");
        }

        if (s.Basis?.Ducts.CeilingVoidMm is { } voidMm)
        {
            Lower(span.CeilingMm + voidMm, "the ceiling void of the design basis");
        }

        // The typical soffit: the one that DeepBeamShare of the beam length over the rooms sits below.
        var over = Over(served, span, beams).Select(b => (Soffit: b.BottomMm, Length: Math.Sqrt(((b.X2 - b.X1) * (b.X2 - b.X1)) + ((b.Y2 - b.Y1) * (b.Y2 - b.Y1)))))
            .OrderBy(b => b.Soffit).ToList();
        if (over.Count > 0)
        {
            var total = over.Sum(b => b.Length);
            var run = 0.0;
            var typical = over[^1].Soffit;
            foreach (var b in over)
            {
                run += b.Length;
                if (run >= DeepBeamShare * total)
                {
                    typical = b.Soffit;
                    break;
                }
            }

            Lower(typical - span.ElevationMm - ClearanceMm, "the typical beam soffit over its rooms (deeper beams are listed by the clash check)");
        }

        return (top, why);
    }

    /// <summary>The beams above a level's ceilings and below the floor above, over the level's rooms.</summary>
    internal static IEnumerable<CatalogBeam> Over(IReadOnlyList<CatalogRoom> rooms, CatalogLevelSpan span, IReadOnlyList<CatalogBeam> beams)
    {
        var ceiling = span.ElevationMm + span.CeilingMm;
        var roof = span.NextLevelMm is { } next ? next + 300 : ceiling + 3000;
        foreach (var beam in beams)
        {
            if (beam.BottomMm <= ceiling || beam.BottomMm >= roof)
            {
                continue;
            }

            if (rooms.Any(r => Crosses(beam.X1, beam.Y1, beam.X2, beam.Y2, r.Outline)))
            {
                yield return beam;
            }
        }
    }

    /// <summary>Whether a segment passes over a room: a point along it lies inside the outline.</summary>
    internal static bool Crosses(double x1, double y1, double x2, double y2, IReadOnlyList<CatalogPoint> outline)
    {
        const int Samples = 16;
        for (var i = 0; i <= Samples; i++)
        {
            var t = (double)i / Samples;
            if (Inside(outline, x1 + ((x2 - x1) * t), y1 + ((y2 - y1) * t)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Inside(IReadOnlyList<CatalogPoint> polygon, double x, double y)
    {
        var inside = false;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            if ((polygon[i].Y > y) != (polygon[j].Y > y)
                && x < ((polygon[j].X - polygon[i].X) * (y - polygon[i].Y) / (polygon[j].Y - polygon[i].Y)) + polygon[i].X)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    /// <summary>Whether a duct piece (centre line, width) and a beam (centre line, width) overlap in plan.</summary>
    internal static bool Overlap(double ax, double ay, double bx, double by, double ductWidth, CatalogBeam beam)
    {
        var reach = (ductWidth / 2) + (beam.WidthMm / 2);
        return SegmentDistance(ax, ay, bx, by, beam.X1, beam.Y1, beam.X2, beam.Y2) < reach;
    }

    private static double SegmentDistance(double ax, double ay, double bx, double by, double cx, double cy, double dx, double dy)
    {
        if (Intersects(ax, ay, bx, by, cx, cy, dx, dy))
        {
            return 0;
        }

        return Math.Min(
            Math.Min(PointDistance(ax, ay, cx, cy, dx, dy), PointDistance(bx, by, cx, cy, dx, dy)),
            Math.Min(PointDistance(cx, cy, ax, ay, bx, by), PointDistance(dx, dy, ax, ay, bx, by)));
    }

    private static double PointDistance(double px, double py, double ax, double ay, double bx, double by)
    {
        var vx = bx - ax;
        var vy = by - ay;
        var length = (vx * vx) + (vy * vy);
        var t = length <= 0 ? 0 : Math.Clamp((((px - ax) * vx) + ((py - ay) * vy)) / length, 0, 1);
        var qx = ax + (t * vx) - px;
        var qy = ay + (t * vy) - py;
        return Math.Sqrt((qx * qx) + (qy * qy));
    }

    private static bool Intersects(double ax, double ay, double bx, double by, double cx, double cy, double dx, double dy)
    {
        static double Cross(double ox, double oy, double px, double py, double qx, double qy) => ((px - ox) * (qy - oy)) - ((py - oy) * (qx - ox));
        var d1 = Cross(cx, cy, dx, dy, ax, ay);
        var d2 = Cross(cx, cy, dx, dy, bx, by);
        var d3 = Cross(ax, ay, bx, by, cx, cy);
        var d4 = Cross(ax, ay, bx, by, dx, dy);
        return ((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0));
    }
}
