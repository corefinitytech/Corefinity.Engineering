using System.Globalization;
using System.Text;

using Corefinity.Contracts.Extraction;
using Corefinity.DocumentProcessing.Common;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace Corefinity.DocumentProcessing.Word;

/// <summary>
/// Reads the main body of a DOCX: paragraphs (with heading structure) and top-level tables, in document order.
/// Headings are recognised from the paragraph's outline level, directly or through its style (built-in
/// "Heading 1–9" styles carry one). Headers, footers, comments, footnotes, text boxes and tracked deletions are not
/// read; they are reported when present so nothing is dropped silently.
/// </summary>
public sealed class DocxExtractor : IDocumentExtractor
{
    public const string HeadingSeparator = " › ";

    public string FileExtension => ".docx";

    public ExtractedContent Extract(Stream content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var builder = new ContentBuilder();

        WordprocessingDocument document;
        try
        {
            document = WordprocessingDocument.Open(content, false, new OpenSettings { AutoSave = false });
        }
        catch (Exception ex) when (IsMalformedPackage(ex))
        {
            throw new DocumentExtractionException($"The file is not a readable DOCX document: {ex.Message}", ex);
        }

        try
        {
            using (document)
            {
                var main = document.MainDocumentPart ?? throw new DocumentExtractionException("The document has no main part.");
                var body = main.Document?.Body ?? throw new DocumentExtractionException("The document has no body.");
                var styleLevels = ReadStyleOutlineLevels(main);
                ReportUnreadParts(main, body, builder);

                var headings = new List<string>(); // index = level - 1
                var tableNumber = 0;

                foreach (var element in body.ChildElements)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    switch (element)
                    {
                        case Paragraph paragraph:
                            var text = builder.CellText(ParagraphText(paragraph), "Paragraph");
                            if (text is null)
                            {
                                break;
                            }

                            var level = HeadingLevel(paragraph, styleLevels);
                            if (level is { } l)
                            {
                                while (headings.Count >= l)
                                {
                                    headings.RemoveAt(headings.Count - 1);
                                }

                                while (headings.Count < l - 1)
                                {
                                    headings.Add(string.Empty); // skipped level, e.g. Heading 1 followed by Heading 3
                                }

                                headings.Add(text);
                            }

                            builder.AddParagraph(text, level, HeadingPath(headings));
                            break;

                        case Table table:
                            tableNumber++;
                            builder.AddTable(ExtractedTableKind.DocumentTable, null, tableNumber, HeadingPath(headings), ReadTable(table, tableNumber, builder));
                            break;

                        case SdtBlock:
                            builder.Warn("The document contains content controls at body level; their content was not extracted.");
                            break;
                    }
                }
            }
        }
        catch (Exception ex) when (IsMalformedPackage(ex))
        {
            throw new DocumentExtractionException($"The file is not a readable DOCX document: {ex.Message}", ex);
        }

