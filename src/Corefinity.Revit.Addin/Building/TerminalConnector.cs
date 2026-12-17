using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;

using Corefinity.Revit.Addin.Logging;

namespace Corefinity.Revit.Addin.Building;

/// <summary>
/// Connects air terminals to the duct runs drawn to them (D-030): when an open duct end lies above a terminal's free
/// duct connector (same plan position within the tolerance, same system classification), a vertical drop of the same
/// duct type and size is created from the terminal up to the duct and joined with an elbow. When a duct instead runs
/// straight over the terminal, the duct is split there and the drop joins it with a tee. Each connection is its own
/// transaction (see <see cref="IsolatedTransaction"/>); one Revit refuses is reported and left unconnected. API thread
/// only, outside a transaction (inside the build's transaction group).
/// </summary>
internal static class TerminalConnector
{
    /// <summary>Room an elbow needs above the drop's bottom besides the duct size (feet, about 50 mm).</summary>
    private const double ElbowAllowance = 50 / 304.8;

    public static string Connect(Document document, Level level, IReadOnlyList<ElementId> terminalIds, List<ElementId> ductIds, double planTolerance)
    {
        if (terminalIds.Count == 0)
        {
            return string.Empty;
        }

        int connected = 0, noDuct = 0, refused = 0;
        var reasons = new List<string>();
        foreach (var terminalId in terminalIds)
        {
            // Read afresh for each terminal: objects do not survive a connection that was rolled back.
            if (document.GetElement(terminalId) is not FamilyInstance terminal
                || terminal.MEPModel?.ConnectorManager?.Connectors.Cast<Connector>().FirstOrDefault(c => c.Domain == Domain.DomainHvac && !c.IsConnected) is not { } connector)
            {
                noDuct++;
                continue;
            }

            var end = ductIds.Select(document.GetElement).OfType<Duct>()
                .SelectMany(d => d.ConnectorManager.Connectors.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.End && !c.IsConnected))
                .Where(e => PlanDistance(e.Origin, connector.Origin) <= planTolerance && e.Origin.Z > connector.Origin.Z && SameSystem(connector, e))
                .OrderBy(e => PlanDistance(e.Origin, connector.Origin))
                .FirstOrDefault();
            string? error;
            if (end is not null)
            {
                var duct = (Duct)end.Owner;
                if (end.Origin.Z - connector.Origin.Z < Size(duct) + ElbowAllowance)
                {
                    error = $"the duct is too close above it for an elbow (needs at least {Math.Ceiling((Size(duct) + ElbowAllowance) * 304.8)} mm)";
                }
                else
                {
                    error = IsolatedTransaction.Run(document, $"Corefinity: connect {Mark(terminal)}", () => DropToEnd(document, level, duct, connector, end));
                }
            }
            else if (FindRunOver(document, connector, ductIds, planTolerance) is { } over)
            {
                if (over.Point.Z - connector.Origin.Z < Size(over.Run) + ElbowAllowance)
                {
                    error = $"the duct is too close above it for a tee (needs at least {Math.Ceiling((Size(over.Run) + ElbowAllowance) * 304.8)} mm)";
                }
                else
                {
                    ElementId? otherId = null;
                    error = IsolatedTransaction.Run(document, $"Corefinity: connect {Mark(terminal)}", () => otherId = TapIntoRun(document, level, over.Run, over.Point, connector));
                    if (error is null && otherId is not null)
                    {
                        ductIds.Add(otherId);
                    }
                }
            }
            else
            {
                noDuct++;
                continue;
            }

            if (error is null)
            {
                connected++;
            }
            else
            {
                refused++;
                reasons.Add($"{Mark(terminal)}: {error}");
                AddinLog.Warning($"Terminal {Mark(terminal)} not connected: {error}");
            }
        }

        var note = $" Connected {connected} of {terminalIds.Count} air terminal(s) to ducts";
        if (noDuct > 0)
        {
            note += $"; {noDuct} had no duct of the same system above them";
        }

        if (refused > 0)
        {
            note += $"; {refused} could not be connected ({string.Join("; ", reasons.Distinct(StringComparer.Ordinal).Take(3))})";
        }

