using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;

using Corefinity.Revit.Addin.Logging;

namespace Corefinity.Revit.Addin.Building;

/// <summary>
/// Connects placed equipment to the duct run drawn up to it (D-030). For each free duct connector of a unit, the
/// nearest open duct end of the same system classification within <see cref="MaxPlanDistance"/> in plan is routed to
/// with at most three straight pieces of the duct's own type and size, joined by elbows:
/// out of the connector (a short stub when it faces sideways), up or down to the duct's height, across to the duct's
/// axis, and along the axis into the duct end. Only orthogonal routes are made; a unit whose connector or duct end
/// does not allow one is reported and left unconnected. Each connection is its own sub-transaction.
/// API thread only, inside an open transaction.
/// </summary>
internal static class EquipmentConnector
{
    /// <summary>How far (feet, 3 m) in plan a duct end may be from the connector it is routed to.</summary>
    private const double MaxPlanDistance = 3000 / 304.8;

    /// <summary>Straight run out of a sideways connector before turning (feet, 300 mm).</summary>
    private const double Stub = 300 / 304.8;

    private const double Tolerance = 1 / 304.8;

    public static string Connect(Document document, Level level, IReadOnlyList<ElementId> equipmentIds, IReadOnlyList<ElementId> ductIds)
    {
        if (equipmentIds.Count == 0 || ductIds.Count == 0)
        {
            return string.Empty;
        }

        var ends = ductIds.Select(document.GetElement).OfType<Duct>()
            .SelectMany(d => d.ConnectorManager.Connectors.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.End && !c.IsConnected))
            .ToList();
        int connected = 0, refused = 0;
        var reasons = new List<string>();
        foreach (var unit in equipmentIds.Select(document.GetElement).OfType<FamilyInstance>())
        {
            var connectors = unit.MEPModel?.ConnectorManager?.Connectors.Cast<Connector>()
                .Where(c => c.Domain == Domain.DomainHvac && !c.IsConnected).ToList() ?? [];
            foreach (var connector in connectors)
            {
                var end = ends
                    .Where(e => PlanDistance(e.Origin, connector.Origin) <= MaxPlanDistance && SameSystem(connector, e))
                    .OrderBy(e => PlanDistance(e.Origin, connector.Origin))
                    .FirstOrDefault();
                if (end is null)
                {
                    continue;
                }

                AddinLog.Info($"Routing {Mark(unit)} {connector.DuctSystemType} connector at {Describe(connector.Origin)} facing {Describe(connector.CoordinateSystem.BasisZ)} to duct end at {Describe(end.Origin)}.");
                var route = Route(connector, end, out var why);
                if (route is null)
                {
                    refused++;
                    reasons.Add($"{Mark(unit)}: {why}");
                    continue;
                }

                using var sub = new SubTransaction(document);
                sub.Start();
                try
                {
                    Build(document, level, (Duct)end.Owner, connector, end, route);
                    sub.Commit();
                    ends.Remove(end);
                    connected++;
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException ex)
                {
                    sub.RollBack();
                    refused++;
                    reasons.Add($"{Mark(unit)}: {ex.Message}");
                }
                catch (InvalidOperationException ex)
                {
                    sub.RollBack();
                    refused++;
                    reasons.Add($"{Mark(unit)}: {ex.Message}");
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

    /// <summary>The corner points from the connector to the duct end, or null with the reason.</summary>
    private static List<XYZ>? Route(Connector connector, Connector end, out string why)
    {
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
            current += facing * Stub;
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
            why = "the duct ends on the far side of it";
            return null;
        }

        points.Add(end.Origin + (axis * along));
        points.Add(end.Origin);
        return Simplify(points);
    }

    private static void Build(Document document, Level level, Duct duct, Connector connector, Connector end, List<XYZ> points)
    {
        var systemTypeId = duct.get_Parameter(BuiltInParameter.RBS_DUCT_SYSTEM_TYPE_PARAM)?.AsElementId() ?? ElementId.InvalidElementId;
        var minimum = (duct.DuctType.Shape == ConnectorProfileType.Round ? duct.Diameter : Math.Max(duct.Width, duct.Height)) * 1.5;
        var pieces = new List<Duct>();
        for (var i = 0; i < points.Count - 1; i++)
        {
            if (points[i].DistanceTo(points[i + 1]) < minimum && pieces.Count > 0)
            {
                throw new InvalidOperationException($"a piece of the route is shorter than {Math.Ceiling(minimum * 304.8)} mm, too short for its elbows");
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

        // The last piece runs along the duct's axis into its end.
        var last = EndAt(pieces[^1], points[^1]);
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

    private static bool SameSystem(Connector unit, Connector ductEnd)
    {
        var wanted = unit.DuctSystemType;
        if (wanted is not (DuctSystemType.SupplyAir or DuctSystemType.ReturnAir or DuctSystemType.ExhaustAir))
        {
            return false;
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
