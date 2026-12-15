using Corefinity.Domain.Common;
using Corefinity.Domain.Sources;

namespace Corefinity.Domain.Tests;

public class SourceReferenceTests
{
    [Theory]
    [InlineData(1, "A")]
    [InlineData(26, "Z")]
    [InlineData(27, "AA")]
    [InlineData(52, "AZ")]
    [InlineData(703, "AAA")]
    public void ColumnLetters_FollowSpreadsheetConvention(int column, string expected) =>
        Assert.Equal(expected, SpreadsheetCellReference.ToColumnLetters(column));

    [Fact]
    public void SpreadsheetCell_DescribesLocation()
    {
        var reference = SpreadsheetCellReference.Create(ProjectId.New(), DocumentRevisionId.New(), "Equipment", 12, 4, "Airflow", " 5000 ");

        Assert.Equal("D12", reference.CellAddress);
        Assert.Equal("5000", reference.ExtractedText);
        Assert.Equal("Sheet 'Equipment', cell D12", reference.Describe());
    }

    [Fact]
    public void CsvCell_HasNoWorksheet() =>
        Assert.Equal("Cell B3", SpreadsheetCellReference.Create(ProjectId.New(), DocumentRevisionId.New(), null, 3, 2, null, "x").Describe());

    [Fact]
    public void Locations_MustBePositive()
    {
        Assert.Throws<DomainException>(() => SpreadsheetCellReference.Create(ProjectId.New(), DocumentRevisionId.New(), null, 0, 1, null, "x"));
        Assert.Throws<DomainException>(() => DocumentParagraphReference.Create(ProjectId.New(), DocumentRevisionId.New(), 0, null, false, "x"));
        Assert.Throws<DomainException>(() => DocumentTableCellReference.Create(ProjectId.New(), DocumentRevisionId.New(), 1, 1, 0, null, null, "x"));
    }

    [Fact]
    public void ExtractedText_IsLimited() =>
        Assert.Throws<DomainException>(() =>
            DocumentParagraphReference.Create(ProjectId.New(), DocumentRevisionId.New(), 1, null, false, new string('x', SourceReference.ExtractedTextMaxLength + 1)));

    [Fact]
    public void Paragraph_DescribesHeadingPath() =>
        Assert.Equal(
            "3 Equipment › 3.1 AHU, paragraph 7",
            DocumentParagraphReference.Create(ProjectId.New(), DocumentRevisionId.New(), 7, "3 Equipment › 3.1 AHU", false, "text").Describe());
}
