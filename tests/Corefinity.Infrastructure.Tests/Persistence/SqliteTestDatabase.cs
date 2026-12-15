using Corefinity.Infrastructure.Persistence;

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Corefinity.Infrastructure.Tests.Persistence;

/// <summary>
/// A real SQLite database (in memory, kept alive by one open connection) with the committed migrations applied.
/// Not the EF in-memory provider: constraints, conversions and SQL translation are exercised for real.
/// </summary>
public sealed class SqliteTestDatabase : IDisposable
{
    private readonly SqliteConnection _connection;

    public SqliteTestDatabase()
    {
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();
        using var context = CreateContext();
        context.Database.Migrate();
    }

    /// <summary>A fresh context (empty change tracker) over the same database, like a new unit of work.</summary>
    public CorefinityDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<CorefinityDbContext>().UseSqlite(_connection).Options);

    public void Dispose() => _connection.Dispose();
}
