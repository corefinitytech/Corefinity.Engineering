namespace Corefinity.Application.Common.Abstractions;

/// <summary>Commits all changes made through repositories in the current scope as one transaction.</summary>
public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
