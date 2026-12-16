using System.Text;

using Corefinity.Contracts.Extraction;
using Corefinity.DocumentProcessing.Common;

namespace Corefinity.DocumentProcessing.Csv;

/// <summary>
/// RFC 4180 CSV reader: quoted fields, doubled quotes, line breaks inside quotes, CRLF or LF. The delimiter
/// (comma, semicolon or tab) is detected from the first line, outside quotes. All values are text: CSV carries
/// no types, and number parsing belongs to interpretation, not extraction.
/// </summary>
public sealed class CsvExtractor : IDocumentExtractor
{
    private static readonly char[] CandidateDelimiters = [',', ';', '\t'];

    public string FileExtension => ".csv";

    public ExtractedContent Extract(Stream content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var builder = new ContentBuilder();
        var text = Decode(content, builder);
        var delimiter = DetectDelimiter(text);

        var rows = new List<ExtractedRow>();
        var rowNumber = 0;
        foreach (var fields in Parse(text, delimiter))
        {
            cancellationToken.ThrowIfCancellationRequested();
            rowNumber++;
            var cells = new List<ExtractedCell>();
            for (var i = 0; i < fields.Count; i++)
            {
                var value = builder.CellText(fields[i], $"Row {rowNumber}, column {i + 1}");
                if (value is not null)
                {
                    cells.Add(new ExtractedCell(i + 1, value, ExtractedValueType.Text));
                }
            }

            if (cells.Count > 0)
            {
                rows.Add(new ExtractedRow(rowNumber, cells));
            }
        }

        builder.AddTable(ExtractedTableKind.Spreadsheet, null, 1, null, rows);
        return builder.Build();
    }

    private static string Decode(Stream content, ContentBuilder builder)
    {
        using var memory = new MemoryStream();
        content.CopyTo(memory);
        var bytes = memory.ToArray();

        if (bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble))
        {
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        }

        if (bytes.AsSpan().StartsWith(Encoding.Unicode.Preamble))
        {
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        }

        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            // Excel's "CSV" export on many Windows systems is in the ANSI code page, not UTF-8.
            builder.Warn("The file is not valid UTF-8; it was read as Latin-1 (ISO-8859-1). Check special characters such as ° or ².");
            return Encoding.Latin1.GetString(bytes);
        }
    }

    internal static char DetectDelimiter(string text)
    {
        var counts = new Dictionary<char, int>();
        var inQuotes = false;
        foreach (var c in text)
        {
            if (c == '"')
            {
                inQuotes = !inQuotes;
            }
            else if (!inQuotes && c is '\r' or '\n')
            {
                break;
            }
            else if (!inQuotes && CandidateDelimiters.Contains(c))
            {
                counts[c] = counts.GetValueOrDefault(c) + 1;
            }
        }

        return counts.Count == 0 ? ',' : counts.MaxBy(kv => kv.Value).Key;
    }

    internal static IEnumerable<List<string>> Parse(string text, char delimiter)
    {
        var fields = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        var i = 0;

        while (i < text.Length)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        field.Append('"');
                        i += 2;
                        continue;
                    }

                    inQuotes = false;
                }
                else
                {
                    field.Append(c);
                }

                i++;
                continue;
            }

            if (c == '"' && field.Length == 0)
            {
                inQuotes = true;
            }
            else if (c == delimiter)
            {
                fields.Add(field.ToString());
                field.Clear();
            }
            else if (c is '\r' or '\n')
            {
                fields.Add(field.ToString());
                field.Clear();
                yield return fields;
                fields = [];
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }
            }
            else
            {
                field.Append(c);
            }

            i++;
        }

        if (inQuotes)
        {
            throw new DocumentExtractionException("The CSV file ends inside a quoted field (unbalanced quote).");
        }

        if (field.Length > 0 || fields.Count > 0)
        {
            fields.Add(field.ToString());
            yield return fields;
        }
    }
}
