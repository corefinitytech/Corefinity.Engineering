using Corefinity.Domain.Common;
using Corefinity.Domain.Documents;

namespace Corefinity.Domain.Tests;

public class DocumentTests
{
    private static readonly ContentHash HashA = ContentHash.FromHex(new string('a', 64));
    private static readonly ContentHash HashB = ContentHash.FromHex(new string('b', 64));

    private static Document NewSchedule() => Document.Register(ProjectId.New(), "Equipment schedule", DocumentFormat.Csv, TestClock.T0);

    [Fact]
    public void Revisions_AreNumberedSequentially()
    {
        var document = NewSchedule();

        var first = document.AddRevision("schedule.csv", DocumentFormat.Csv, HashA, 10, "documents/a/1.csv", "C01", TestClock.At(1));
        var second = document.AddRevision("schedule.csv", DocumentFormat.Csv, HashB, 12, "documents/a/2.csv", null, TestClock.At(2));

        Assert.Equal(1, first.Number);
        Assert.Equal(2, second.Number);
        Assert.Same(second, document.LatestRevision);
        Assert.Equal(2, document.Revisions.Count);
        Assert.Equal(RevisionProcessingStatus.Pending, second.ProcessingStatus);
    }

    [Fact]
    public void AddRevision_WithIdenticalContent_IsRejected_AndPreviousRevisionIsKept()
    {
        var document = NewSchedule();
        var first = document.AddRevision("schedule.csv", DocumentFormat.Csv, HashA, 10, "documents/a/1.csv", null, TestClock.At(1));

        var error = Assert.Throws<DomainException>(() =>
            document.AddRevision("renamed.csv", DocumentFormat.Csv, HashA, 10, "documents/a/2.csv", null, TestClock.At(2)));

        Assert.Contains("revision 1", error.Message, StringComparison.Ordinal);
        Assert.Single(document.Revisions);
        Assert.Equal("schedule.csv", first.OriginalFileName);
    }

    [Fact]
    public void AddRevision_WithDifferentFormat_IsRejected() =>
        Assert.Throws<DomainException>(() =>
            NewSchedule().AddRevision("schedule.xlsx", DocumentFormat.Xlsx, HashA, 10, "documents/a/1.xlsx", null, TestClock.At(1)));

    [Theory]
    [InlineData("C:\\temp\\file.csv")]
    [InlineData("/abs/file.csv")]
    [InlineData("documents/../../escape.csv")]
    public void AddRevision_RejectsStorageOutsideWorkspace(string storage) =>
        Assert.Throws<DomainException>(() => NewSchedule().AddRevision("f.csv", DocumentFormat.Csv, HashA, 1, storage, null, TestClock.At(1)));

    [Theory]
    [InlineData("dir/file.csv")]
    [InlineData("dir\\file.csv")]
    public void AddRevision_RejectsFileNamesWithPaths(string fileName) =>
        Assert.Throws<DomainException>(() => NewSchedule().AddRevision(fileName, DocumentFormat.Csv, HashA, 1, "documents/x.csv", null, TestClock.At(1)));

    [Fact]
    public void AddRevision_RejectsImportTimeBeforePreviousRevision()
    {
        var document = NewSchedule();
        document.AddRevision("a.csv", DocumentFormat.Csv, HashA, 1, "d/1.csv", null, TestClock.At(5));

        Assert.Throws<DomainException>(() => document.AddRevision("b.csv", DocumentFormat.Csv, HashB, 1, "d/2.csv", null, TestClock.At(4)));
    }

    [Fact]
    public void Extraction_IsFinal_ButFailuresCanBeRetried()
    {
        var revision = NewSchedule().AddRevision("a.csv", DocumentFormat.Csv, HashA, 1, "d/1.csv", null, TestClock.At(1));

        revision.MarkFailed("Locked file", TestClock.At(2));
        Assert.Equal(RevisionProcessingStatus.Failed, revision.ProcessingStatus);
        Assert.Equal("Locked file", revision.ProcessingMessage);

        revision.MarkExtracted("12 rows", TestClock.At(3));
        Assert.Equal(RevisionProcessingStatus.Extracted, revision.ProcessingStatus);
        Assert.Equal(TestClock.At(3), revision.ProcessedAtUtc);

        Assert.Throws<DomainException>(() => revision.MarkExtracted(null, TestClock.At(4)));
        Assert.Throws<DomainException>(() => revision.MarkFailed("again", TestClock.At(4)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("ABC")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void ContentHash_RequiresLowerCaseSha256Hex(string? value) =>
        Assert.Throws<DomainException>(() => ContentHash.FromHex(value));

    [Fact]
    public void GetRevision_RejectsForeignRevision()
    {
        var document = NewSchedule();
        Assert.Throws<DomainException>(() => document.GetRevision(DocumentRevisionId.New()));
    }
}
