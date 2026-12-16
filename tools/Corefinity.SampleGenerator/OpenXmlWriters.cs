using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Wordprocessing;

using SheetCell = DocumentFormat.OpenXml.Spreadsheet.Cell;
using SheetRow = DocumentFormat.OpenXml.Spreadsheet.Row;
using SheetText = DocumentFormat.OpenXml.Spreadsheet.Text;
using WordParagraph = DocumentFormat.OpenXml.Wordprocessing.Paragraph;
using WordRun = DocumentFormat.OpenXml.Wordprocessing.Run;
using WordTable = DocumentFormat.OpenXml.Wordprocessing.Table;
using WordText = DocumentFormat.OpenXml.Wordprocessing.Text;

namespace Corefinity.SampleGenerator;

/// <summary>A worksheet to write: rows of cell values (string, double, bool or null) starting at row 1.</summary>
public sealed record SheetSpec(string Name, IReadOnlyList<object?[]> Rows, bool Hidden = false);

/// <summary>A DOCX body element.</summary>
public abstract record DocElement;

public sealed record Heading(int Level, string Text) : DocElement;

public sealed record Para(string Text) : DocElement;

public sealed record TableSpec(IReadOnlyList<string[]> Rows) : DocElement;

/// <summary>Minimal, explicit Open XML writers for synthetic test and demonstration files.</summary>
public static class OpenXmlWriters
{
    public static byte[] Xlsx(IReadOnlyList<SheetSpec> sheets)
    {
        using var stream = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            var workbookPart = document.AddWorkbookPart();
            workbookPart.Workbook = new Workbook();
            var sharedStrings = workbookPart.AddNewPart<SharedStringTablePart>();
            sharedStrings.SharedStringTable = new SharedStringTable();
            var strings = new List<string>();
            var sheetList = workbookPart.Workbook.AppendChild(new Sheets());

            uint sheetId = 1;
            foreach (var spec in sheets)
            {
                var worksheetPart = workbookPart.AddNewPart<WorksheetPart>();
                var data = new SheetData();
                for (var r = 0; r < spec.Rows.Count; r++)
                {
                    var row = new SheetRow { RowIndex = (uint)(r + 1) };
                    for (var c = 0; c < spec.Rows[r].Length; c++)
                    {
                        var value = spec.Rows[r][c];
                        if (value is null)
                        {
                            continue;
                        }

                        var cell = new SheetCell { CellReference = Column(c + 1) + (r + 1) };
                        switch (value)
                        {
                            case string s:
                                var index = strings.IndexOf(s);
                                if (index < 0)
                                {
                                    strings.Add(s);
                                    index = strings.Count - 1;
                                }

                                cell.DataType = CellValues.SharedString;
                                cell.CellValue = new CellValue(index);
                                break;
                            case bool b:
                                cell.DataType = CellValues.Boolean;
                                cell.CellValue = new CellValue(b ? "1" : "0");
                                break;
                            case double d:
                                cell.CellValue = new CellValue(d);
                                break;
                            case int i:
                                cell.CellValue = new CellValue(i);
                                break;
                            default:
                                throw new ArgumentException($"Unsupported cell value {value.GetType()}");
                        }

                        row.Append(cell);
                    }

                    data.Append(row);
                }

                worksheetPart.Worksheet = new Worksheet(data);
                var sheet = new Sheet { Id = workbookPart.GetIdOfPart(worksheetPart), SheetId = sheetId++, Name = spec.Name };
                if (spec.Hidden)
                {
                    sheet.State = SheetStateValues.Hidden;
                }

                sheetList.Append(sheet);
            }

            foreach (var s in strings)
            {
                sharedStrings.SharedStringTable.Append(new SharedStringItem(new SheetText(s)));
            }
        }

        return stream.ToArray();
    }

    public static byte[] Docx(IReadOnlyList<DocElement> elements)
    {
        using var stream = new MemoryStream();
        using (var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
        {
            var main = document.AddMainDocumentPart();
            var styles = main.AddNewPart<StyleDefinitionsPart>();
            styles.Styles = new Styles();
            for (var level = 1; level <= 3; level++)
            {
                styles.Styles.Append(new Style(
                    new StyleName { Val = $"heading {level}" },
                    new StyleParagraphProperties(new OutlineLevel { Val = level - 1 }))
                { Type = StyleValues.Paragraph, StyleId = $"Heading{level}" });
            }

            var body = new Body();
            foreach (var element in elements)
            {
                switch (element)
                {
                    case Heading h:
                        body.Append(new WordParagraph(
                            new ParagraphProperties(new ParagraphStyleId { Val = $"Heading{h.Level}" }),
                            new WordRun(new WordText(h.Text))));
                        break;
                    case Para p:
                        body.Append(new WordParagraph(new WordRun(new WordText(p.Text) { Space = SpaceProcessingModeValues.Preserve })));
                        break;
                    case TableSpec t:
                        var table = new WordTable(new TableProperties(new TableBorders(
                            new DocumentFormat.OpenXml.Wordprocessing.TopBorder { Val = BorderValues.Single, Size = 4 },
                            new DocumentFormat.OpenXml.Wordprocessing.BottomBorder { Val = BorderValues.Single, Size = 4 },
                            new InsideHorizontalBorder { Val = BorderValues.Single, Size = 4 },
                            new InsideVerticalBorder { Val = BorderValues.Single, Size = 4 })));
                        foreach (var cells in t.Rows)
                        {
                            table.Append(new TableRow(cells.Select(text => new TableCell(new WordParagraph(new WordRun(new WordText(text)))))));
                        }

                        body.Append(table);
                        break;
                }
            }

            main.Document = new Document(body);
        }

        return stream.ToArray();
    }

    private static string Column(int column)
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
}
