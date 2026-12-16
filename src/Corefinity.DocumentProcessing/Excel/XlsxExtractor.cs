using System.Globalization;
using System.Text.RegularExpressions;

using Corefinity.Contracts.Extraction;
using Corefinity.DocumentProcessing.Common;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace Corefinity.DocumentProcessing.Excel;

/// <summary>
/// Reads every worksheet of an XLSX workbook with the Open XML SDK. Values are the stored values: shared and inline
/// strings, numbers (invariant culture) and booleans. Formulas are never evaluated; their cached result is used, and
/// a formula without a cached result is reported. Number formats (dates, percentages) are not applied, so a date
/// appears as its serial number: interpretation decides what it means.
/// </summary>
public sealed partial class XlsxExtractor : IDocumentExtractor
{
    public string FileExtension => ".xlsx";

    public ExtractedContent Extract(Stream content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var builder = new ContentBuilder();

        SpreadsheetDocument document;
        try
        {
            document = SpreadsheetDocument.Open(content, false, new OpenSettings { AutoSave = false });
        }
        catch (Exception ex) when (IsMalformedPackage(ex))
        {
            throw new DocumentExtractionException($"The file is not a readable XLSX workbook: {ex.Message}", ex);
        }

        try
        {
            using (document)
            {
                var workbookPart = document.WorkbookPart ?? throw new DocumentExtractionException("The workbook has no workbook part.");
                var sharedStrings = workbookPart.SharedStringTablePart?.SharedStringTable?.Elements<SharedStringItem>().Select(ItemText).ToArray() ?? [];
                var sheets = workbookPart.Workbook?.Sheets?.Elements<Sheet>().ToList() ?? [];

                var tableNumber = 0;
                foreach (var sheet in sheets)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var name = sheet.Name?.Value ?? "Sheet";
                    if (sheet.Id?.Value is not { } relationshipId || workbookPart.GetPartById(relationshipId) is not WorksheetPart worksheetPart)
                    {
                        builder.Warn($"Sheet '{name}' is not a worksheet (for example a chart sheet) and was skipped.");
                        continue;
                    }

                    if (sheet.State?.Value is { } state && state != SheetStateValues.Visible)
                    {
                        builder.Warn($"Sheet '{name}' is hidden in Excel; its content was extracted anyway.");
                    }

                    tableNumber++;
                    builder.AddTable(ExtractedTableKind.Spreadsheet, name, tableNumber, null, ReadRows(worksheetPart, name, sharedStrings, builder, cancellationToken));
                }
            }
        }
        catch (Exception ex) when (IsMalformedPackage(ex))
        {
            throw new DocumentExtractionException($"The file is not a readable XLSX workbook: {ex.Message}", ex);
        }

        return builder.Build();
    }

    private static List<ExtractedRow> ReadRows(WorksheetPart part, string sheetName, string[] sharedStrings, ContentBuilder builder, CancellationToken cancellationToken)
    {
        var worksheet = part.Worksheet;
        if (worksheet?.GetFirstChild<MergeCells>() is { } merges && merges.Any())
        {
            builder.Warn($"Sheet '{sheetName}' has merged cells; only the top-left cell of each merged range holds a value.");
        }

        var rows = new List<ExtractedRow>();
        var data = worksheet?.GetFirstChild<SheetData>();
        if (data is null)
        {
            return rows;
        }

        var implicitRow = 0;
        foreach (var row in data.Elements<Row>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rowNumber = (int?)row.RowIndex?.Value ?? implicitRow + 1;
            implicitRow = rowNumber;

            var cells = new List<ExtractedCell>();
            var implicitColumn = 0;
            foreach (var cell in row.Elements<Cell>())
            {
                var column = cell.CellReference?.Value is { } reference ? ColumnFromReference(reference) : implicitColumn + 1;
                implicitColumn = column;
                var location = $"Sheet '{sheetName}' {ColumnLetters(column)}{rowNumber}";
                var (text, type) = ReadCell(cell, sharedStrings, builder, location);
                var value = builder.CellText(text, location);
                if (value is not null)
                {
                    cells.Add(new ExtractedCell(column, value, type));
                }
            }

            if (cells.Count > 0)
            {
                rows.Add(new ExtractedRow(rowNumber, cells));
            }
        }

        return rows;
    }

    private static (string? Text, ExtractedValueType Type) ReadCell(Cell cell, string[] sharedStrings, ContentBuilder builder, string location)
    {
        var raw = cell.CellValue?.Text;
        if (cell.CellFormula is not null && raw is null)
        {
            builder.Warn($"{location}: formula has no cached value (the workbook was not recalculated before saving); the cell was skipped.");
            return (null, ExtractedValueType.Text);
        }

        var dataType = cell.DataType?.Value;
        if (dataType == CellValues.SharedString)
        {
            return int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var index) && index < sharedStrings.Length
                ? (sharedStrings[index], ExtractedValueType.Text)
                : throw new DocumentExtractionException($"{location}: shared string index '{raw}' is invalid.");
        }

        if (dataType == CellValues.InlineString)
        {
            return (cell.InlineString is null ? null : ItemText(cell.InlineString), ExtractedValueType.Text);
        }

        if (dataType == CellValues.String)
        {
            return (raw, ExtractedValueType.Text);
        }

        if (dataType == CellValues.Boolean)
        {
            return (raw == "1" ? "TRUE" : "FALSE", ExtractedValueType.Boolean);
        }

        if (dataType == CellValues.Error)
        {
            builder.Warn($"{location}: cell contains an Excel error value '{raw}'.");
            return (raw, ExtractedValueType.Error);
        }

        // Number (the default type). Re-format so "5000" and "5.0E3" read the same.
        if (raw is not null && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            return (number.ToString("R", CultureInfo.InvariantCulture), ExtractedValueType.Number);
        }

        return (raw, ExtractedValueType.Text);
    }

    /// <summary>Text of a shared-string or inline-string item, including rich-text runs; phonetic runs excluded.</summary>
    private static string ItemText(OpenXmlElement item) =>
        string.Concat(item.Elements<Text>().Select(t => t.Text).Concat(item.Elements<Run>().Select(r => r.Text?.Text ?? string.Empty)));

    internal static int ColumnFromReference(string reference)
    {
        var letters = ColumnLettersPattern().Match(reference).Value;
        if (letters.Length == 0)
        {
            throw new DocumentExtractionException($"Cell reference '{reference}' has no column.");
        }

        var column = 0;
        foreach (var c in letters.ToUpperInvariant())
        {
            column = (column * 26) + (c - 'A' + 1);
        }

        return column;
    }

    private static string ColumnLetters(int column)
    {
        var letters = string.Empty;
        while (column > 0)
        {
            var remainder = (column - 1) % 26;
            letters = (char)('A' + remainder) + letters;
            column = (column - 1) / 26;
        }

        return letters;
    }

    [GeneratedRegex("^[A-Za-z]+", RegexOptions.CultureInvariant)]
    private static partial Regex ColumnLettersPattern();

    /// <summary>Errors OpenXml raises lazily for a corrupt package or one of the wrong kind (such as a DOCX renamed to XLSX).</summary>
    private static bool IsMalformedPackage(Exception ex) =>
        ex is OpenXmlPackageException or InvalidDataException or FileFormatException or IOException or System.Xml.XmlException;
}
