namespace Corefinity.Application.Common.Abstractions;

/// <summary>Brings the local database to the schema version this build expects (applies pending migrations).</summary>
public interface IDatabaseInitializer
{
    Task InitializeAsync(CancellationToken cancellationToken);
}
