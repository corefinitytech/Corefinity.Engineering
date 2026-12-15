using Corefinity.Domain.Documents;
using Corefinity.Domain.EngineeringEntities;
using Corefinity.Domain.Projects;
using Corefinity.Domain.Sources;

using Microsoft.EntityFrameworkCore;

namespace Corefinity.Infrastructure.Tests.Persistence;

public sealed class PersistenceTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);
    private static readonly ContentHash HashA = ContentHash.FromHex(new string('a', 64));
    private static readonly ContentHash HashB = ContentHash.FromHex(new string('b', 64));

    private readonly SqliteTestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private async Task<Project> SeedProjectAsync(string code = "P1")
    {
        var project = Project.Create(ProjectCode.Create(code), "Tower A", "Desc", "Client", T0);
        await using var context = _database.CreateContext();
        context.Projects.Add(project);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        return project;
    }

    private async Task<Document> SeedDocumentAsync(Project project)
    {
        var document = Document.Register(project.Id, "Equipment schedule", DocumentFormat.Csv, T0);
        document.AddRevision("schedule.csv", DocumentFormat.Csv, HashA, 100, "documents/1.csv", "C01", T0.AddMinutes(1));
        await using var context = _database.CreateContext();
        context.Documents.Add(document);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        return document;
    }

    [Fact]
    public async Task Migrations_MatchTheModel()
    {
        await using var context = _database.CreateContext();

        Assert.False(context.Database.HasPendingModelChanges(), "The model has changed since the last migration. Add a migration.");
        Assert.Empty(await context.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Project_RoundTrips()
    {
        var project = await SeedProjectAsync();

        await using var context = _database.CreateContext();
        var loaded = await context.Projects.SingleAsync(p => p.Id == project.Id, TestContext.Current.CancellationToken);

        Assert.Equal(project.Code, loaded.Code);
        Assert.Equal("Tower A", loaded.Name);
        Assert.Equal("Client", loaded.ClientName);
        Assert.Equal(ProjectStatus.Active, loaded.Status);
        Assert.Equal(T0, loaded.CreatedAtUtc);
        Assert.Equal(TimeSpan.Zero, loaded.CreatedAtUtc.Offset);
    }

    [Fact]
    public async Task ProjectCode_IsUnique()
    {
        await SeedProjectAsync("P1");

        await Assert.ThrowsAsync<DbUpdateException>(() => SeedProjectAsync("p1"));
    }

    [Fact]
    public async Task Projects_CanBeOrderedByTimestamp()
    {
        await SeedProjectAsync("P1");
        await SeedProjectAsync("P2");

        await using var context = _database.CreateContext();
        var codes = await context.Projects.OrderByDescending(p => p.CreatedAtUtc).ThenBy(p => p.Code).Select(p => p.Code).ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, codes.Count);
    }

    [Fact]
    public async Task Document_WithRevisions_RoundTrips_AndNewRevisionKeepsPrevious()
    {
        var project = await SeedProjectAsync();
        var document = await SeedDocumentAsync(project);

        await using (var context = _database.CreateContext())
        {
            var loaded = await context.Documents.SingleAsync(d => d.Id == document.Id, TestContext.Current.CancellationToken);
            loaded.AddRevision("schedule-rev2.csv", DocumentFormat.Csv, HashB, 120, "documents/2.csv", "C02", T0.AddMinutes(5));
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var context = _database.CreateContext())
        {
            var loaded = await context.Documents.SingleAsync(d => d.Id == document.Id, TestContext.Current.CancellationToken);

            Assert.Equal([1, 2], loaded.Revisions.Select(r => r.Number).Order());
            var first = loaded.Revisions.Single(r => r.Number == 1);
            Assert.Equal(HashA, first.ContentHash);
            Assert.Equal("schedule.csv", first.OriginalFileName);
            Assert.Equal("C01", first.Label);
            Assert.Equal(2, loaded.LatestRevision!.Number);
        }
    }

    [Fact]
    public async Task RevisionContent_CannotBeOverwritten()
    {
        var project = await SeedProjectAsync();
        var document = await SeedDocumentAsync(project);

        await using var context = _database.CreateContext();
        var revision = await context.DocumentRevisions.SingleAsync(r => r.DocumentId == document.Id, TestContext.Current.CancellationToken);
        context.Entry(revision).Property(r => r.ContentHash).CurrentValue = HashB;

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => context.SaveChangesAsync(TestContext.Current.CancellationToken));
        Assert.Contains("ContentHash", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Revision_CannotBeDeleted()
    {
        var project = await SeedProjectAsync();
        var document = await SeedDocumentAsync(project);

        await using var context = _database.CreateContext();
        var revision = await context.DocumentRevisions.SingleAsync(r => r.DocumentId == document.Id, TestContext.Current.CancellationToken);
        context.Remove(revision);

        await Assert.ThrowsAsync<InvalidOperationException>(() => context.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DuplicateRevisionContent_IsAlsoRejectedByTheDatabase()
    {
        var project = await SeedProjectAsync();
        var document = await SeedDocumentAsync(project);

        await using var context = _database.CreateContext();
        var sql = "INSERT INTO DocumentRevisions (Id, DocumentId, Number, OriginalFileName, ContentHash, SizeBytes, StorageReference, ImportedAtUtc, ProcessingStatus) " +
                  "SELECT '00000000-0000-0000-0000-000000000099', DocumentId, 2, 'x.csv', ContentHash, 1, 'x', ImportedAtUtc, 'Pending' FROM DocumentRevisions";

        await Assert.ThrowsAsync<Microsoft.Data.Sqlite.SqliteException>(() => context.Database.ExecuteSqlRawAsync(sql, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ProcessingOutcome_CanBeRecorded()
    {
        var project = await SeedProjectAsync();
        var document = await SeedDocumentAsync(project);

        await using (var context = _database.CreateContext())
        {
            var revision = await context.DocumentRevisions.SingleAsync(r => r.DocumentId == document.Id, TestContext.Current.CancellationToken);
            revision.MarkExtracted("3 rows", T0.AddMinutes(2));
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var context = _database.CreateContext())
        {
            var revision = await context.DocumentRevisions.SingleAsync(r => r.DocumentId == document.Id, TestContext.Current.CancellationToken);
            Assert.Equal(RevisionProcessingStatus.Extracted, revision.ProcessingStatus);
            Assert.Equal("3 rows", revision.ProcessingMessage);
        }
    }

    [Fact]
    public async Task SourceReferences_OfEveryKind_RoundTrip()
    {
        var project = await SeedProjectAsync();
        var document = await SeedDocumentAsync(project);
        var revisionId = document.Revisions[0].Id;

        var cell = SpreadsheetCellReference.Create(project.Id, revisionId, "Equipment", 12, 4, "Airflow", "5000");
        var paragraph = DocumentParagraphReference.Create(project.Id, revisionId, 7, "3 Equipment › 3.1 AHU", false, "AHU-01 shall deliver 5500 L/s.");
        var tableCell = DocumentTableCellReference.Create(project.Id, revisionId, 2, 3, 4, "Capacity", "3 Equipment", "120 kW");

        await using (var context = _database.CreateContext())
        {
            context.SourceReferences.AddRange(cell, paragraph, tableCell);
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var context = _database.CreateContext())
        {
            var loaded = await context.SourceReferences.Where(s => s.DocumentRevisionId == revisionId).ToListAsync(TestContext.Current.CancellationToken);

            var loadedCell = Assert.Single(loaded.OfType<SpreadsheetCellReference>());
            Assert.Equal("D12", loadedCell.CellAddress);
            Assert.Equal("Airflow", loadedCell.ColumnHeader);
            Assert.Equal("5000", loadedCell.ExtractedText);

            var loadedParagraph = Assert.Single(loaded.OfType<DocumentParagraphReference>());
            Assert.Equal(7, loadedParagraph.ParagraphNumber);
            Assert.Equal("3 Equipment › 3.1 AHU", loadedParagraph.HeadingPath);

            var loadedTableCell = Assert.Single(loaded.OfType<DocumentTableCellReference>());
            Assert.Equal((2, 3, 4), (loadedTableCell.TableNumber, loadedTableCell.RowNumber, loadedTableCell.ColumnNumber));
        }
    }

    [Fact]
    public async Task SourceReference_CannotBeChanged()
    {
        var project = await SeedProjectAsync();
        var document = await SeedDocumentAsync(project);
        var reference = SpreadsheetCellReference.Create(project.Id, document.Revisions[0].Id, null, 2, 1, null, "AHU-01");
        await using (var context = _database.CreateContext())
        {
            context.SourceReferences.Add(reference);
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var context = _database.CreateContext())
        {
            var loaded = await context.SourceReferences.SingleAsync(TestContext.Current.CancellationToken);
            context.Entry(loaded).Property(s => s.ExtractedText).CurrentValue = "tampered";

            await Assert.ThrowsAsync<InvalidOperationException>(() => context.SaveChangesAsync(TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task SourceReference_RequiresExistingRevision()
    {
        var project = await SeedProjectAsync();
        await using var context = _database.CreateContext();
        context.SourceReferences.Add(SpreadsheetCellReference.Create(project.Id, Corefinity.Domain.Common.DocumentRevisionId.New(), null, 1, 1, null, "x"));

        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task EngineeringEntity_WithTypedAttributes_RoundTrips()
    {
        var project = await SeedProjectAsync();
        var entity = EngineeringEntity.Create(project.Id, EntityTag.Create("AHU-01"), "Equipment", "Air Handling Unit", null, T0);
        entity.SetAttribute(AttributeKey.Create("airflow"), AttributeValue.FromNumber(5000.5m, "L/s"), T0);
        entity.SetAttribute(AttributeKey.Create("manufacturer"), AttributeValue.FromText("Acme"), T0);
        entity.SetAttribute(AttributeKey.Create("vfd"), AttributeValue.FromBoolean(true), T0);

        await using (var context = _database.CreateContext())
        {
            context.EngineeringEntities.Add(entity);
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var context = _database.CreateContext())
        {
            var loaded = await context.EngineeringEntities.SingleAsync(TestContext.Current.CancellationToken);
            loaded.SetAttribute(AttributeKey.Create("airflow"), AttributeValue.FromNumber(5500m, "L/s"), T0.AddMinutes(1));
            loaded.RemoveAttribute(AttributeKey.Create("vfd"), T0.AddMinutes(1));
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var context = _database.CreateContext())
        {
            var loaded = await context.EngineeringEntities.SingleAsync(TestContext.Current.CancellationToken);
            Assert.Equal("AHU-01", loaded.Tag.Value);
            Assert.Equal(2, loaded.Attributes.Count);
            Assert.Equal(AttributeValue.FromNumber(5500m, "L/s"), loaded.FindAttribute(AttributeKey.Create("airflow"))!.Value);
            Assert.Equal(AttributeValue.FromText("Acme"), loaded.FindAttribute(AttributeKey.Create("manufacturer"))!.Value);
        }
    }

    [Fact]
    public async Task EntityTag_IsUniquePerProject_UsingNormalizedForm()
    {
        var project = await SeedProjectAsync();
        var other = await SeedProjectAsync("P2");
        await using (var context = _database.CreateContext())
        {
            context.EngineeringEntities.Add(EngineeringEntity.Create(project.Id, EntityTag.Create("AHU-01"), "Equipment", null, null, T0));
            context.EngineeringEntities.Add(EngineeringEntity.Create(other.Id, EntityTag.Create("AHU-01"), "Equipment", null, null, T0));
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var context = _database.CreateContext())
        {
            context.EngineeringEntities.Add(EngineeringEntity.Create(project.Id, EntityTag.Create("ahu - 01"), "Equipment", null, null, T0));
            await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync(TestContext.Current.CancellationToken));
        }
    }
}
