using Corefinity.Infrastructure.Persistence;

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Corefinity.Infrastructure.Tests.Persistence;

public sealed class LocationKeyMigrationTests
{
    [Fact]
    public async Task ReferencesExtractedBeforeLocationKeys_AreBackfilled()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=False");
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var context = new CorefinityDbContext(new DbContextOptionsBuilder<CorefinityDbContext>().UseSqlite(connection).Options);
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync("20261215162623_AddAuditEvents", TestContext.Current.CancellationToken);

        await using (var insert = connection.CreateCommand())
        {
            insert.CommandText = """
                INSERT INTO SourceReferences (Id, ProjectId, DocumentRevisionId, ExtractedText, Kind, Worksheet, RowNumber, ColumnNumber, ParagraphNumber, TableNumber, IsHeading)
                VALUES
                ('00000000-0000-0000-0000-000000000001', 'p', 'r', 'a', 'spreadsheet-cell', 'Equipment', 2, 4, NULL, NULL, NULL),
                ('00000000-0000-0000-0000-000000000002', 'p', 'r', 'b', 'spreadsheet-cell', NULL, 12, 28, NULL, NULL, NULL),
                ('00000000-0000-0000-0000-000000000003', 'p', 'r', 'c', 'spreadsheet-cell', NULL, 1, 703, NULL, NULL, NULL),
                ('00000000-0000-0000-0000-000000000004', 'p', 'r', 'd', 'document-paragraph', NULL, NULL, NULL, 7, NULL, 0),
                ('00000000-0000-0000-0000-000000000005', 'p', 'r', 'e', 'document-table-cell', NULL, 2, 3, NULL, 1, NULL);
                """;
            await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        await migrator.MigrateAsync(cancellationToken: TestContext.Current.CancellationToken);

        await using var select = connection.CreateCommand();
        select.CommandText = "SELECT LocationKey FROM SourceReferences ORDER BY Id";
        var keys = new List<string>();
        await using var reader = await select.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            keys.Add(reader.GetString(0));
        }

        Assert.Equal(["Equipment!D2", "AB12", "AAA1", "P7", "T1.R2C3"], keys);
    }
}
