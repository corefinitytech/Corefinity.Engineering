using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;

using Corefinity.Revit.Addin.Logging;

namespace Corefinity.Revit.Addin.Building;

/// <summary>
/// Connects placed equipment to the duct run drawn up to it (D-030). For each free duct connector of a unit, the
/// nearest open duct end of the same system classification within <see cref="MaxPlanDistance"/> in plan is routed to
/// with a few straight pieces of the duct's own type and size, joined by elbows: out of the connector (a stub when it
/// faces sideways), up or down to the duct's height, then across into the duct end. The last leg goes across to the
/// duct's axis and along it when there is room for two elbows there, and straight (at an angle) into the duct end when
/// there is not, because a jog shorter than its two elbows is something Revit refuses. A unit whose connector or duct
/// end allows neither is reported and left unconnected. Each connection is its own transaction, because Revit reports
/// some route errors only when a transaction ends; a rejected route is rolled back alone.
/// API thread only, outside a transaction (inside the build's transaction group).
/// </summary>
internal static class EquipmentConnector
{
    /// <summary>How far (feet, 4.5 m) in plan a duct end may be from the connector it is routed to: a zone unit's lead
    /// leaves room for two elbows of a trunk up to about 1.1 m wide.</summary>
    private const double MaxPlanDistance = 4500 / 304.8;

    /// <summary>Straight run out of a sideways connector before turning (feet, 300 mm), at least <see cref="StubSizes"/> duct sizes.</summary>
    private const double Stub = 300 / 304.8;

    private const double StubSizes = 2.0;

    /// <summary>Length one elbow takes from each piece it joins, in duct sizes (a radius elbow's centre radius is about one size).</summary>
    private const double ElbowSizes = 1.25;

    private const double Tolerance = 1 / 304.8;

    public static string Connect(Document document, Level level, IReadOnlyList<ElementId> equipmentIds, IReadOnlyList<ElementId> ductIds)
    {
        if (equipmentIds.Count == 0 || ductIds.Count == 0)
        {
            return string.Empty;
        }

        int connected = 0, refused = 0;
        var reasons = new List<string>();

        // A duct end is routed to once; Revit does not always report it as connected straight after a route.
        var usedEnds = new HashSet<(long Duct, int Connector)>();
        foreach (var unitId in equipmentIds)
        {
            // Connector objects do not survive a transaction that was rolled back, so both sides are read afresh for
            // every connection; a connector already tried is skipped by its id.
            var tried = new HashSet<int>();
            while (document.GetElement(unitId) is FamilyInstance unit
                && unit.MEPModel?.ConnectorManager?.Connectors.Cast<Connector>()
                    .Where(c => c.Domain == Domain.DomainHvac && !c.IsConnected && !tried.Contains(c.Id))
                    .OrderBy(c => Classified(c) ? 0 : 1)
                    .ThenBy(c => NearestEnd(document, ductIds, usedEnds, c))
                    .FirstOrDefault() is { } connector)
            {
                tried.Add(connector.Id);
                var ends = OpenEnds(document, ductIds).Where(e => !usedEnds.Contains((e.Owner.Id.Value, e.Id))).ToList();
                var end = ends
                    .Where(e => PlanDistance(e.Origin, connector.Origin) <= MaxPlanDistance && SameSystem(connector, e))
                    .OrderBy(e => PlanDistance(e.Origin, connector.Origin))
                    .FirstOrDefault();
                if (end is null)
                {
                    var nearest = ends.Count == 0 ? double.NaN : ends.Min(e => PlanDistance(e.Origin, connector.Origin)) * 304.8;
                    AddinLog.Info($"{Mark(unit)} {connector.DuctSystemType} connector at {Describe(connector.Origin)}: no open duct end of its system within 3 m (nearest open end of any system {nearest:0} mm).");
                    continue;
                }

                AddinLog.Info($"Routing {Mark(unit)} {connector.DuctSystemType} connector at {Describe(connector.Origin)} facing {Describe(connector.CoordinateSystem.BasisZ)} to duct end at {Describe(end.Origin)}.");
                var duct = (Duct)end.Owner;
                var size = duct.DuctType.Shape == ConnectorProfileType.Round ? duct.Diameter : Math.Max(duct.Width, duct.Height);
                var route = Route(connector, end, size, out var why);
                if (route is null)
                {
                    refused++;
                    reasons.Add($"{Mark(unit)}: {why}");
                    continue;
                }

                var error = IsolatedTransaction.Run(document, $"Corefinity: connect {Mark(unit)}", () => Build(document, level, duct, connector, end, route));
                if (error is null)
                {
                    usedEnds.Add((duct.Id.Value, end.Id));
                    connected++;
                }
                else
                {
                    refused++;
                    reasons.Add($"{Mark(unit)}: {error}");
                    AddinLog.Warning($"Route from {Mark(unit)} not made: {error}");
                }
            }
        }

        if (connected == 0 && refused == 0)
        {
            return " No equipment had a duct end of its system within 3 m.";
        }

        var note = $" Connected {connected} equipment duct connection(s)";
        if (refused > 0)
        {
            note += $"; {refused} could not be routed ({string.Join("; ", reasons.Distinct(StringComparer.Ordinal).Take(3))})";
        }

        return note + ".";
    }

