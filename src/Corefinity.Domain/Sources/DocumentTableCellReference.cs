using System.Globalization;

using Corefinity.Domain.Common;

namespace Corefinity.Domain.Sources;

/// <summary>A cell of a table inside a word-processing document (DOCX).</summary>
public sealed class DocumentTableCellReference : SourceReference
{
    public const int HeadingPathMaxLength = DocumentParagraphReference.HeadingPathMaxLength;
    public const int ColumnHeaderMaxLength = 200;

    private DocumentTableCellReference(
        SourceReferenceId id,
        ProjectId projectId,
        DocumentRevisionId documentRevisionId,
        string extractedText,
        int tableNumber,
        int rowNumber,
        int columnNumber,
        string? columnHeader,
        string? headingPath)
        : base(id, projectId, documentRevisionId, extractedText, KeyFor(tableNumber, rowNumber, columnNumber))
    {
        TableNumber = tableNumber;
        RowNumber = rowNumber;
        ColumnNumber = columnNumber;
        ColumnHeader = columnHeader;
        HeadingPath = headingPath;
    }

    /// <summary>1-based position of the table among the document's top-level tables.</summary>
    public int TableNumber { get; private set; }

    /// <summary>1-based row within the table, header row included.</summary>
    public int RowNumber { get; private set; }

    /// <summary>1-based column within the row.</summary>
    public int ColumnNumber { get; private set; }

    public string? ColumnHeader { get; private set; }

    public string? HeadingPath { get; private set; }

    public static DocumentTableCellReference Create(
        ProjectId projectId,
        DocumentRevisionId documentRevisionId,
        int tableNumber,
        int rowNumber,
        int columnNumber,
        string? columnHeader,
        string? headingPath,
        string? extractedText) =>
        new(
            SourceReferenceId.New(),
            projectId,
            documentRevisionId,
            ValidateText(extractedText),
            Guard.Positive(tableNumber, "Table number"),
            Guard.Positive(rowNumber, "Row number"),
            Guard.Positive(columnNumber, "Column number"),
            Guard.OptionalText(columnHeader, "Column header", ColumnHeaderMaxLength),
            Guard.OptionalText(headingPath, "Heading path", HeadingPathMaxLength));

    /// <summary>The <see cref="SourceReference.LocationKey"/> of a table cell: <c>T1.R2C3</c>.</summary>
    public static string KeyFor(int tableNumber, int rowNumber, int columnNumber) =>
        string.Create(CultureInfo.InvariantCulture, $"T{tableNumber}.R{rowNumber}C{columnNumber}");

    public override string Describe() =>
        $"Table {TableNumber}, row {RowNumber}, column {ColumnNumber}" + (HeadingPath is null ? string.Empty : $" ({HeadingPath})");
}
