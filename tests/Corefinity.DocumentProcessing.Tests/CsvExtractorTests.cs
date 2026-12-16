using System.Text;

using Corefinity.Contracts.Extraction;
using Corefinity.DocumentProcessing.Csv;

namespace Corefinity.DocumentProcessing.Tests;

public class CsvExtractorTests
{
    private static ExtractedContent Extract(string text, Encoding? encoding = null) =>
        new CsvExtractor().Extract(new MemoryStream((encoding ?? new UTF8Encoding(false)).GetBytes(text)), CancellationToken.None);

    private static ExtractedContent Extract(byte[] bytes) => new CsvExtractor().Extract(new MemoryStream(bytes), CancellationToken.None);

    [Fact]
    public void SampleSchedule_IsReadWithRowAndColumnPositions()
    {
        var content = Extract(File.ReadAllBytes(RepositoryPaths.Sample("schedules", "equipment-schedule.csv")));

        var table = Assert.Single(content.Tables);
        Assert.Equal(ExtractedTableKind.Spreadsheet, table.Kind);
        Assert.Null(table.SheetName);
        Assert.Equal(1, table.HeaderRowNumber);
        Assert.Equal(6, table.Rows.Count);
        Assert.Equal("Airflow (L/s)", table.HeaderFor(4));
        var ahu01 = table.Rows.Single(r => r.RowNumber == 2);
        Assert.Equal("5000", ahu01.Cells.Single(c => c.ColumnNumber == 4).Text);
        Assert.All(ahu01.Cells, c => Assert.Equal(ExtractedValueType.Text, c.ValueType));

        // FCU-03 has no capacity: the empty cell is absent, the following column keeps its position.
        var fcu03 = table.Rows.Single(r => r.RowNumber == 6);
        Assert.DoesNotContain(fcu03.Cells, c => c.ColumnNumber == 5);
        Assert.Equal("Sample Systems", fcu03.Cells.Single(c => c.ColumnNumber == 6).Text);
        Assert.Empty(content.Warnings);
    }

    [Fact]
    public void QuotedFields_WithDelimitersQuotesAndLineBreaks_AreParsed()
    {
        var content = Extract("Tag,Note\r\n\"AHU-01\",\"Says \"\"hi\"\", then, more\nsecond line\"\r\nAHU-02,plain\r\n");

        var rows = content.Tables[0].Rows;
        Assert.Equal("Says \"hi\", then, more\nsecond line", rows[1].Cells[1].Text);
        Assert.Equal(3, rows[2].RowNumber);
    }

    [Theory]
    [InlineData("a;b;c\n1;2;3", ';')]
    [InlineData("a\tb\tc\n1\t2\t3", '\t')]
    [InlineData("a,b\n1,2", ',')]
    [InlineData("\"x;y\",b\n1,2", ',')]
    public void Delimiter_IsDetectedFromFirstLine(string text, char expected) =>
        Assert.Equal(expected, CsvExtractor.DetectDelimiter(text));

    [Fact]
    public void BlankLines_KeepRowNumbering()
    {
        var content = Extract("Tag\n\nAHU-01\n");

        Assert.Equal([1, 3], content.Tables[0].Rows.Select(r => r.RowNumber));
    }

    [Fact]
    public void Utf8Bom_IsRemoved_AndNonUtf8FallsBackWithWarning()
    {
        var bom = Extract([.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes("Temp\n20 °C")]);
        Assert.Equal("Temp", bom.Tables[0].Rows[0].Cells[0].Text);
        Assert.Equal("20 °C", bom.Tables[0].Rows[1].Cells[0].Text);
        Assert.Empty(bom.Warnings);

        var latin = Extract(Encoding.Latin1.GetBytes("Temp\n20 °C"));
        Assert.Equal("20 °C", latin.Tables[0].Rows[1].Cells[0].Text);
        Assert.Contains(latin.Warnings, w => w.Contains("Latin-1", StringComparison.Ordinal));
    }

    [Fact]
    public void UnbalancedQuote_IsRejected() =>
        Assert.Throws<DocumentExtractionException>(() => Extract("a,b\n\"open,2\n"));

    [Fact]
    public void OverLongCell_IsTruncatedWithWarning()
    {
        var content = Extract("a\n" + new string('x', ExtractionLimits.MaxCellTextLength + 10));

        Assert.Equal(ExtractionLimits.MaxCellTextLength, content.Tables[0].Rows[1].Cells[0].Text.Length);
        Assert.Single(content.Warnings);
    }

    [Fact]
    public void EmptyFile_YieldsEmptyTable()
    {
        var table = Assert.Single(Extract(string.Empty).Tables);
        Assert.Empty(table.Rows);
        Assert.Null(table.HeaderRowNumber);
    }
}
