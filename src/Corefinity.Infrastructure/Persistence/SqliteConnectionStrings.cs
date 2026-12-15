using Corefinity.Application.Common.Abstractions;

using Microsoft.Data.Sqlite;

namespace Corefinity.Infrastructure.Persistence;

internal static class SqliteConnectionStrings
{
    /// <summary>Configured connection string, or the default database file in the local data root.</summary>
    public static string Resolve(PersistenceOptions options, ILocalDataLocation location)
    {
        var builder = new SqliteConnectionStringBuilder(options.ConnectionString ?? string.Empty);
        if (string.IsNullOrWhiteSpace(options.ConnectionString))
        {
            builder.DataSource = Path.Combine(location.RootPath, PersistenceOptions.DefaultFileName);
        }

        // Referential integrity is part of the model; never run without it.
        builder.ForeignKeys = true;
        return builder.ToString();
    }
}
