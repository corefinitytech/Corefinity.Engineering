using Corefinity.Contracts.Extraction;

namespace Corefinity.DocumentProcessing.Common;

/// <summary>Collects rows and enforces <see cref="ExtractionLimits"/> consistently across adapters.</summary>
internal sealed class ContentBuilder
{
    private readonly List<ExtractedTable> _tables = [];
    private readonly List<ExtractedParagraph> _paragraphs = [];
    private readonly List<string> _warnings = [];
    private int _cells;

    public IList<string> Warnings => _warnings;

    public void Warn(string warning)
    {
        if (!_warnings.Contains(warning))
        {
            _warnings.Add(warning);
        }
    }

    /// <summary>Normalises cell text and applies the length limit. Returns null for empty text.</summary>
    public string? CellText(string? raw, string location)
    {
        var text = raw?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        if (text.Length > ExtractionLimits.MaxCellTextLength)
        {
            Warn($"{location}: text longer than {ExtractionLimits.MaxCellTextLength} characters was truncated.");
            text = text[..ExtractionLimits.MaxCellTextLength];
        }

        return text;
    }

    /// <summary>Adds a table; header row = first non-empty row. Throws when the cell limit is exceeded.</summary>
    public void AddTable(ExtractedTableKind kind, string? sheetName, int tableNumber, string? headingPath, IReadOnlyList<ExtractedRow> rows)
    {
        _cells += rows.Sum(r => r.Cells.Count);
        if (_cells > ExtractionLimits.MaxCells)
        {
            throw new DocumentExtractionException($"The file has more than {ExtractionLimits.MaxCells:N0} non-empty cells, which exceeds the extraction limit.");
        }

        _tables.Add(new ExtractedTable(kind, sheetName, tableNumber, headingPath, rows.Count == 0 ? null : rows[0].RowNumber, rows));
    }

    public void AddParagraph(string text, int? headingLevel, string? headingPath)
    {
        if (_paragraphs.Count >= ExtractionLimits.MaxParagraphs)
        {
            throw new DocumentExtractionException($"The document has more than {ExtractionLimits.MaxParagraphs:N0} paragraphs, which exceeds the extraction limit.");
        }

        _paragraphs.Add(new ExtractedParagraph(_paragraphs.Count + 1, text, headingLevel, headingPath));
    }

    public ExtractedContent Build() => new(_tables, _paragraphs, _warnings);
}
