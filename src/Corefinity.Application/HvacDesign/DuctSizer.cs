namespace Corefinity.Application.HvacDesign;

/// <summary>The size chosen for one duct piece and what it gives.</summary>
public sealed record DuctSize(double WidthMm, double HeightMm, double VelocityMps, double FrictionPaPerM, string Basis);

/// <summary>
/// Sizes rectangular ducts by the equal-friction method (ASHRAE Handbook—Fundamentals, Duct Design chapter; SMACNA HVAC
/// Systems Duct Design): every piece is the smallest standard size whose friction loss per metre does not exceed the
/// design rate, then upsized if its velocity is over the limit for its kind (noise). Friction follows Darcy–Weisbach
/// with the Altshul–Tsal friction factor; rectangular ducts are compared through their equivalent round diameter
/// (Huebscher): De = 1.30 (ab)^0.625 / (a + b)^0.25.
/// </summary>
public static class DuctSizer
{
    /// <summary>Air density at standard conditions, kg/m³.</summary>
    public const double AirDensity = 1.204;

    /// <summary>Kinematic viscosity of air at 20 °C, m²/s.</summary>
    public const double AirViscosity = 15.11e-6;

    /// <summary>Absolute roughness of galvanized steel duct, mm (ASHRAE Fundamentals, "average" roughness category).</summary>
    public const double GalvanizedRoughnessMm = 0.09;

    /// <summary>Friction loss (Pa/m) of a round duct of the given diameter carrying the given air.</summary>
    public static double RoundFriction(double flowLps, double diameterMm, double roughnessMm = GalvanizedRoughnessMm)
    {
        if (flowLps <= 0 || diameterMm <= 0)
        {
            return 0;
        }

        var d = diameterMm / 1000;
        var velocity = flowLps / 1000 / (Math.PI * d * d / 4);
        var reynolds = velocity * d / AirViscosity;
        var f1 = 0.11 * Math.Pow((roughnessMm / diameterMm) + (68 / reynolds), 0.25);
        var f = f1 >= 0.018 ? f1 : (0.85 * f1) + 0.0028;
        return f / d * AirDensity * velocity * velocity / 2;
    }

    /// <summary>Equivalent round diameter of a rectangular duct for equal friction and flow (Huebscher).</summary>
    public static double EquivalentDiameter(double widthMm, double heightMm) =>
        1.30 * Math.Pow(widthMm * heightMm, 0.625) / Math.Pow(widthMm + heightMm, 0.25);

    /// <summary>
    /// The smallest rectangular size, in <paramref name="stepMm"/> steps, that keeps friction at or under the design rate
    /// and velocity at or under the limit. Height is the largest standard height up to <paramref name="maxHeightMm"/>
    /// (the ceiling void decides it) and never more than the width; width grows until both rules hold, up to an aspect
    /// ratio of <paramref name="maxAspect"/>, after which the height grows instead.
    /// </summary>
    public static DuctSize Size(double flowLps, double frictionPaPerM, double maxVelocityMps, double maxHeightMm, double minSizeMm = 150, double stepMm = 50, double maxAspect = 4)
    {
        if (flowLps <= 0)
        {
            return new DuctSize(minSizeMm, minSizeMm, 0, 0, "no air");
        }

        var maxHeight = Math.Max(minSizeMm, Math.Floor(maxHeightMm / stepMm) * stepMm);
        for (var height = Math.Min(maxHeight, 200); height <= maxHeight; height += stepMm)
        {
            for (var width = Math.Max(minSizeMm, height); width <= height * maxAspect; width += stepMm)
            {
                var velocity = flowLps / 1000 / (width / 1000 * height / 1000);
                var friction = RoundFriction(flowLps, EquivalentDiameter(width, height));
                if (friction <= frictionPaPerM && velocity <= maxVelocityMps)
                {
                    return new DuctSize(width, height, Math.Round(velocity, 2), Math.Round(friction, 3), "equal friction");
                }
            }
        }

        // The void is too shallow for the air at this friction: take the widest duct at full height and report it.
        var w = maxHeight * maxAspect;
        var v = flowLps / 1000 / (w / 1000 * maxHeight / 1000);
        return new DuctSize(w, maxHeight, Math.Round(v, 2), Math.Round(RoundFriction(flowLps, EquivalentDiameter(w, maxHeight)), 3), "over the design friction: the ceiling void limits the height");
    }
}