        return note + ".";
    }

    private static void DropToEnd(Document document, Level level, Duct duct, Connector connector, Connector end)
    {
        var systemTypeId = duct.get_Parameter(BuiltInParameter.RBS_DUCT_SYSTEM_TYPE_PARAM)?.AsElementId() ?? ElementId.InvalidElementId;
        var drop = Duct.Create(document, systemTypeId, duct.GetTypeId(), level.Id, new XYZ(end.Origin.X, end.Origin.Y, connector.Origin.Z), end.Origin);
        CopySize(duct, drop);
        document.Regenerate();
        var dropEnds = drop.ConnectorManager.Connectors.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.End).OrderBy(c => c.Origin.Z).ToList();
        dropEnds[0].ConnectTo(connector);
        document.Create.NewElbowFitting(dropEnds[^1], end);
    }

    /// <summary>A horizontal duct of the terminal's system passing straight over it, away from its ends, and the point above the terminal.</summary>
    private static (Duct Run, XYZ Point)? FindRunOver(Document document, Connector connector, List<ElementId> ductIds, double planTolerance)
    {
        foreach (var duct in ductIds.Select(document.GetElement).OfType<Duct>())
        {
            if (duct.Location is not LocationCurve { Curve: Line line } || Math.Abs(line.Direction.Z) > 1e-3 || line.GetEndPoint(0).Z <= connector.Origin.Z || !SameSystem(connector, duct))
            {
                continue;
            }

            var size = Size(duct);
            var start = line.GetEndPoint(0);
            var along = new XYZ(connector.Origin.X - start.X, connector.Origin.Y - start.Y, 0).DotProduct(line.Direction);
            if (along < size * 2 || along > line.Length - (size * 2))
            {
                continue; // too near an end or a fitting for a tee
            }

            var point = start + (line.Direction * along);
            if (PlanDistance(point, connector.Origin) <= planTolerance)
            {
                return (duct, point);
            }
        }

        return null;
    }

    /// <summary>Splits the run above the terminal and joins the halves and a drop to the terminal with a tee; returns the new half's id.</summary>
    private static ElementId TapIntoRun(Document document, Level level, Duct run, XYZ over, Connector connector)
    {
        var systemTypeId = run.get_Parameter(BuiltInParameter.RBS_DUCT_SYSTEM_TYPE_PARAM)?.AsElementId() ?? ElementId.InvalidElementId;
        var drop = Duct.Create(document, systemTypeId, run.GetTypeId(), level.Id, new XYZ(over.X, over.Y, connector.Origin.Z), over);
        CopySize(run, drop);
        var otherId = MechanicalUtils.BreakCurve(document, run.Id, over);
        document.Regenerate();
        var other = (Duct)document.GetElement(otherId);
        var dropEnds = drop.ConnectorManager.Connectors.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.End).OrderBy(c => c.Origin.Z).ToList();
        dropEnds[0].ConnectTo(connector);
        document.Create.NewTeeFitting(EndNear(run, over), EndNear(other, over), dropEnds[^1]);
        return otherId;
    }

    private static Connector EndNear(Duct duct, XYZ point) =>
        duct.ConnectorManager.Connectors.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.End).OrderBy(c => c.Origin.DistanceTo(point)).First();

    private static double Size(Duct duct) => duct.DuctType.Shape == ConnectorProfileType.Round ? duct.Diameter : duct.Height;

    private static double PlanDistance(XYZ a, XYZ b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));

    /// <summary>A terminal whose connector names a supply, return or exhaust system only joins a duct of that system.</summary>
    private static bool SameSystem(Connector terminal, Connector ductEnd) => SameSystem(terminal, (Duct)ductEnd.Owner);

    private static bool SameSystem(Connector terminal, Duct duct)
    {
        var wanted = terminal.DuctSystemType;
        if (wanted is not (DuctSystemType.SupplyAir or DuctSystemType.ReturnAir or DuctSystemType.ExhaustAir))
        {
            return true;
        }

        var systemType = duct.Document.GetElement(duct.get_Parameter(BuiltInParameter.RBS_DUCT_SYSTEM_TYPE_PARAM)?.AsElementId() ?? ElementId.InvalidElementId) as MechanicalSystemType;
        return systemType is null || string.Equals(systemType.SystemClassification.ToString(), wanted.ToString(), StringComparison.Ordinal);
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

    private static string Mark(Element element) => element.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() is { Length: > 0 } mark ? mark : $"element {element.Id.Value}";
}
