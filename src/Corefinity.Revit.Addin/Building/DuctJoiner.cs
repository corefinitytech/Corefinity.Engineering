using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;

namespace Corefinity.Revit.Addin.Building;

/// <summary>
/// Joins duct ends that meet with fittings from each duct type's routing preferences (D-030): two ends make an elbow
/// (or a union when they are in line), three make a tee (the two in line are the main), four make a cross. Each joint
/// is its own sub-transaction, so a joint Revit refuses leaves the ducts unjoined and is reported. API thread only,
/// inside an open transaction.
/// </summary>
internal static class DuctJoiner
{
    public static string Join(Document document, IReadOnlyList<ElementId> ductIds, double tolerance)
    {
        var ends = new List<Connector>();
        foreach (var id in ductIds)
        {
            if (document.GetElement(id) is Duct duct)
            {
                ends.AddRange(duct.ConnectorManager.Connectors.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.End && !c.IsConnected));
            }
        }

        var groups = new List<List<Connector>>();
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

            using var sub = new SubTransaction(document);
            sub.Start();
            try
            {
                var fitting = group.Count switch
                {
                    2 when InLine(group[0], group[1]) => document.Create.NewUnionFitting(group[0], group[1]),
                    2 => document.Create.NewElbowFitting(group[0], group[1]),
                    3 => Tee(document, group),
                    4 => Cross(document, group),
                    _ => null,
                };
                if (fitting is null)
                {
                    sub.RollBack();
                    refused++;
                    reasons.Add($"{group.Count} ducts meet at one point");
                    continue;
                }

                sub.Commit();
                made++;
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                sub.RollBack();
                refused++;
                reasons.Add(ex.Message);
            }
        }

        var note = $" Joined {made} duct junction(s) with fittings";
        if (refused > 0)
        {
            note += $"; {refused} could not be joined ({string.Join("; ", reasons.Distinct(StringComparer.Ordinal).Take(3))})";
        }

        return note + $"; {open} open duct end(s).";
    }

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
