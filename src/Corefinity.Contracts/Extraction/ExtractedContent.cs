namespace Corefinity.Contracts.Extraction;

/// <summary>
/// What a document adapter read from one file: tables (worksheets, CSV, DOCX tables) and paragraphs, each with
/// the location needed to build a source reference. It is a faithful reading of the file, not an interpretation:
/// no tags, attributes or units are inferred here.
/// </summary>
/// <param name="Tables">Tabular content in document order.</param>
/// <param name="Paragraphs">Body paragraphs outside tables, in document order. Empty paragraphs are omitted.</param>
/// <param name="Warnings">Things the adapter could not read or deliberately skipped (merged cells, formulas without
/// cached values, truncation, encoding fallback). Shown to the engineer; never silently dropped.</param>
public sealed record ExtractedContent(
    IReadOnlyList<ExtractedTable> Tables,
    IReadOnlyList<ExtractedParagraph> Paragraphs,
    IReadOnlyList<string> Warnings)
{
    public int CellCount => Tables.Sum(t => t.Rows.Sum(r => r.Cells.Count));
}

/// <summary>A table of cells.</summary>
/// <param name="Kind">Whether this is a spreadsheet (worksheet or CSV) or a table inside a text document.</param>
/// <param name="SheetName">Worksheet name for XLSX; null for CSV and DOCX.</param>
/// <param name="TableNumber">1-based table position within the document (DOCX) or workbook order (XLSX); 1 for CSV.</param>
/// <param name="HeadingPath">For DOCX, the headings enclosing the table; otherwise null.</param>
/// <param name="HeaderRowNumber">Row treated as the header (the first non-empty row), or null if the table is empty.</param>
/// <param name="Rows">Non-empty rows, including the header row.</param>
public sealed record ExtractedTable(
    ExtractedTableKind Kind,
    string? SheetName,
    int TableNumber,
    string? HeadingPath,
    int? HeaderRowNumber,
    IReadOnlyList<ExtractedRow> Rows)
{
    /// <summary>Header text for a column, when a header row exists and has text in that column.</summary>
    public string? HeaderFor(int columnNumber)
    {
        if (HeaderRowNumber is null)
        {
            return null;
        }

        var header = Rows.FirstOrDefault(r => r.RowNumber == HeaderRowNumber);
        var text = header?.Cells.FirstOrDefault(c => c.ColumnNumber == columnNumber)?.Text;
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }
}

public enum ExtractedTableKind
{
    Spreadsheet = 1,
    DocumentTable = 2,
}

/// <param name="RowNumber">1-based row as a spreadsheet application shows it.</param>
/// <param name="Cells">Non-empty cells only.</param>
public sealed record ExtractedRow(int RowNumber, IReadOnlyList<ExtractedCell> Cells);

/// <param name="ColumnNumber">1-based column (A = 1).</param>
/// <param name="Text">The value as text: shared/inline strings as written, numbers in invariant culture.</param>
/// <param name="ValueType">The type the source declared for the cell. CSV cells are always text.</param>
public sealed record ExtractedCell(int ColumnNumber, string Text, ExtractedValueType ValueType);

/// <summary>Cell type as stored in the source file. No guessing: CSV values are text.</summary>
public enum ExtractedValueType
{
    Text = 1,
    Number = 2,
    Boolean = 3,
    Error = 4,
}

/// <param name="ParagraphNumber">1-based position among non-empty body paragraphs outside tables.</param>
/// <param name="Text">Paragraph text with runs joined; tabs and line breaks preserved as whitespace.</param>
/// <param name="HeadingLevel">1–9 for headings (from the paragraph style or outline level); null for body text.</param>
/// <param name="HeadingPath">Enclosing headings, outermost first, joined with " › " (includes this heading when it is one).</param>
public sealed record ExtractedParagraph(int ParagraphNumber, string Text, int? HeadingLevel, string? HeadingPath)
{
    public bool IsHeading => HeadingLevel is not null;
}
