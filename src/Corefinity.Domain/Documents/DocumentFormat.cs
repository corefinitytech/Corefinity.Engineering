namespace Corefinity.Domain.Documents;

/// <summary>
/// The file format of a document. Registering a format does not mean Corefinity can interpret it: extraction
/// support is decided per format by the document-processing adapters (master specification §3).
/// </summary>
public enum DocumentFormat
{
    /// <summary>A format Corefinity stores but has no extraction adapter for.</summary>
    Other = 0,
    Csv = 1,
    Xlsx = 2,
    Docx = 3,
    Pdf = 4,
}