        return builder.Build();
    }

    private static List<ExtractedRow> ReadTable(Table table, int tableNumber, ContentBuilder builder)
    {
        var rows = new List<ExtractedRow>();
        var rowNumber = 0;
        foreach (var row in table.Elements<TableRow>())
        {
            rowNumber++;
            var cells = new List<ExtractedCell>();
            var column = 0;
            foreach (var cell in row.Elements<TableCell>())
            {
                var span = cell.TableCellProperties?.GridSpan?.Val?.Value ?? 1;
                column++;
                if (cell.Descendants<Table>().Any())
                {
                    builder.Warn($"Table {tableNumber} contains a nested table; its text is included in the enclosing cell.");
                }

                if (cell.TableCellProperties?.VerticalMerge is not null)
                {
                    builder.Warn($"Table {tableNumber} has vertically merged cells; the value appears only in the first cell of each merge.");
                }

                var text = string.Join('\n', cell.Elements<Paragraph>().Select(ParagraphText).Where(t => t.Length > 0));
                var value = builder.CellText(text, $"Table {tableNumber}, row {rowNumber}, column {column}");
                if (value is not null)
                {
                    cells.Add(new ExtractedCell(column, value, ExtractedValueType.Text));
                }

                if (span > 1)
                {
                    builder.Warn($"Table {tableNumber} has horizontally merged cells; columns are numbered by grid position.");
                    column += span - 1;
                }
            }

            if (cells.Count > 0)
            {
                rows.Add(new ExtractedRow(rowNumber, cells));
            }
        }

        return rows;
    }

    /// <summary>Visible text of a paragraph: runs, tabs and breaks. Deleted (tracked) text is excluded.</summary>
    internal static string ParagraphText(Paragraph paragraph)
    {
        var text = new StringBuilder();
        foreach (var element in paragraph.Descendants())
        {
            if (element.Ancestors<Deleted>().Any() || element.Ancestors<DeletedRun>().Any())
            {
                continue;
            }

            switch (element)
            {
                case Text t:
                    text.Append(t.Text);
                    break;
                case TabChar:
                    text.Append('\t');
                    break;
                case Break or CarriageReturn:
                    text.Append('\n');
                    break;
            }
        }

        return text.ToString().Trim();
    }

    private static int? HeadingLevel(Paragraph paragraph, Dictionary<string, int> styleLevels)
    {
        var properties = paragraph.ParagraphProperties;
        if (properties?.OutlineLevel?.Val?.Value is { } direct)
        {
            return direct is >= 0 and <= 8 ? direct + 1 : null; // 9 = body text
        }

        return properties?.ParagraphStyleId?.Val?.Value is { } styleId && styleLevels.TryGetValue(styleId, out var level) ? level : null;
    }

    /// <summary>Style id → heading level (1–9), following basedOn chains.</summary>
    private static Dictionary<string, int> ReadStyleOutlineLevels(MainDocumentPart main)
    {
        var styles = main.StyleDefinitionsPart?.Styles?.Elements<Style>()
            .Where(s => s.StyleId?.Value is not null)
            .ToDictionary(s => s.StyleId!.Value!, StringComparer.Ordinal) ?? [];
        var result = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var (id, style) in styles)
        {
            var current = style;
            for (var depth = 0; current is not null && depth < 10; depth++)
            {
                if (current.StyleParagraphProperties?.OutlineLevel?.Val?.Value is { } level)
                {
                    if (level is >= 0 and <= 8)
                    {
                        result[id] = level + 1;
                    }

                    break;
                }

                // Built-in heading styles without an explicit outline level in styles.xml ("heading 1" … "heading 9").
                var name = current.StyleName?.Val?.Value;
                if (name is not null && name.StartsWith("heading ", StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(name.AsSpan(8), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= 9)
                {
                    result[id] = n;
                    break;
                }

                current = current.BasedOn?.Val?.Value is { } basedOn && styles.TryGetValue(basedOn, out var parent) ? parent : null;
            }
        }

        return result;
    }

    private static string? HeadingPath(List<string> headings)
    {
        var parts = headings.Where(h => h.Length > 0).ToArray();
        return parts.Length == 0 ? null : string.Join(HeadingSeparator, parts);
    }

    private static void ReportUnreadParts(MainDocumentPart main, Body body, ContentBuilder builder)
    {
        if (main.HeaderParts.Any() || main.FooterParts.Any())
        {
            builder.Warn("Headers and footers were not extracted.");
        }

        if (main.FootnotesPart is not null && main.FootnotesPart.Footnotes?.Elements<Footnote>().Count() > 2)
        {
            builder.Warn("Footnotes were not extracted.");
        }

        if (main.WordprocessingCommentsPart is not null)
        {
            builder.Warn("Comments were not extracted.");
        }

        if (body.Descendants<DocumentFormat.OpenXml.Vml.TextBox>().Any() || body.Descendants<TextBoxContent>().Any())
        {
            builder.Warn("Text boxes were not extracted.");
        }

        if (body.Descendants<InsertedRun>().Any() || body.Descendants<DeletedRun>().Any())
        {
            builder.Warn("The document has tracked changes; insertions are included and deletions excluded.");
        }
    }

    /// <summary>Errors OpenXml raises lazily for a corrupt package or one of the wrong kind (such as a DOCX renamed to XLSX).</summary>
    private static bool IsMalformedPackage(Exception ex) =>
        ex is OpenXmlPackageException or InvalidDataException or FileFormatException or IOException or System.Xml.XmlException;
}
