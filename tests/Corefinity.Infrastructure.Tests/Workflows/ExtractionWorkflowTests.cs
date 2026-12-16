using Corefinity.Application.Documents;
using Corefinity.Application.Extraction;
using Corefinity.Application.Projects;
using Corefinity.Domain.Common;
using Corefinity.Domain.Documents;

namespace Corefinity.Infrastructure.Tests.Workflows;

public sealed class ExtractionWorkflowTests : IAsyncLifetime
{
    private TestHost _host = null!;
    private ProjectSummary _project = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await TestHost.StartAsync();
        _project = await _host.RunAsync<IProjectService, ProjectSummary>(
            s => s.CreateAsync(new CreateProjectRequest("QA-1", "Tower A", null, null), CancellationToken.None));
    }

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private static string Sample(params string[] parts)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory!.FullName, "Corefinity.Engineering.sln")))
        {
            directory = directory.Parent;
        }

        return Path.Combine([directory.FullName, "samples", .. parts]);
    }

    private async Task<RevisionSummary> RegisterAsync(string path) =>
        (await _host.RunAsync<IDocumentService, DocumentSummary>(
            s => s.RegisterAsync(new RegisterDocumentRequest(_project.Id, path, null, null), CancellationToken.None))).LatestRevision!;

    private Task<ExtractionOutcome> ExtractAsync(DocumentRevisionId id) =>
        _host.RunAsync<IExtractionService, ExtractionOutcome>(s => s.ExtractAsync(id, CancellationToken.None));

    private Task<(IReadOnlyList<SourceReferenceView> Items, int Total)> ListAsync(DocumentRevisionId id, int skip = 0, int take = 1000) =>
        _host.RunAsync<IExtractionService, (IReadOnlyList<SourceReferenceView>, int)>(s => s.ListSourceReferencesAsync(id, skip, take, CancellationToken.None));

    private async Task<RevisionSummary> ReloadAsync(DocumentRevisionId id)
    {
        var documents = await _host.RunAsync<IDocumentService, IReadOnlyList<DocumentSummary>>(s => s.ListAsync(_project.Id, CancellationToken.None));
        return documents.SelectMany(d => d.Revisions).Single(r => r.Id == id);
    }

    [Fact]
    public async Task CsvSchedule_IsExtractedIntoCellReferences_WithHeaders()
    {
        var revision = await RegisterAsync(Sample("schedules", "equipment-schedule.csv"));

        var outcome = await ExtractAsync(revision.Id);
        var (items, total) = await ListAsync(revision.Id);

        Assert.Equal(RevisionProcessingStatus.Extracted, outcome.Status);
        Assert.Equal(outcome.CellCount, total);
        var airflow = items.Single(i => i.Text == "5000");
        Assert.Equal("Cell", airflow.Kind);
        Assert.Equal((2, 4), (airflow.Row, airflow.Column));
        Assert.Equal("Airflow (L/s)", airflow.ColumnHeader);
        Assert.Null(items.Single(i => i.Text == "Tag").ColumnHeader);

        var stored = await ReloadAsync(revision.Id);
        Assert.Equal(RevisionProcessingStatus.Extracted, stored.ProcessingStatus);
        Assert.StartsWith("1 table(s)", stored.ProcessingMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task XlsxSchedule_KeepsSheetNames()
    {
        var revision = await RegisterAsync(Sample("schedules", "equipment-schedule.xlsx"));

        var outcome = await ExtractAsync(revision.Id);
        var (items, _) = await ListAsync(revision.Id);

        Assert.Equal(RevisionProcessingStatus.Extracted, outcome.Status);
        var airflow = items.Single(i => i.Text == "5000");
        Assert.Equal("Equipment", airflow.Container);
        Assert.Contains("D2", airflow.Location, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DocxSpecification_YieldsParagraphsAndTableCells_WithHeadingPaths()
    {
        var revision = await RegisterAsync(Sample("specifications", "mechanical-specification.docx"));

        var outcome = await ExtractAsync(revision.Id);
        var (items, total) = await ListAsync(revision.Id);

        Assert.Equal(RevisionProcessingStatus.Extracted, outcome.Status);
        Assert.Equal(outcome.CellCount + outcome.ParagraphCount, total);
        var ahu = items.Single(i => i.Kind == "Paragraph" && i.Text.StartsWith("AHU-01", StringComparison.Ordinal));
        Assert.Equal("3 Equipment › 3.1 Air Handling Units", ahu.Container);
        Assert.Contains(items, i => i.Kind == "Table cell" && i.ColumnHeader == "Cooling Capacity (kW)");
        Assert.Contains(items, i => i.Kind == "Heading");
    }

    [Fact]
    public async Task Paging_ReturnsStableOrder()
    {
        var revision = await RegisterAsync(Sample("schedules", "equipment-schedule.csv"));
        await ExtractAsync(revision.Id);

        var (all, total) = await ListAsync(revision.Id);
        var (first, _) = await ListAsync(revision.Id, 0, 5);
        var (second, _) = await ListAsync(revision.Id, 5, 5);

        Assert.Equal(all.Take(10).Select(i => i.Id), first.Concat(second).Select(i => i.Id));
        Assert.Equal(total, all.Count);
    }

    [Fact]
    public async Task Pdf_IsStoredButNotSupported()
    {
        var revision = await RegisterAsync(_host.WriteInput("drawing.pdf", "%PDF-1.7\n%stub\n"u8.ToArray()));

        var outcome = await ExtractAsync(revision.Id);

        Assert.Equal(RevisionProcessingStatus.NotSupported, outcome.Status);
        Assert.Equal(0, (await ListAsync(revision.Id)).Total);
        Assert.Equal(RevisionProcessingStatus.NotSupported, (await ReloadAsync(revision.Id)).ProcessingStatus);
    }

    [Fact]
    public async Task CorruptWorkbook_IsMarkedFailed_AndCanBeRetried()
    {
        // Passes the ZIP signature check at import but is not a workbook.
        var revision = await RegisterAsync(_host.WriteInput("broken.xlsx", [0x50, 0x4B, 0x03, 0x04, 1, 2, 3, 4, 5, 6]));

        var outcome = await ExtractAsync(revision.Id);
        Assert.Equal(RevisionProcessingStatus.Failed, outcome.Status);
        Assert.Contains("not a readable XLSX", outcome.FailureReason, StringComparison.Ordinal);

        var retry = await ExtractAsync(revision.Id);
        Assert.Equal(RevisionProcessingStatus.Failed, retry.Status);
        Assert.Equal(0, (await ListAsync(revision.Id)).Total);
    }

    [Fact]
    public async Task ExtractedRevision_CannotBeExtractedTwice_AndIsAudited()
    {
        var revision = await RegisterAsync(Sample("schedules", "equipment-schedule.csv"));
        await ExtractAsync(revision.Id);

        await Assert.ThrowsAsync<DomainException>(() => ExtractAsync(revision.Id));

        var history = await _host.RunAsync<IProjectService, IReadOnlyList<AuditEntry>>(s => s.GetHistoryAsync(_project.Id, 20, CancellationToken.None));
        Assert.Contains(history, h => h.EventType == "document.extraction-extracted");
    }
}
