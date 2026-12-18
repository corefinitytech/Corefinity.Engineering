using Autodesk.Revit.DB;

using Corefinity.Contracts.Revit;

namespace Corefinity.Revit.Addin.Building;

/// <summary>
/// Reads the beams (structural framing with a straight location line) of a model and of its loaded links, in the host
/// model's coordinates, so ducts can be kept below them. Read-only; API thread only.
/// </summary>
internal static class BeamReader
{
    /// <summary>Width used when a beam is not square to the model's axes and its bounding box cannot give it.</summary>
    private const double UnknownWidthMm = 300;

    public static IReadOnlyList<CatalogBeam> Read(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var beams = new List<CatalogBeam>();
        beams.AddRange(ReadDocument(document, Transform.Identity, "host"));
        foreach (var link in new FilteredElementCollector(document).OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>())
        {
            if (link.GetLinkDocument() is { } linked)
            {
                beams.AddRange(ReadDocument(linked, link.GetTotalTransform(), linked.Title));
            }
        }

        return beams;
    }

    private static IEnumerable<CatalogBeam> ReadDocument(Document document, Transform transform, string source)
    {
        foreach (var beam in new FilteredElementCollector(document).OfCategory(BuiltInCategory.OST_StructuralFraming).WhereElementIsNotElementType().OfType<FamilyInstance>())
        {
            if (beam.Location is not LocationCurve { Curve: Line line } || beam.get_BoundingBox(null) is not { } box)
            {
                continue;
            }

            var a = transform.OfPoint(line.GetEndPoint(0));
            var b = transform.OfPoint(line.GetEndPoint(1));
            var low = transform.OfPoint(box.Min).Z;
            var high = transform.OfPoint(box.Max).Z;
            var direction = (b - a).Normalize();
            var dx = Math.Abs(box.Max.X - box.Min.X);
            var dy = Math.Abs(box.Max.Y - box.Min.Y);
            var width = Math.Abs(direction.X) > 0.996 ? dy : Math.Abs(direction.Y) > 0.996 ? dx : UnknownWidthMm / 304.8;
            yield return new CatalogBeam(source, Mm(a.X), Mm(a.Y), Mm(b.X), Mm(b.Y), Mm(Math.Min(low, high)), Mm(Math.Max(low, high)), Mm(width));
        }
    }

    private static double Mm(double feet) => Math.Round(feet * 304.8, 1);
}
