using System.Globalization;
using System.Text;

using Corefinity.Domain.Common;

namespace Corefinity.Domain.Sources;

/// <summary>A cell in a worksheet (XLSX) or in a delimited file (CSV, which has no worksheet name).</summary>
public sealed class SpreadsheetCellReference : SourceReference
{
    public const int WorksheetMaxLength = 31; // Excel's own limit on sheet names.
    public const int ColumnHeaderMaxLength = 200;

    private SpreadsheetCellReference(
        SourceReferenceId id,
        ProjectId projectId,
        DocumentRevisionId documentRevisionId,
        string extractedText,
        string? worksheet,
        int rowNumber,
        int columnNumber,
        string? columnHeader)
        : base(id, projectId, documentRevisionId, extractedText, KeyFor(worksheet, rowNumber, columnNumber))
    {
        Worksheet = worksheet;
        RowNumber = rowNumber;
        ColumnNumber = columnNumber;
        ColumnHeader = columnHeader;
    }

    /// <summary>Worksheet name; null for CSV.</summary>
    public string? Worksheet { get; private set; }

    /// <summary>1-based row number as shown in a spreadsheet application (header rows included).</summary>
    public int RowNumber { get; private set; }

    /// <summary>1-based column number (A = 1).</summary>
    public int ColumnNumber { get; private set; }

    /// <summary>Header text of the column when a header row was identified.</summary>
    public string? ColumnHeader { get; private set; }

    public string CellAddress => ToColumnLetters(ColumnNumber) + RowNumber.ToString(CultureInfo.InvariantCulture);

    public static SpreadsheetCellReference Create(
        ProjectId projectId,
        DocumentRevisionId documentRevisionId,
        string? worksheet,
        int rowNumber,
        int columnNumber,
        string? columnHeader,
        string? extractedText) =>
        new(
            SourceReferenceId.New(),
            projectId,
            documentRevisionId,
            ValidateText(extractedText),
            Guard.OptionalText(worksheet, "Worksheet name", WorksheetMaxLength),
            Guard.Positive(rowNumber, "Row number"),
            Guard.Positive(columnNumber, "Column number"),
            Guard.OptionalText(columnHeader, "Column header", ColumnHeaderMaxLength));

    public override string Describe() =>
        Worksheet is null ? $"Cell {CellAddress}" : $"Sheet '{Worksheet}', cell {CellAddress}";

    /// <summary>The <see cref="SourceReference.LocationKey"/> of a cell: <c>Sheet!A1</c>, or <c>A1</c> without a sheet.</summary>
    public static string KeyFor(string? worksheet, int rowNumber, int columnNumber)
    {
        var address = ToColumnLetters(columnNumber) + rowNumber.ToString(CultureInfo.InvariantCulture);
        return worksheet is null ? address : worksheet + "!" + address;
    }

    /// <summary>Converts a 1-based column number to spreadsheet letters (1 → A, 27 → AA).</summary>
    public static string ToColumnLetters(int columnNumber)
    {
        Guard.Positive(columnNumber, "Column number");
        var builder = new StringBuilder();
        var n = columnNumber;
        while (n > 0)
        {
            var remainder = (n - 1) % 26;
            builder.Insert(0, (char)('A' + remainder));
            n = (n - 1) / 26;
        }

        return builder.ToString();
    }
}
