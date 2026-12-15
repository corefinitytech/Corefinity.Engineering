using Corefinity.Application.Common.Errors;
using Corefinity.Domain.Common;

using Microsoft.Extensions.DependencyInjection;

namespace Corefinity.Desktop.Services;

/// <summary>
/// Runs one user action against a fresh DI scope, so every action gets its own unit of work (DbContext)
/// and no tracked state leaks between screens.
/// </summary>
public sealed class UseCaseRunner(IServiceScopeFactory scopeFactory)
{
    public async Task<TResult> RunAsync<TService, TResult>(Func<TService, CancellationToken, Task<TResult>> action, CancellationToken cancellationToken = default)
        where TService : notnull
    {
        ArgumentNullException.ThrowIfNull(action);
        await using var scope = scopeFactory.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>(), cancellationToken).ConfigureAwait(true);
    }

    /// <summary>True for failures caused by user input or business rules, shown inline rather than as a crash.</summary>
    public static bool IsExpected(Exception exception) =>
        exception is DomainException or NotFoundException or InputFileException;
}
