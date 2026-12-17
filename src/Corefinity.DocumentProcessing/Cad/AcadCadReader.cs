using System.Text.RegularExpressions;

using ACadSharp;
using ACadSharp.Entities;
using ACadSharp.IO;
using ACadSharp.Types.Units;

using Corefinity.Contracts.Cad;

using CSMath;

namespace Corefinity.DocumentProcessing.Cad;

/// <summary>
/// Reads DWG (AC1014 to AC1032) and DXF with ACadSharp (MIT, D-030). Only model-space entities are read: block
/// references with their attributes, lines, polylines without arcs, and texts. Nothing in the drawing is executed.
/// Coordinates are converted to millimetres from the drawing's insertion units; a unitless drawing is read as
/// millimetres, with a warning.
/// </summary>
public sealed partial class AcadCadReader : Corefinity.Contracts.Cad.ICadReader
{
    public const long MaxFileBytes = 200L * 1024 * 1024;
    public const int MaxEntities = 500_000;

    public IReadOnlyList<string> FileExtensions { get; } = [".dwg", ".dxf"];

    public CadLayout Read(string path, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var info = new FileInfo(path);
        if (!info.Exists)
        {
            throw new CadReadException($"The drawing '{path}' does not exist.");
        }

        if (info.Length > MaxFileBytes)
        {
            throw new CadReadException($"The drawing is larger than {MaxFileBytes / (1024 * 1024)} MB.");
        }

        var warnings = new List<string>();
        void Notify(object? sender, NotificationEventArgs e)
        {
            if (e.NotificationType is NotificationType.Error && warnings.Count < 50)
            {
                warnings.Add(e.Message);
            }
        }

        CadDocument document;
        try
        {
            document = info.Extension.ToLowerInvariant() switch
            {
                ".dwg" => DwgReader.Read(path, Notify),
                ".dxf" => DxfReader.Read(path, Notify),
                var other => throw new CadReadException($"'{other}' is not a drawing type this reader handles. Use DWG or DXF."),
            };
        }
#pragma warning disable CA1031 // The library throws many exception types for damaged or unsupported files; all mean "cannot read".
        catch (Exception ex) when (ex is not CadReadException and not OperationCanceledException)
#pragma warning restore CA1031
        {
            throw new CadReadException($"The drawing could not be read: {ex.Message}", ex);
        }

        var (units, scale) = Units(document.Header.InsUnits);
        if (document.Header.InsUnits == UnitsType.Unitless)
        {
            warnings.Add("The drawing has no insertion units; it is read as millimetres.");
        }

        var blocks = new List<CadBlock>();
        var polylines = new List<CadPolyline>();
        var labels = new List<CadLabel>();
        var count = 0;
        foreach (var entity in document.Entities)
        {
            if (++count > MaxEntities)
            {
                warnings.Add($"Only the first {MaxEntities} entities were read.");
                break;
            }

            if (count % 1000 == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var layer = entity.Layer?.Name ?? "0";
            switch (entity)
            {
                case Insert insert:
                    {
                        var attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        foreach (var attribute in insert.Attributes)
                        {
                            if (!string.IsNullOrWhiteSpace(attribute.Tag) && !string.IsNullOrWhiteSpace(attribute.Value))
                            {
                                attributes[attribute.Tag.Trim()] = attribute.Value.Trim();
                            }
                        }

                        var mirrored = insert.Normal.Z < 0;
                        var rotation = insert.Rotation * 180 / Math.PI;
                        blocks.Add(new CadBlock(
                            insert.Block?.Name ?? string.Empty,
                            layer,
                            Point(insert.InsertPoint, insert.Normal, scale),
                            Normalize(mirrored ? 180 - rotation : rotation),
                            attributes));
                        break;
                    }

                case Line line:
                    polylines.Add(new CadPolyline(layer, [Point(line.StartPoint, XYZ.AxisZ, scale), Point(line.EndPoint, XYZ.AxisZ, scale)]));
                    break;
                case LwPolyline lw when lw.Vertices.Count >= 2:
                    if (lw.Vertices.Any(v => Math.Abs(v.Bulge) > 1e-9))
                    {
                        warnings.Add($"A polyline with arcs on layer '{layer}' was read as straight segments.");
                    }

                    var points = lw.Vertices.Select(v => Point(new XYZ(v.Location.X, v.Location.Y, 0), lw.Normal, scale)).ToList();
                    if (lw.IsClosed)
                    {
                        points.Add(points[0]);
                    }

                    polylines.Add(new CadPolyline(layer, points));
                    break;
                case TextEntity text when !string.IsNullOrWhiteSpace(text.Value):
                    labels.Add(new CadLabel(layer, Point(text.InsertPoint, text.Normal, scale), text.Value.Trim()));
                    break;
                case MText mtext when !string.IsNullOrWhiteSpace(mtext.Value):
                    var plain = CleanMText(mtext.Value);
                    if (plain.Length > 0)
                    {
                        labels.Add(new CadLabel(layer, Point(mtext.InsertPoint, XYZ.AxisZ, scale), plain));
                    }

                    break;
            }
        }

        return new CadLayout(info.Name, units, scale, blocks, polylines, labels, warnings);
    }

    private static CadPoint Point(XYZ p, XYZ normal, double scale) =>
        new((normal.Z < 0 ? -p.X : p.X) * scale, p.Y * scale);

    private static double Normalize(double degrees)
    {
        var d = degrees % 360;
        return Math.Round(d < 0 ? d + 360 : d, 6);
    }

    private static (string Name, double MillimetresPerUnit) Units(UnitsType units) => units switch
    {
        UnitsType.Millimeters or UnitsType.Unitless => ("millimetres", 1),
        UnitsType.Centimeters => ("centimetres", 10),
        UnitsType.Meters => ("metres", 1000),
        UnitsType.Inches => ("inches", 25.4),
        UnitsType.Feet => ("feet", 304.8),
        _ => throw new CadReadException($"The drawing's insertion units ({units}) are not supported. Use millimetres, centimetres, metres, inches or feet."),
    };

    /// <summary>Removes MText formatting codes (\P paragraphs become new lines; {\f...;}, \H, \C and similar are dropped).</summary>
    private static string CleanMText(string value)
    {
        var text = value.Replace("\\P", "\n", StringComparison.Ordinal);
        text = FormatCode().Replace(text, string.Empty);
        return text.Replace("{", string.Empty, StringComparison.Ordinal).Replace("}", string.Empty, StringComparison.Ordinal).Trim();
    }

    [GeneratedRegex(@"\\[A-Za-z][^;\\{}]*;|\\[LlOoKk~]", RegexOptions.CultureInvariant)]
    private static partial Regex FormatCode();
}
