using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;

namespace Corefinity.Revit.Addin.Building;

/// <summary>
/// Joins duct ends that meet with fittings from each duct type's routing preferences (D-030): two ends make an elbow
/// (or a union when they are in line), three make a tee (the two in line are the main), four make a cross. Each joint
/// is its own transaction (see <see cref="IsolatedTransaction"/>), because Revit reports some joints it cannot keep
/// (a fitting longer than the duct it sits on) only when a transaction ends: such a joint is rolled back alone,
/// reported, and the rest of the build stays. API thread only, outside a transaction (inside the build's group).
/// </summary>
internal static class DuctJoiner
{
    public static string Join(Document document, IReadOnlyList<ElementId> ductIds, double tolerance)
    {
        // Ends are remembered by duct and position: connector objects do not survive a rolled-back transaction.
        var ends = new List<(ElementId Duct, XYZ Origin)>();
        foreach (var id in ductIds)
        {
            if (document.GetElement(id) is Duct duct)
            {
                ends.AddRange(duct.ConnectorManager.Connectors.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.End && !c.IsConnected).Select(c => (id, c.Origin)));
            }
        }

        var groups = new List<List<(ElementId Duct, XYZ Origin)>>();
        foreach (var end in ends)
        {
            var group = groups.FirstOrDefault(g => g[0].Origin.DistanceTo(end.Origin) <= tolerance);
            if (group is null)
            {
                groups.Add([end]);
            }
            else
            {
                group.Add(end);
            }
        }

        int made = 0, refused = 0, open = 0;
        var reasons = new List<string>();
        foreach (var group in groups)
        {
            if (group.Count == 1)
            {
                open++;
                continue;
            }

            string? why = null;
            var error = IsolatedTransaction.Run(document, "Corefinity: join ducts", () =>
            {
                var connectors = group.Select(e => Find(document, e.Duct, e.Origin)).ToList();
                if (connectors.Any(c => c is null))
                {
                    why = "a duct end moved";
                    return;
                }

                var g = connectors.Select(c => c!).ToList();
                var fitting = g.Count switch
                {
                    2 when InLine(g[0], g[1]) => document.Create.NewUnionFitting(g[0], g[1]),
                    2 => document.Create.NewElbowFitting(g[0], g[1]),
                    3 => Tee(document, g),
                    4 => Cross(document, g),
                    _ => null,
                };
                if (fitting is null)
                {
                    why = $"{g.Count} ducts meet at one point";
                }
            });
            if (error is null && why is null)
            {
                made++;
            }
            else
            {
                refused++;
                reasons.Add(why ?? error!);
                Logging.AddinLog.Warning($"Duct joint at {group[0].Origin.X * 304.8:0},{group[0].Origin.Y * 304.8:0} mm not made: {why ?? error}");
            }
        }

        var note = $" Joined {made} duct junction(s) with fittings";
        if (refused > 0)
        {
            note += $"; {refused} could not be joined ({string.Join("; ", reasons.Distinct(StringComparer.Ordinal).Take(3))})";
        }

        return note + $"; {open} open duct end(s).";
    }

    private static Connector? Find(Document document, ElementId ductId, XYZ origin) =>
        (document.GetElement(ductId) as Duct)?.ConnectorManager.Connectors.Cast<Connector>()
            .Where(c => c.ConnectorType == ConnectorType.End && !c.IsConnected && c.Origin.DistanceTo(origin) < 1e-6)
            .FirstOrDefault();

    private static bool InLine(Connector a, Connector b) =>
        a.CoordinateSystem.BasisZ.DotProduct(b.CoordinateSystem.BasisZ) < -0.999;

    private static FamilyInstance? Tee(Document document, List<Connector> group)
    {
        for (var i = 0; i < 3; i++)
        {
            for (var j = i + 1; j < 3; j++)
            {
                if (InLine(group[i], group[j]))
                {
                    var branch = group[3 - i - j];
                    return document.Create.NewTeeFitting(group[i], group[j], branch);
                }
            }
        }

        return null;
    }

    private static FamilyInstance? Cross(Document document, List<Connector> group)
    {
        var first = group[0];
        var opposite = group.Skip(1).FirstOrDefault(c => InLine(first, c));
        if (opposite is null)
        {
            return null;
        }

        var others = group.Where(c => c != first && c != opposite).ToList();
        return InLine(others[0], others[1]) ? document.Create.NewCrossFitting(first, opposite, others[0], others[1]) : null;
    }
}
