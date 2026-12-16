using CommunityToolkit.Mvvm.ComponentModel;

using Corefinity.Desktop.Services;

namespace Corefinity.Desktop.ViewModels;

/// <summary>Base for navigable pages: a title, a busy flag and an inline error/status line.</summary>
public abstract partial class PageViewModel(UseCaseRunner runner) : ObservableObject
{
    protected UseCaseRunner Runner { get; } = runner;

    public abstract string Title { get; }

    /// <summary>True when the page can only be used with a project open.</summary>
    public virtual bool RequiresProject => false;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private string? _statusMessage;

    /// <summary>Called each time the page is shown. Reloads data so pages never show stale state.</summary>
    public virtual Task OnNavigatedToAsync() => Task.CompletedTask;

    /// <summary>
    /// Runs an action with busy/error handling. Expected failures (rule violations, bad input) are shown on the
    /// page; anything else propagates to the global handler, which logs it and informs the user.
    /// </summary>
    protected async Task ExecuteAsync(Func<Task> action, string? successMessage = null)
    {
        ArgumentNullException.ThrowIfNull(action);
        ErrorMessage = null;
        StatusMessage = null;
        IsBusy = true;
        try
        {
            await action().ConfigureAwait(true);
            if (successMessage is not null)
            {
                // Actions may set their own, more specific StatusMessage; only a given message replaces it.
                StatusMessage = successMessage;
            }
        }
        catch (Exception ex) when (UseCaseRunner.IsExpected(ex))
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
