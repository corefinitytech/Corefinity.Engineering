namespace Corefinity.Contracts.Extraction;

/// <summary>
/// One adapter per input format (master specification §6, Layer 2). Implementations live in
/// Corefinity.DocumentProcessing; the application chooses one by <see cref="FileExtension"/>.
/// </summary>
public interface IDocumentExtractor
{
    /// <summary>Lower-case extension handled, including the dot, for example <c>.xlsx</c>.</summary>
    string FileExtension { get; }

    /// <summary>
    /// Reads the content. Throws <see cref="DocumentExtractionException"/> when the file cannot be read as this
    /// format. Never executes macros, formulas or embedded content.
    /// </summary>
    ExtractedContent Extract(Stream content, CancellationToken cancellationToken);
}

/// <summary>The file could not be read by the adapter for its format.</summary>
public sealed class DocumentExtractionException : Exception
{
    public DocumentExtractionException()
    {
    }

    public DocumentExtractionException(string message)
        : base(message)
    {
    }

    public DocumentExtractionException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Limits that stop a malformed or unexpectedly large file from exhausting memory or the database.</summary>
public static class ExtractionLimits
{
    public const int MaxCells = 250_000;
    public const int MaxParagraphs = 50_000;
    public const int MaxCellTextLength = 4000;
}
