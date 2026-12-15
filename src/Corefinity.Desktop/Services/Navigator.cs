using Corefinity.Desktop.ViewModels;

using Microsoft.Extensions.DependencyInjection;

namespace Corefinity.Desktop.Services;

/// <summary>Switches the shell's current page. Pages are singletons so their state survives navigation.</summary>
public interface INavigator
{
    PageViewModel? CurrentPage { get; }

    event EventHandler? CurrentPageChanged;

    Task NavigateToAsync<TPage>()
        where TPage : PageViewModel;

    Task NavigateToAsync(Type pageType);
}

internal sealed class Navigator(IServiceProvider services, ProjectContext projectContext) : INavigator
{
    public PageViewModel? CurrentPage { get; private set; }

    public event EventHandler? CurrentPageChanged;

    public Task NavigateToAsync<TPage>()
        where TPage : PageViewModel => NavigateToAsync(typeof(TPage));

    public async Task NavigateToAsync(Type pageType)
    {
        var page = (PageViewModel)services.GetRequiredService(pageType);
        if (page.RequiresProject && !projectContext.HasProject)
        {
            page.ErrorMessage = "Open a project on the Projects page first.";
        }

        CurrentPage = page;
        CurrentPageChanged?.Invoke(this, EventArgs.Empty);
        if (!page.RequiresProject || projectContext.HasProject)
        {
            await page.OnNavigatedToAsync().ConfigureAwait(true);
        }
    }
}
