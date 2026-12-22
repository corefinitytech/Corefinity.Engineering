using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Corefinity.Application.HvacBuild;
using Corefinity.Application.HvacDesign;
using Corefinity.Application.Integrations;
using Corefinity.Desktop.Services;
using Corefinity.Domain.HvacBuild;

namespace Corefinity.Desktop.ViewModels.Pages;

/// <summary>
/// The HVAC builder (D-030): read a DWG plan, say which blocks and layers become which Revit types, make a build plan,
/// approve it and send it to Revit, then receive what Revit built.
/// </summary>
public sealed partial class HvacBuilderViewModel(UseCaseRunner runner, ProjectContext projectContext, IDialogService dialogs) : PageViewModel(runner)
{
    private CatalogView? _catalog;

    public override string Title => "HVAC Builder";

    public override bool RequiresProject => true;

    public ProjectContext ProjectContext { get; } = projectContext;

    public ObservableCollection<DrawingBlockSummary> Blocks { get; } = [];

    public ObservableCollection<DrawingLayerSummary> LineLayers { get; } = [];

    public ObservableCollection<RevitModelView> Models { get; } = [];

    public ObservableCollection<BuildRuleView> Rules { get; } = [];

    public ObservableCollection<BuildPlanView> Plans { get; } = [];

    public ObservableCollection<BuildItemView> Items { get; } = [];

    public ObservableCollection<string> Levels { get; } = [];

    public ObservableCollection<string> FamilyNames { get; } = [];

    public ObservableCollection<string> TypeNames { get; } = [];

    public ObservableCollection<string> SystemNames { get; } = [];

    public IReadOnlyList<KindOption> Kinds { get; } =
    [
        new(BuildElementKind.Equipment, "Equipment (block → Mechanical Equipment)"),
        new(BuildElementKind.AirTerminal, "Air terminal (block → Air Terminal)"),
        new(BuildElementKind.Duct, "Duct (layer lines → ducts)"),
    ];

    [ObservableProperty]
    private string _drawingPath = string.Empty;

    [ObservableProperty]
    private string _drawingInfo = "No drawing read yet.";

    [ObservableProperty]
    private string _catalogInfo = "No catalog yet. Request it from Revit so family, duct and level names can be picked from lists.";

    [ObservableProperty]
    private RevitModelView? _selectedModel;

    [ObservableProperty]
    private DrawingBlockSummary? _selectedBlock;

    [ObservableProperty]
    private DrawingLayerSummary? _selectedLineLayer;

