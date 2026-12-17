namespace Corefinity.Contracts.Cad;

/// <summary>
/// A plan drawing reduced to what the HVAC builder needs (D-030): the blocks placed in model space, the lines and
/// polylines, and the texts, on their layers. Coordinates are millimetres in the drawing's own frame (converted from
/// the drawing's insertion units). Implementations live in Corefinity.DocumentProcessing.
/// </summary>
public sealed record CadLayout(
    string SourceName,
    string Units,
    double MillimetresPerUnit,
    IReadOnlyList<CadBlock> Blocks,
    IReadOnlyList<CadPolyline> Polylines,
    IReadOnlyList<CadLabel> Labels,
    IReadOnlyList<string> Warnings);

/// <summary>A block reference in model space: its name, layer, insertion point, rotation and attribute values.</summary>
public sealed record CadBlock(string Name, string Layer, CadPoint Position, double RotationDegrees, IReadOnlyDictionary<string, string> Attributes);

/// <summary>A line, or an open or closed polyline without arcs, as its vertices in order.</summary>
public sealed record CadPolyline(string Layer, IReadOnlyList<CadPoint> Points);

/// <summary>A single-line or multiline text.</summary>
public sealed record CadLabel(string Layer, CadPoint Position, string Text);

/// <summary>A plan point in millimetres.</summary>
public readonly record struct CadPoint(double X, double Y)
{
    public double DistanceTo(CadPoint other) => Math.Sqrt(((X - other.X) * (X - other.X)) + ((Y - other.Y) * (Y - other.Y)));
}

/// <summary>Reads a DWG or DXF drawing.</summary>
public interface ICadReader
{
    /// <summary>Lower-case extensions handled, including the dot.</summary>
    IReadOnlyList<string> FileExtensions { get; }

    /// <summary>Reads the file. Throws <see cref="CadReadException"/> when it cannot be read as a drawing.</summary>
    CadLayout Read(string path, CancellationToken cancellationToken);
}

/// <summary>The file could not be read as a drawing.</summary>
public sealed class CadReadException : Exception
{
    public CadReadException()
    {
    }

    public CadReadException(string message)
        : base(message)
    {
    }

    public CadReadException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
