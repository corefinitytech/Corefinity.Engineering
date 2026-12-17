using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Corefinity.Application.EngineeringData;
using Corefinity.Application.Integrations;
using Corefinity.Desktop.Services;

namespace Corefinity.Desktop.ViewModels.Pages;

/// <summary>
/// §15 step 7: ask the Revit add-in for a snapshot, import it, and link model elements to engineering entities.
/// The desktop never talks to Revit directly; it writes requests into the exchange folder and reads responses.
/// </summary>
public sealed partial class RevitModelViewModel(UseCaseRunner runner, ProjectContext projectContext) : PageViewModel(runner)
{
    private int _loadVersion;

    public override string Title => "Revit Model";

    public override bool RequiresProject => true;

    public ProjectContext ProjectContext { get; } = projectContext;

    public ObservableCollection<RevitModelView> Models { get; } = [];

    public ObservableCollection<ModelElementView> Elements { get; } = [];

    /// <summary>Tags of confirmed engineering entities, for manual linking.</summary>
    public ObservableCollection<string> EntityTags { get; } = [];

    [ObservableProperty]
    private string _exchangeFolder = string.Empty;

    [ObservableProperty]
    private string _categories = string.Join(", ", RevitDefaults.SnapshotCategories);

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LinkSuggestedCommand))]
    private RevitModelView? _selectedModel;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LinkCommand), nameof(UnlinkCommand))]
    private ModelElementView? _selectedElement;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LinkCommand))]
    private string? _linkTag;

    public override Task OnNavigatedToAsync() => ExecuteAsync(async () =>
    {
        ExchangeFolder = await Runner.RunAsync<IRevitIntegrationService, string>((s, _) => Task.FromResult(s.ExchangeFolder)).ConfigureAwait(true);
        await ReceiveCoreAsync(quietWhenEmpty: true).ConfigureAwait(true);
    });

    partial void OnSelectedModelChanged(RevitModelView? value) => _ = ExecuteAsync(() => LoadElementsAsync(value));

    partial void OnSelectedElementChanged(ModelElementView? value) => LinkTag = value?.LinkedTag ?? value?.SuggestedTag;

    [RelayCommand]
    private Task RequestSnapshotAsync() => ExecuteAsync(async () =>
    {
        if (ProjectContext.Current is not { } project)
        {
            return;
        }

        var categories = Categories.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries);
        var path = await Runner.RunAsync<IRevitIntegrationService, string>((s, ct) => s.RequestSnapshotAsync(project.Id, categories, ct)).ConfigureAwait(true);
        StatusMessage = $"Request written to {path}. With the model open in Revit, the Corefinity add-in answers automatically " +
            "(or use Corefinity > Process requests in Revit). Then press Receive from Revit.";
    });

    [RelayCommand]
    private Task ReceiveAsync() => ExecuteAsync(() => ReceiveCoreAsync(quietWhenEmpty: false));

    [RelayCommand(CanExecute = nameof(CanLinkSuggested))]
    private Task LinkSuggestedAsync() => ExecuteAsync(async () =>
    {
        var model = SelectedModel!;
        var line = await Runner.RunAsync<IRevitIntegrationService, string>((s, ct) => s.LinkSuggestedAsync(model.Id, ct)).ConfigureAwait(true);
        await ReloadAsync(model.Id).ConfigureAwait(true);
        StatusMessage = line;
    });

    private bool CanLinkSuggested() => SelectedModel is not null;

    [RelayCommand(CanExecute = nameof(CanLink))]
    private Task LinkAsync() => ExecuteAsync(async () =>
    {
        var (model, element, tag) = (SelectedModel!, SelectedElement!, LinkTag!);
        var line = await Runner.RunAsync<IRevitIntegrationService, string>((s, ct) => s.LinkAsync(model.Id, element.UniqueId, tag, ct)).ConfigureAwait(true);
        await ReloadAsync(model.Id).ConfigureAwait(true);
        StatusMessage = line;
    });

    private bool CanLink() => SelectedModel is not null && SelectedElement is { ReferenceId: null } && !string.IsNullOrWhiteSpace(LinkTag);

    [RelayCommand(CanExecute = nameof(CanUnlink))]
    private Task UnlinkAsync() => ExecuteAsync(async () =>
    {
        var (model, reference) = (SelectedModel!, SelectedElement!.ReferenceId!.Value);
        var line = await Runner.RunAsync<IRevitIntegrationService, string>((s, ct) => s.UnlinkAsync(reference, ct)).ConfigureAwait(true);
        await ReloadAsync(model.Id).ConfigureAwait(true);
        StatusMessage = line;
    });

    private bool CanUnlink() => SelectedElement?.ReferenceId is not null;

    private async Task ReceiveCoreAsync(bool quietWhenEmpty)
    {
        if (ProjectContext.Current is not { } project)
        {
            return;
        }

        var outcome = await Runner.RunAsync<IRevitIntegrationService, ExchangeOutcome>((s, ct) => s.ReceiveAsync(project.Id, ct)).ConfigureAwait(true);
        // When something new arrived, show the model whose snapshot is newest: that is the one the engineer just asked for.
        await ReloadAsync(SelectedModel?.Id, preferLatestSnapshot: outcome.Lines.Count > 0).ConfigureAwait(true);
        if (!quietWhenEmpty || outcome.Lines.Count > 0)
        {
            StatusMessage = outcome.Summary;
        }
    }

    private async Task ReloadAsync(Domain.Common.RevitModelId? selectedId, bool preferLatestSnapshot = false)
    {
        if (ProjectContext.Current is not { } project)
        {
            Models.Clear();
            Elements.Clear();
            return;
        }

        var models = await Runner.RunAsync<IRevitIntegrationService, IReadOnlyList<RevitModelView>>((s, ct) => s.ListModelsAsync(project.Id, ct)).ConfigureAwait(true);
        var entities = await Runner.RunAsync<IReviewService, IReadOnlyList<EngineeringEntityView>>((s, ct) => s.ListEntitiesAsync(project.Id, ct)).ConfigureAwait(true);
        EntityTags.Clear();
        foreach (var entity in entities)
        {
            EntityTags.Add(entity.Tag);
        }

        Models.Clear();
        foreach (var model in models)
        {
            Models.Add(model);
        }

        var selected = (preferLatestSnapshot ? Models.MaxBy(m => m.LatestSnapshotAtUtc) : null)
            ?? Models.FirstOrDefault(m => m.Id == selectedId)
            ?? Models.FirstOrDefault();
        if (selected == SelectedModel)
        {
            await LoadElementsAsync(selected).ConfigureAwait(true);
        }
        else
        {
            SelectedModel = selected; // loads elements through OnSelectedModelChanged
        }
    }

    private async Task LoadElementsAsync(RevitModelView? model)
    {
        var version = ++_loadVersion;
        var selectedUniqueId = SelectedElement?.UniqueId;
        IReadOnlyList<ModelElementView> list = model is null
            ? []
            : await Runner.RunAsync<IRevitIntegrationService, IReadOnlyList<ModelElementView>>((s, ct) => s.ListElementsAsync(model.Id, ct)).ConfigureAwait(true);
        if (version != _loadVersion)
        {
            return;
        }

        Elements.Clear();
        foreach (var element in list)
        {
            Elements.Add(element);
        }

        SelectedElement = Elements.FirstOrDefault(e => e.UniqueId == selectedUniqueId);
    }
}
