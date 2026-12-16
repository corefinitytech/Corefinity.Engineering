using Corefinity.Contracts.Extraction;
using Corefinity.DocumentProcessing.Excel;
using Corefinity.SampleGenerator;

namespace Corefinity.DocumentProcessing.Tests;

public class XlsxExtractorTests
{
    private static ExtractedContent Extract(byte[] bytes) => new XlsxExtractor().Extract(new MemoryStream(bytes), CancellationToken.None);

    [Fact]
    public void SampleWorkbook_ReadsEverySheetWithTypes()
    {
        var content = Extract(File.ReadAllBytes(RepositoryPaths.Sample("schedules", "equipment-schedule.xlsx")));

        Assert.Equal(["Equipment", "Notes"], content.Tables.Select(t => t.SheetName));
        var equipment = content.Tables[0];
        Assert.Equal(1, equipment.HeaderRowNumber);
        Assert.Equal("Cooling Capacity (kW)", equipment.HeaderFor(5));

        var ahu01 = equipment.Rows.Single(r => r.RowNumber == 2);
        Assert.Equal(new ExtractedCell(1, "AHU-01", ExtractedValueType.Text), ahu01.Cells[0]);
        Assert.Equal(new ExtractedCell(4, "5000", ExtractedValueType.Number), ahu01.Cells.Single(c => c.ColumnNumber == 4));

        var fcu01 = equipment.Rows.Single(r => r.RowNumber == 4);
        Assert.Equal("4.5", fcu01.Cells.Single(c => c.ColumnNumber == 5).Text);
    }

    [Fact]
    public void Booleans_SparseCells_AndHiddenSheets_AreHandled()
    {
        var bytes = OpenXmlWriters.Xlsx(
        [
            new SheetSpec("Data", [["Tag", null, "VFD"], [], ["AHU-01", null, true]]),
            new SheetSpec("Secret", [["x"]], Hidden: true),
        ]);

        var content = Extract(bytes);

        var data = content.Tables[0];
        Assert.Equal([1, 3], data.Rows.Select(r => r.RowNumber));
        Assert.Equal(new ExtractedCell(3, "TRUE", ExtractedValueType.Boolean), data.Rows[1].Cells[1]);
        Assert.Contains(content.Warnings, w => w.Contains("'Secret' is hidden", StringComparison.Ordinal));
    }

    [Fact]
    public void NonWorkbook_IsRejected() =>
        Assert.Throws<DocumentExtractionException>(() => Extract("PK\x03\x04 not really a zip"u8.ToArray()));

    [Fact]
    public void DocxPackage_IsNotAcceptedAsWorkbook() =>
        Assert.Throws<DocumentExtractionException>(() => Extract(OpenXmlWriters.Docx([new Para("x")])));

    [Theory]
    [InlineData("A1", 1)]
    [InlineData("Z9", 26)]
    [InlineData("AA10", 27)]
    [InlineData("XFD1", 16384)]
    public void CellReferences_MapToColumns(string reference, int column) =>
        Assert.Equal(column, XlsxExtractor.ColumnFromReference(reference));
}
