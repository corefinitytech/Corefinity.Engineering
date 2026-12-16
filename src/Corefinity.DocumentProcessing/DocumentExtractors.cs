using Corefinity.Contracts.Extraction;
using Corefinity.DocumentProcessing.Csv;
using Corefinity.DocumentProcessing.Excel;
using Corefinity.DocumentProcessing.Word;

namespace Corefinity.DocumentProcessing;

/// <summary>The adapters this build ships. PDF, OCR and drawings are not supported yet and are not listed.</summary>
public static class DocumentExtractors
{
    public static IReadOnlyList<IDocumentExtractor> CreateDefault() =>
    [
        new CsvExtractor(),
        new XlsxExtractor(),
        new DocxExtractor(),
    ];
}
