using Corefinity.Domain.Documents;

namespace Corefinity.Application.Documents;

/// <summary>Maps file names to formats and checks that a file's first bytes match its claimed format.</summary>
public static class DocumentFormats
{
    private static readonly byte[] ZipSignature = [0x50, 0x4B, 0x03, 0x04];
    private static readonly byte[] PdfSignature = "%PDF-"u8.ToArray();

    public static DocumentFormat FromFileName(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        return Path.GetExtension(fileName).ToUpperInvariant() switch
        {
            ".CSV" => DocumentFormat.Csv,
            ".XLSX" => DocumentFormat.Xlsx,
            ".DOCX" => DocumentFormat.Docx,
            ".PDF" => DocumentFormat.Pdf,
            _ => DocumentFormat.Other,
        };
    }

    /// <summary>
    /// Returns null when the header is plausible for the format, otherwise the reason it is not.
    /// This is a cheap guard against renamed or corrupt files, not a full format validation.
    /// </summary>
    public static string? CheckSignature(DocumentFormat format, ReadOnlySpan<byte> header) => format switch
    {
        DocumentFormat.Xlsx or DocumentFormat.Docx when !header.StartsWith(ZipSignature) =>
            $"The file is not a valid {format.ToString().ToUpperInvariant()} package (Office Open XML files are ZIP archives).",
        DocumentFormat.Pdf when !header.StartsWith(PdfSignature) => "The file does not start with a PDF header.",
        DocumentFormat.Csv when header.Contains((byte)0) => "The file contains binary data and is not a text CSV file.",
        _ => null,
    };
}