    [ObservableProperty]
    private BuildRuleView? _selectedRule;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDuctRule), nameof(IsInstanceRule))]
    private KindOption? _ruleKind;

    [ObservableProperty]
    private string _ruleSource = string.Empty;

    [ObservableProperty]
    private string? _ruleFamily;

    [ObservableProperty]
    private string? _ruleType;

    [ObservableProperty]
    private string? _ruleSystem;

    [ObservableProperty]
    private string _ruleOffset = "0";

    [ObservableProperty]
    private string? _ruleWidth;

    [ObservableProperty]
    private string? _ruleHeight;

    [ObservableProperty]
    private string? _ruleDiameter;

    [ObservableProperty]
    private string? _rulePrefix;

    [ObservableProperty]
    private string _levelName = string.Empty;

    [ObservableProperty]
    private string _originX = "0";

    [ObservableProperty]
    private string _originY = "0";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApproveCommand), nameof(SendCommand), nameof(DiscardCommand))]
    private BuildPlanView? _selectedPlan;

    [ObservableProperty]
    private string _planNotes = string.Empty;

    [ObservableProperty]
    private int _selectedTab;

    [ObservableProperty]
    private string _linkModelPath = string.Empty;

    [ObservableProperty]
    private string _designInfo = "Reads the rooms of the selected model and of the models linked into it (request the catalog first), works out each room's air from the project's design basis (ASHRAE 62.1 ventilation), lays out diffusers and grilles, puts a unit in each room and routes supply, return and exhaust ducts above the ceiling, sized by equal friction. Makes one draft build plan per level for you to review.";

    public ObservableCollection<RoomDesign> DesignRooms { get; } = [];

    /// <summary>The last design checked against its standards.</summary>
    public ObservableCollection<DesignCheck> DesignChecks { get; } = [];

    /// <summary>The project's design basis, edited on its own tab; its space types are the room rules.</summary>
    public DesignBasisEditor Basis { get; } = new();

    public bool IsDuctRule => RuleKind?.Kind == BuildElementKind.Duct;

    public bool IsInstanceRule => !IsDuctRule;

    public override Task OnNavigatedToAsync() => ExecuteAsync(() => ReloadAsync());

    partial void OnSelectedModelChanged(RevitModelView? value) => _ = ExecuteAsync(LoadCatalogAsync);

    partial void OnRuleKindChanged(KindOption? value) => RefreshNameLists();

    partial void OnRuleFamilyChanged(string? value) => RefreshTypeNames();

    partial void OnSelectedPlanChanged(BuildPlanView? value) => _ = ExecuteAsync(LoadItemsAsync);

    partial void OnSelectedBlockChanged(DrawingBlockSummary? value)
    {
        if (value is null)
        {
            return;
        }

        var existing = Rules.FirstOrDefault(r => r.Kind != BuildElementKind.Duct && string.Equals(r.Source, value.Name, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            SelectedRule = existing;
            return;
        }

        var name = value.Name.ToUpperInvariant();
        var terminal = name.Contains("DIFF", StringComparison.Ordinal) || name.Contains("GRILLE", StringComparison.Ordinal)
            || name.Contains("REGISTER", StringComparison.Ordinal) || name.Contains("TERMINAL", StringComparison.Ordinal);
        StartRule(terminal ? BuildElementKind.AirTerminal : BuildElementKind.Equipment, value.Name, terminal ? "2700" : "0");
    }

    partial void OnSelectedLineLayerChanged(DrawingLayerSummary? value)
    {
        if (value is null)
        {
            return;
        }

        var existing = Rules.FirstOrDefault(r => r.Kind == BuildElementKind.Duct && string.Equals(r.Source, value.Layer, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            SelectedRule = existing;
            return;
        }

        StartRule(BuildElementKind.Duct, value.Layer, "3000");
        RuleWidth = "400";
        RuleHeight = "300";
    }

    partial void OnSelectedRuleChanged(BuildRuleView? value)
    {
        if (value is null)
        {
            return;
        }

        RuleKind = Kinds.First(k => k.Kind == value.Kind);
        RuleSource = value.Source;
        RuleFamily = value.FamilyName;
        RuleType = value.TypeName;
        RuleSystem = value.SystemTypeName;
        RuleOffset = Format(value.OffsetMm) ?? "0";
        RuleWidth = Format(value.WidthMm);
        RuleHeight = Format(value.HeightMm);
        RuleDiameter = Format(value.DiameterMm);
        RulePrefix = value.TagPrefix;
    }

    [RelayCommand]
    private Task ChooseDrawingAsync() => ExecuteAsync(async () =>
    {
        var path = dialogs.PickFile("Choose an HVAC plan drawing", "Drawings (*.dwg;*.dxf)|*.dwg;*.dxf");
        if (path is null)
        {
            return;
        }

        DrawingPath = path;
        await ReadDrawingAsync().ConfigureAwait(true);
    });

    [RelayCommand]
    private Task ReadDrawingAgainAsync() => ExecuteAsync(ReadDrawingAsync);

    [RelayCommand]
    private Task RequestCatalogAsync() => ExecuteAsync(async () =>
    {
        if (ProjectContext.Current is not { } project)
        {
            return;
        }

        await Runner.RunAsync<IHvacBuilderService, string>((s, ct) => s.RequestCatalogAsync(project.Id, ct)).ConfigureAwait(true);
        StatusMessage = "Asked Revit for the active model's levels, family types, duct types and duct systems. Revit answers when idle; then press Receive from Revit.";
    });

    [RelayCommand]
    private Task ReceiveAsync() => ExecuteAsync(async () =>
    {
        if (ProjectContext.Current is not { } project)
        {
            return;
        }

        var outcome = await Runner.RunAsync<IRevitIntegrationService, ExchangeOutcome>((s, ct) => s.ReceiveAsync(project.Id, ct)).ConfigureAwait(true);

        // A catalog comes from the model open in Revit, which is the one snapshotted last: show that one.
        await ReloadAsync(newest: outcome.Summary.Contains("catalog of", StringComparison.Ordinal)).ConfigureAwait(true);
        StatusMessage = outcome.Summary;
    });

    [RelayCommand]
    private void NewRule() => StartRule(BuildElementKind.Equipment, string.Empty, "0");

    [RelayCommand]
    private Task SaveRuleAsync() => ExecuteAsync(async () =>
    {
        if (ProjectContext.Current is not { } project || RuleKind is null)
        {
            return;
        }

        var kind = RuleKind.Kind;
        var spec = new BuildRuleSpec(
            kind,
            RuleSource,
            kind == BuildElementKind.Duct ? null : RuleFamily,
            RuleType ?? string.Empty,
            kind == BuildElementKind.Duct ? RuleSystem : null,
            Number(RuleOffset, "Height above level") ?? 0,
            kind == BuildElementKind.Duct ? Number(RuleWidth, "Width") : null,
            kind == BuildElementKind.Duct ? Number(RuleHeight, "Height") : null,
            kind == BuildElementKind.Duct ? Number(RuleDiameter, "Diameter") : null,
            string.IsNullOrWhiteSpace(RulePrefix) ? null : RulePrefix.Trim());
        var message = await Runner.RunAsync<IHvacBuilderService, string>((s, ct) => s.SaveRuleAsync(project.Id, spec, ct)).ConfigureAwait(true);
        await LoadRulesAsync().ConfigureAwait(true);
        StatusMessage = message;
    });

    [RelayCommand]
    private Task DeleteRuleAsync() => ExecuteAsync(async () =>
    {
        if (SelectedRule is not { } rule || !dialogs.Confirm("Delete rule", $"Delete the rule for '{rule.Source}'?"))
        {
            return;
        }

        var message = await Runner.RunAsync<IHvacBuilderService, string>((s, ct) => s.DeleteRuleAsync(rule.Id, ct)).ConfigureAwait(true);
        await LoadRulesAsync().ConfigureAwait(true);
        StatusMessage = message;
    });

    [RelayCommand]
    private Task CreatePlanAsync() => ExecuteAsync(async () =>
    {
        if (ProjectContext.Current is not { } project)
        {
            return;
        }

        if (SelectedModel is not { } model)
        {
            throw new Domain.Common.DomainException("Choose the Revit model to build in. A model appears here after its snapshot is received on the Revit Model page.");
        }

        var request = new CreatePlanRequest(project.Id, DrawingPath, model.Id, LevelName,
            Number(OriginX, "Origin X") ?? 0, Number(OriginY, "Origin Y") ?? 0);
        var outcome = await Runner.RunAsync<IHvacBuilderService, CreatePlanOutcome>((s, ct) => s.CreatePlanAsync(request, ct)).ConfigureAwait(true);
        await LoadPlansAsync(outcome.PlanId).ConfigureAwait(true);
        PlanNotes = string.Join(Environment.NewLine, outcome.Notes);
        StatusMessage = outcome.Summary + " Review the items, then Approve.";
    });

    [RelayCommand]
    private Task LinkModelAsync() => ExecuteAsync(async () =>
    {
        if (ProjectContext.Current is not { } project)
        {
            return;
        }

        // Several models (architectural, structural) are separated by semicolons.
        var paths = LinkModelPath.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(p => p.Trim('"')).ToList();
        await Runner.RunAsync<IHvacBuilderService, string>((s, ct) => s.RequestCatalogAsync(project.Id, paths, ct)).ConfigureAwait(true);
        StatusMessage = $"Asked Revit to link {string.Join(" and ", paths.Select(System.IO.Path.GetFileName))} into the active model (origin to origin) and send the catalog with its rooms. When Revit has answered, press Receive from Revit, then Design HVAC for every room.";
    });

    [RelayCommand]
    private Task DesignAsync() => ExecuteAsync(async () =>
    {
        if (ProjectContext.Current is not { } project)
        {
            return;
        }

        if (SelectedModel is not { } model)
        {
            throw new Domain.Common.DomainException("Choose the Revit model to design in. It must have the architectural model linked (or rooms placed), and its catalog received.");
        }

        var outcome = await Runner.RunAsync<IHvacBuilderService, DesignOutcome>((s, ct) => s.DesignFromRoomsAsync(project.Id, model.Id, ct)).ConfigureAwait(true);
        DesignRooms.Clear();
        foreach (var room in outcome.Rooms)
        {
            DesignRooms.Add(room);
        }

        DesignChecks.Clear();
        foreach (var check in outcome.Checks)
        {
            DesignChecks.Add(check);
        }

        await LoadPlansAsync(outcome.PlanIds.Count > 0 ? outcome.PlanIds[0] : null).ConfigureAwait(true);
        PlanNotes = string.Join(Environment.NewLine, outcome.Notes);
        StatusMessage = outcome.Summary;
    });

    [RelayCommand]
    private Task SendAllDraftsAsync() => ExecuteAsync(async () =>
    {
        if (ProjectContext.Current is not { } project)
        {
            return;
        }

        var drafts = Plans.Where(p => p.CanApprove).ToList();
        if (drafts.Count == 0)
        {
            throw new Domain.Common.DomainException("There are no draft plans to approve.");
        }

        var levels = string.Join(", ", drafts.Select(p => p.LevelName));
        if (!dialogs.Confirm("Approve and send all drafts", $"Approve and send {drafts.Count} draft plan(s) to Revit ({levels})? Revit builds them one after another, each level in its own undoable group."))
        {
            return;
        }

        foreach (var plan in drafts)
        {
            await Runner.RunAsync<IHvacBuilderService, string>((s, ct) => s.ApproveAsync(plan.Id, ct)).ConfigureAwait(true);
            await Runner.RunAsync<IHvacBuilderService, string>((s, ct) => s.SendAsync(plan.Id, ct)).ConfigureAwait(true);
        }

        await LoadPlansAsync(null).ConfigureAwait(true);
        StatusMessage = $"Sent {drafts.Count} plan(s) to Revit. When Revit has built them, press Receive from Revit to see each result.";
        _ = project;
    });

    [RelayCommand(CanExecute = nameof(CanApprove))]
    private Task ApproveAsync() => PlanActionAsync(
        p => dialogs.Confirm("Approve build plan", $"Approve building {p.Contents} in '{p.ModelTitle}' on {p.LevelName}?\n\nNothing is sent until you press Send to Revit."),
        (s, id, ct) => s.ApproveAsync(id, ct));

    [RelayCommand(CanExecute = nameof(CanSend))]
    private Task SendAsync() => PlanActionAsync(
        p => dialogs.Confirm("Send to Revit", $"Send the plan to Revit? The add-in will create {p.Contents} in '{p.ModelTitle}' on {p.LevelName}, in one transaction (Undo in Revit removes it)."),
        (s, id, ct) => s.SendAsync(id, ct));

    [RelayCommand(CanExecute = nameof(CanDiscard))]
    private Task DiscardAsync() => PlanActionAsync(p => dialogs.Confirm("Discard build plan", "Discard this plan? It stays in the history."), (s, id, ct) => s.DiscardAsync(id, ct));

    private bool CanApprove() => SelectedPlan?.CanApprove == true;

    private bool CanSend() => SelectedPlan?.CanSend == true;

    private bool CanDiscard() => SelectedPlan?.CanDiscard == true;

    private Task PlanActionAsync(Func<BuildPlanView, bool> confirm, Func<IHvacBuilderService, Domain.Common.BuildPlanId, CancellationToken, Task<string>> action) => ExecuteAsync(async () =>
    {
        if (SelectedPlan is not { } plan || !confirm(plan))
        {
            return;
        }

        var message = await Runner.RunAsync<IHvacBuilderService, string>((s, ct) => action(s, plan.Id, ct)).ConfigureAwait(true);
        await LoadPlansAsync(plan.Id).ConfigureAwait(true);
        StatusMessage = message;
    });

    private async Task ReadDrawingAsync()
    {
        if (string.IsNullOrWhiteSpace(DrawingPath))
        {
            return;
        }

        var summary = await Runner.RunAsync<IHvacBuilderService, DrawingSummary>((s, ct) => s.ReadDrawingAsync(DrawingPath, ct)).ConfigureAwait(true);
        Blocks.Clear();
        foreach (var block in summary.Blocks)
        {
            Blocks.Add(block);
        }

        LineLayers.Clear();
        foreach (var layer in summary.LineLayers)
        {
            LineLayers.Add(layer);
        }

        DrawingInfo = string.Create(CultureInfo.CurrentCulture,
            $"{summary.Name} ({summary.Units}): {summary.Blocks.Sum(b => b.Count)} block(s) of {summary.Blocks.Count} kind(s), {summary.LineLayers.Sum(l => l.LineCount)} line(s) on {summary.LineLayers.Count} layer(s), {summary.TextCount} text(s).")
            + (summary.Warnings.Count > 0 ? " Warnings: " + string.Join(" ", summary.Warnings.Take(3)) : string.Empty);
        StatusMessage = "Drawing read. Select a block or a line layer to make a rule for it.";
    }

    private async Task ReloadAsync(bool newest = false)
    {
        if (ProjectContext.Current is not { } project)
        {
            return;
        }

        var models = await Runner.RunAsync<IRevitIntegrationService, IReadOnlyList<RevitModelView>>((s, ct) => s.ListModelsAsync(project.Id, ct)).ConfigureAwait(true);
        var selected = newest ? null : SelectedModel?.Id;
        Models.Clear();
        foreach (var model in models.OrderByDescending(m => m.LatestSnapshotAtUtc))
        {
            Models.Add(model);
        }

        SelectedModel = Models.FirstOrDefault(m => m.Id == selected) ?? Models.MaxBy(m => m.LatestSnapshotAtUtc);
        await LoadCatalogAsync().ConfigureAwait(true);
        await LoadBasisAsync().ConfigureAwait(true);
        await LoadRulesAsync().ConfigureAwait(true);
        await LoadPlansAsync(SelectedPlan?.Id).ConfigureAwait(true);
        RuleKind ??= Kinds[0];
    }

    private async Task LoadBasisAsync()
    {
        if (ProjectContext.Current is not { } project)
        {
            return;
        }

        var basis = await Runner.RunAsync<IHvacBuilderService, DesignBasisView>((s, ct) => s.GetDesignBasisAsync(project.Id, ct)).ConfigureAwait(true);
        Basis.Load(basis.Document, basis.Revision, basis.UpdatedBy, basis.UpdatedAtUtc);
    }

    [RelayCommand]
    private Task SaveBasisAsync() => ExecuteAsync(async () =>
    {
        if (ProjectContext.Current is not { } project)
        {
            return;
        }

        var document = Basis.ToDocument();
        StatusMessage = await Runner.RunAsync<IHvacBuilderService, string>((s, ct) => s.SaveDesignBasisAsync(project.Id, document, ct)).ConfigureAwait(true);
        await LoadBasisAsync().ConfigureAwait(true);
    });

    [RelayCommand]
    private Task ReloadBasisAsync() => ExecuteAsync(async () =>
    {
        await LoadBasisAsync().ConfigureAwait(true);
        StatusMessage = "Reloaded the saved design basis; unsaved edits were dropped.";
    });

    [RelayCommand]
    private void AddSpaceType() =>
        Basis.SpaceTypes.Insert(0, new SpaceTypeRow { Name = "New space type", Keywords = "name keyword", Basis = "Project rule" });

    [RelayCommand]
    private void RemoveSpaceType(SpaceTypeRow? row)
    {
        if (row is not null)
        {
            Basis.SpaceTypes.Remove(row);
        }
    }

    private async Task LoadCatalogAsync()
    {
        _catalog = SelectedModel is { } model
            ? await Runner.RunAsync<IHvacBuilderService, CatalogView?>((s, ct) => s.GetCatalogAsync(model.Id, ct)).ConfigureAwait(true)
            : null;
        // Refilling the list clears an editable combo's text, so keep the engineer's level across a reload.
        var level = LevelName;
        Levels.Clear();
        foreach (var name in _catalog?.Levels ?? [])
        {
            Levels.Add(name);
        }

        LevelName = !string.IsNullOrWhiteSpace(level) ? level : Levels.FirstOrDefault() ?? string.Empty;

        CatalogInfo = _catalog is { } c
            ? string.Create(CultureInfo.CurrentCulture, $"Catalog from Revit ({c.CapturedAtUtc.ToLocalTime():g}): {c.Levels.Count} level(s), {c.FamilyTypes.Count} equipment and air terminal type(s), {c.DuctTypes.Count} duct type(s), {c.DuctSystemTypes.Count} duct system(s).")
            : "No catalog yet. Request it from Revit so family, duct and level names can be picked from lists.";
        RefreshNameLists();
    }

    private async Task LoadRulesAsync()
    {
        if (ProjectContext.Current is not { } project)
        {
            return;
        }

        var rules = await Runner.RunAsync<IHvacBuilderService, IReadOnlyList<BuildRuleView>>((s, ct) => s.ListRulesAsync(project.Id, ct)).ConfigureAwait(true);
        Rules.Clear();
        foreach (var rule in rules)
        {
            Rules.Add(rule);
        }
    }

    private async Task LoadPlansAsync(Domain.Common.BuildPlanId? select)
    {
        if (ProjectContext.Current is not { } project)
        {
            return;
        }

        var plans = await Runner.RunAsync<IHvacBuilderService, IReadOnlyList<BuildPlanView>>((s, ct) => s.ListPlansAsync(project.Id, ct)).ConfigureAwait(true);
        Plans.Clear();
        foreach (var plan in plans)
        {
            Plans.Add(plan);
        }

        SelectedPlan = Plans.FirstOrDefault(p => p.Id == select) ?? Plans.FirstOrDefault();
    }

    private async Task LoadItemsAsync()
    {
        Items.Clear();
        if (SelectedPlan is not { } plan)
        {
            return;
        }

        foreach (var item in await Runner.RunAsync<IHvacBuilderService, IReadOnlyList<BuildItemView>>((s, ct) => s.ListItemsAsync(plan.Id, ct)).ConfigureAwait(true))
        {
            Items.Add(item);
        }
    }

    private void StartRule(BuildElementKind kind, string source, string offset)
    {
        SelectedRule = null;
        RuleKind = Kinds.First(k => k.Kind == kind);
        RuleSource = source;
        RuleFamily = null;
        RuleType = null;
        RuleSystem = kind == BuildElementKind.Duct ? SystemNames.FirstOrDefault(n => n.Contains("Supply", StringComparison.OrdinalIgnoreCase)) : null;
        RuleOffset = offset;
        RuleWidth = RuleHeight = RuleDiameter = RulePrefix = null;
    }

    private void RefreshNameLists()
    {
        FamilyNames.Clear();
        SystemNames.Clear();
        if (_catalog is { } catalog)
        {
            var category = RuleKind?.Kind == BuildElementKind.AirTerminal ? "Air Terminals" : "Mechanical Equipment";
            foreach (var family in catalog.FamilyTypes.Where(t => t.Category == category).Select(t => t.FamilyName).Distinct(StringComparer.Ordinal))
            {
                FamilyNames.Add(family);
            }

            foreach (var system in catalog.DuctSystemTypes)
            {
                SystemNames.Add(system);
            }
        }

        RefreshTypeNames();
    }

    private void RefreshTypeNames()
    {
        TypeNames.Clear();
        if (_catalog is not { } catalog)
        {
            return;
        }

        var names = RuleKind?.Kind == BuildElementKind.Duct
            ? catalog.DuctTypes.Select(d => d.Name)
            : catalog.FamilyTypes.Where(t => string.Equals(t.FamilyName, RuleFamily, StringComparison.Ordinal)).Select(t => t.TypeName);
        foreach (var name in names.Distinct(StringComparer.Ordinal))
        {
            TypeNames.Add(name);
        }
    }

    private static double? Number(string? text, string field)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            || double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out value)
            ? value
            : throw new Domain.Common.DomainException($"{field} must be a number of millimetres.");
    }

    private static string? Format(double? value) => value?.ToString("0.###", CultureInfo.InvariantCulture);
}

public sealed record KindOption(BuildElementKind Kind, string Text)
{
    public override string ToString() => Text;
}