    /// <summary>Plan distance (feet) from a unit connector to the nearest open duct end of its system not yet used.</summary>
    private static double NearestEnd(Document document, IReadOnlyList<ElementId> ductIds, HashSet<(long Duct, int Connector)> usedEnds, Connector connector)
    {
        var distances = OpenEnds(document, ductIds)
            .Where(e => !usedEnds.Contains((e.Owner.Id.Value, e.Id)) && SameSystem(connector, e))
            .Select(e => PlanDistance(e.Origin, connector.Origin))
            .ToList();
        return distances.Count == 0 ? double.MaxValue : distances.Min();
    }

    /// <summary>Outdoor air ducts (marked "OA" by the designer) end at a unit that has no connector for them.</summary>
    private static List<Connector> OpenEnds(Document document, IReadOnlyList<ElementId> ductIds) =>
        ductIds.Select(document.GetElement).OfType<Duct>()
            .Where(d => d.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() != "OA")
            .SelectMany(d => d.ConnectorManager.Connectors.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.End && !c.IsConnected))
            .ToList();

    /// <summary>The corner points from the connector to the duct end, or null with the reason.</summary>
    private static List<XYZ>? Route(Connector connector, Connector end, double size, out string why)
    {
        var stub = Math.Max(Stub, size * StubSizes);
        why = string.Empty;
        var axis = end.CoordinateSystem.BasisZ; // points out of the duct
        if (Math.Abs(axis.Z) > 1e-3)
        {
            why = "the duct end is not horizontal";
            return null;
        }

        var facing = connector.CoordinateSystem.BasisZ;
        var points = new List<XYZ> { connector.Origin };
        var current = connector.Origin;
        if (Math.Abs(facing.Z) < 1e-3)
        {
            current += facing * stub;
            points.Add(current);
        }
        else if (Math.Abs(Math.Abs(facing.Z) - 1) > 1e-3)
        {
            why = "its connector faces neither sideways nor straight up or down";
            return null;
        }
        else if (Math.Sign(facing.Z) != Math.Sign(end.Origin.Z - current.Z) && Math.Abs(end.Origin.Z - current.Z) > Tolerance)
        {
            why = "its connector faces away from the duct's height";
            return null;
        }

        var raised = new XYZ(current.X, current.Y, end.Origin.Z);
        points.Add(raised);

        // The foot of the perpendicular from the raised point to the duct's axis; it must lie outside the duct.
        var along = (raised - end.Origin).DotProduct(axis);
        if (along <= Tolerance)
        {
            // Beside or past the duct end: run straight across into it, unless that would double back on the duct.
            var across = (end.Origin - raised).Normalize();
            if (raised.DistanceTo(end.Origin) < 2 * ElbowSizes * size || across.DotProduct(-axis) < 0.05)
            {
                why = "the duct ends on the far side of it";
                return null;
            }

            points.Add(end.Origin);
            return Simplify(points);
        }

        var foot = end.Origin + (axis * along);
        var lateral = raised.DistanceTo(foot);
        var twoElbows = 2 * ElbowSizes * size;
        if (lateral > Tolerance && lateral >= twoElbows && along >= ElbowSizes * size)
        {
            points.Add(foot);
        }

        points.Add(end.Origin);
        return Simplify(points);
    }

    private static void Build(Document document, Level level, Duct duct, Connector connector, Connector end, List<XYZ> points)
    {
        var systemTypeId = duct.get_Parameter(BuiltInParameter.RBS_DUCT_SYSTEM_TYPE_PARAM)?.AsElementId() ?? ElementId.InvalidElementId;
        var size = duct.DuctType.Shape == ConnectorProfileType.Round ? duct.Diameter : Math.Max(duct.Width, duct.Height);
        var inLine = (points[^1] - points[^2]).Normalize().DotProduct(-end.CoordinateSystem.BasisZ) > 0.9999;
        var count = points.Count - 1;
        var pieces = new List<Duct>();
        for (var i = 0; i < count; i++)
        {
            var elbows = (i > 0 ? 1 : 0) + (i < count - 1 || !inLine ? 1 : 0);
            var minimum = Math.Max(elbows, 1) * ElbowSizes * size;
            if (points[i].DistanceTo(points[i + 1]) < minimum)
            {
                throw new InvalidOperationException($"a piece of the route is {Math.Round(points[i].DistanceTo(points[i + 1]) * 304.8)} mm, shorter than the {Math.Ceiling(minimum * 304.8)} mm its elbows need");
            }

            var piece = Duct.Create(document, systemTypeId, duct.GetTypeId(), level.Id, points[i], points[i + 1]);
            CopySize(duct, piece);
            pieces.Add(piece);
        }

        document.Regenerate();
        EndAt(pieces[0], points[0]).ConnectTo(connector);
        for (var i = 0; i < pieces.Count - 1; i++)
        {
            document.Create.NewElbowFitting(EndAt(pieces[i], points[i + 1]), EndAt(pieces[i + 1], points[i + 1]));
        }

        // The last piece runs along the duct's axis into its end (a union), or meets it at an angle (an elbow).
        var last = EndAt(pieces[^1], points[^1]);
        if (!inLine)
        {
            document.Create.NewElbowFitting(last, end);
            return;
        }

        try
        {
            document.Create.NewUnionFitting(last, end);
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException)
        {
            last.ConnectTo(end);
        }
    }

    private static Connector EndAt(Duct duct, XYZ point) =>
        duct.ConnectorManager.Connectors.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.End).OrderBy(c => c.Origin.DistanceTo(point)).First();

    /// <summary>Drops repeated points and the middle of three points in line.</summary>
    private static List<XYZ> Simplify(List<XYZ> points)
    {
        var result = new List<XYZ>();
        foreach (var point in points)
        {
            if (result.Count > 0 && result[^1].DistanceTo(point) <= Tolerance)
            {
                continue;
            }

            if (result.Count >= 2)
            {
                var a = (result[^1] - result[^2]).Normalize();
                var b = (point - result[^1]).Normalize();
                if (a.DotProduct(b) > 0.9999)
                {
                    result[^1] = point;
                    continue;
                }
            }

            result.Add(point);
        }

        return result;
    }

    private static bool Classified(Connector connector) => connector.DuctSystemType is DuctSystemType.SupplyAir or DuctSystemType.ReturnAir or DuctSystemType.ExhaustAir;

    /// <summary>
    /// A supply, return or exhaust connector joins only a duct of that classification. A connector the family leaves
    /// unclassified (some VAV and fan-coil families) joins the nearest duct of any system; classified connectors are
    /// tried first.
    /// </summary>
    private static bool SameSystem(Connector unit, Connector ductEnd)
    {
        var wanted = unit.DuctSystemType;
        if (!Classified(unit))
        {
            return true;
        }

        var duct = (Duct)ductEnd.Owner;
        var systemType = duct.Document.GetElement(duct.get_Parameter(BuiltInParameter.RBS_DUCT_SYSTEM_TYPE_PARAM)?.AsElementId() ?? ElementId.InvalidElementId) as MechanicalSystemType;
        return systemType is not null && string.Equals(systemType.SystemClassification.ToString(), wanted.ToString(), StringComparison.Ordinal);
    }

    private static void CopySize(Duct from, Duct to)
    {
        foreach (var parameter in new[] { BuiltInParameter.RBS_CURVE_DIAMETER_PARAM, BuiltInParameter.RBS_CURVE_WIDTH_PARAM, BuiltInParameter.RBS_CURVE_HEIGHT_PARAM })
        {
            var source = from.get_Parameter(parameter);
            var target = to.get_Parameter(parameter);
            if (source is { HasValue: true } && target is { IsReadOnly: false })
            {
                target.Set(source.AsDouble());
            }
        }
    }

    private static double PlanDistance(XYZ a, XYZ b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));

    private static string Describe(XYZ p) => $"({p.X * 304.8:0}, {p.Y * 304.8:0}, {p.Z * 304.8:0})";

    private static string Mark(Element element) => element.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() is { Length: > 0 } mark ? mark : $"element {element.Id.Value}";
}
