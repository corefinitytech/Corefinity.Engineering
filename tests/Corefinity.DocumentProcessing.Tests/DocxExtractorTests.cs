using Corefinity.Contracts.Extraction;
using Corefinity.DocumentProcessing.Word;
using Corefinity.SampleGenerator;

namespace Corefinity.DocumentProcessing.Tests;

public class DocxExtractorTests
{
    private static ExtractedContent Extract(byte[] bytes) => new DocxExtractor().Extract(new MemoryStream(bytes), CancellationToken.None);

    [Fact]
    public void SampleSpecification_KeepsHeadingStructureAndTables()
    {
        var content = Extract(File.ReadAllBytes(RepositoryPaths.Sample("specifications", "mechanical-specification.docx")));

        var ahu = content.Paragraphs.Single(p => p.Text.StartsWith("AHU-01", StringComparison.Ordinal));
        Assert.Null(ahu.HeadingLevel);
        Assert.Equal("3 Equipment › 3.1 Air Handling Units", ahu.HeadingPath);

        var heading = content.Paragraphs.Single(p => p.Text == "3.2 Fan Coil Units");
        Assert.Equal(2, heading.HeadingLevel);
        Assert.Equal("3 Equipment › 3.2 Fan Coil Units", heading.HeadingPath);

        Assert.Equal(Enumerable.Range(1, content.Paragraphs.Count), content.Paragraphs.Select(p => p.ParagraphNumber));

        var table = Assert.Single(content.Tables);
        Assert.Equal(ExtractedTableKind.DocumentTable, table.Kind);
        Assert.Equal("3 Equipment › 3.2 Fan Coil Units", table.HeadingPath);
        Assert.Equal("Cooling Capacity (kW)", table.HeaderFor(2));
        Assert.Equal("4.5", table.Rows.Single(r => r.RowNumber == 2).Cells[1].Text);
    }

    [Fact]
    public void NewTopLevelHeading_ResetsThePath()
    {
        var content = Extract(OpenXmlWriters.Docx(
        [
            new Heading(1, "A"), new Heading(2, "A.1"), new Para("in a1"),
            new Heading(1, "B"), new Para("in b"),
        ]));

        Assert.Equal("A › A.1", content.Paragraphs.Single(p => p.Text == "in a1").HeadingPath);
        Assert.Equal("B", content.Paragraphs.Single(p => p.Text == "in b").HeadingPath);
    }

    [Fact]
    public void SkippedHeadingLevel_DoesNotCreateEmptySegments()
    {
        var content = Extract(OpenXmlWriters.Docx([new Heading(1, "A"), new Heading(3, "A.x.1"), new Para("deep")]));

        Assert.Equal("A › A.x.1", content.Paragraphs.Single(p => p.Text == "deep").HeadingPath);
    }

    [Fact]
    public void EmptyParagraphs_AreNotNumbered()
    {
        var content = Extract(OpenXmlWriters.Docx([new Para("one"), new Para("   "), new Para("two")]));

        Assert.Equal([(1, "one"), (2, "two")], content.Paragraphs.Select(p => (p.ParagraphNumber, p.Text)));
    }

    [Fact]
    public void Workbook_IsNotAcceptedAsDocument() =>
        Assert.Throws<DocumentExtractionException>(() => Extract(OpenXmlWriters.Xlsx([new SheetSpec("S", [["x"]])])));
}
