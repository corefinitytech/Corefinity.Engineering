using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;

namespace Corefinity.Revit.Addin.Building;

/// <summary>
/// Connects air terminals to the duct runs drawn to them (D-030): when an open duct end lies above a terminal's free
/// duct connector (same plan position within the tolerance, same system classification), a vertical drop of the same
/// duct type and size is created from the terminal up to the duct and joined with an elbow. Each connection is its own
/// sub-transaction; one Revit refuses is reported and left unconnected. API thread only, inside an open transaction.
/// </summary>
internal static class TerminalConnector
{
    /// <summary>Room an elbow needs above the drop's bottom besides the duct size (feet, about 50 mm).</summary>
    private const double ElbowAllowance = 50 / 304.8;

    public static string Connect(Document document, Level level, IReadOnlyList<ElementId> terminalIds, IReadOnlyList<ElementId> ductIds, double planTolerance)
    {
        if (terminalIds.Count == 0)
        {
            return string.Empty;
        }

        var ends = ductIds.Select(document.GetElement).OfType<Duct>()
            .SelectMany(d => d.ConnectorManager.Connectors.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.End && !c.IsConnected))
            .ToList();
        int connected = 0, noDuct = 0, refused = 0;
        var reasons = new List<string>();
        foreach (var terminal in terminalIds.Select(document.GetElement).OfType<FamilyInstance>())
        {
            var connector = terminal.MEPModel?.ConnectorManager?.Connectors.Cast<Connector>()
                .FirstOrDefault(c => c.Domain == Domain.DomainHvac && !c.IsConnected);
            if (connector is null)
            {
                noDuct++;
                continue;
            }

            var end = ends
                .Where(e => PlanDistance(e.Origin, connector.Origin) <= planTolerance && e.Origin.Z > connector.Origin.Z && SameSystem(connector, e))
                .OrderBy(e => PlanDistance(e.Origin, connector.Origin))
                .FirstOrDefault();
            if (end is null)
            {
                noDuct++;
                continue;
            }

            var duct = (Duct)end.Owner;
            var size = duct.DuctType.Shape == ConnectorProfileType.Round ? duct.Diameter : duct.Height;
            if (end.Origin.Z - connector.Origin.Z < size + ElbowAllowance)
            {
                refused++;
                reasons.Add($"{Mark(terminal)}: the duct is too close above it for an elbow (needs at least {Math.Ceiling((size + ElbowAllowance) * 304.8)} mm)");
                continue;
            }

            using var sub = new SubTransaction(document);
            sub.Start();
            try
            {
                var systemTypeId = duct.get_Parameter(BuiltInParameter.RBS_DUCT_SYSTEM_TYPE_PARAM)?.AsElementId() ?? ElementId.InvalidElementId;
                var bottom = new XYZ(end.Origin.X, end.Origin.Y, connector.Origin.Z);
                var top = new XYZ(end.Origin.X, end.Origin.Y, end.Origin.Z);
                var drop = Duct.Create(document, systemTypeId, duct.GetTypeId(), level.Id, bottom, top);
                CopySize(duct, drop);
                document.Regenerate();
                var dropEnds = drop.ConnectorManager.Connectors.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.End).ToList();
                var lower = dropEnds.OrderBy(c => c.Origin.Z).First();
                var upper = dropEnds.OrderBy(c => c.Origin.Z).Last();
                lower.ConnectTo(connector);
                document.Create.NewElbowFitting(upper, end);
                sub.Commit();
                ends.Remove(end);
                connected++;
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                sub.RollBack();
                refused++;
                reasons.Add($"{Mark(terminal)}: {ex.Message}");
            }
        }

        var note = $" Connected {connected} of {terminalIds.Count} air terminal(s) to ducts";
        if (noDuct > 0)
        {
            note += $"; {noDuct} had no open duct end of the same system above them";
        }

        if (refused > 0)
        {
            note += $"; {refused} could not be connected ({string.Join("; ", reasons.Distinct(StringComparer.Ordinal).Take(3))})";
        }

        return note + ".";
    }

    private static double PlanDistance(XYZ a, XYZ b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));

    /// <summary>A terminal whose connector names a supply, return or exhaust system only joins a duct of that system.</summary>
    private static bool SameSystem(Connector terminal, Connector ductEnd)
    {
        var wanted = terminal.DuctSystemType;
        if (wanted is not (DuctSystemType.SupplyAir or DuctSystemType.ReturnAir or DuctSystemType.ExhaustAir))
        {
            return true;
        }

        var duct = (Duct)ductEnd.Owner;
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
