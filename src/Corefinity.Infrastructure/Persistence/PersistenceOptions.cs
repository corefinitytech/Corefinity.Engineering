namespace Corefinity.Infrastructure.Persistence;

/// <summary>Database configuration. Bound from the <c>Corefinity:Database</c> section.</summary>
public sealed class PersistenceOptions
{
    public const string SectionName = "Corefinity:Database";

    /// <summary>Default database file name inside the local data root.</summary>
    public const string DefaultFileName = "corefinity.db";

    /// <summary>
    /// Optional full SQLite connection string. When omitted, the database is <see cref="DefaultFileName"/>
    /// in the local data root. Only SQLite is implemented; the model avoids SQLite-specific types (D-019).
    /// </summary>
    public string? ConnectionString { get; set; }
}
