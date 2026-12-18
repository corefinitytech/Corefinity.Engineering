using System.Text.Json;

using Corefinity.Application.Common.Abstractions;
using Corefinity.Application.Common.Errors;
using Corefinity.Application.HvacBuild;
using Corefinity.Contracts.Common;
using Corefinity.Contracts.Revit;
using Corefinity.Domain.Common;
using Corefinity.Domain.HvacBuild;

using Microsoft.Extensions.DependencyInjection;

namespace Corefinity.Infrastructure.Tests.Workflows;

/// <summary>D-030 on the desktop side: drawing, rules, plan, approval, package, Revit's result.</summary>
public sealed class HvacBuilderWorkflowTests : IAsyncLifetime
{
    private TestHost _host = null!;
    private DemoScenario _demo = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await TestHost.StartAsync();
        _demo = await DemoScenario.CreateAsync(_host, confirmValues: false);
        _demo.WriteStandardSnapshot();
        await _demo.ReceiveAsync();
    }

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private static string Drawing()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory!.FullName, "Corefinity.Engineering.sln")))
        {
            directory = directory.Parent;
        }

        return Path.Combine(directory.FullName, "samples", "drawings", "hvac-level1-plan.dwg");
    }

    private Task<T> Run<T>(Func<IHvacBuilderService, Task<T>> action) => _host.RunAsync<IHvacBuilderService, T>(action);

    private async Task AddSampleRulesAsync()
    {
        await Run(s => s.SaveRuleAsync(_demo.Project.Id, new BuildRuleSpec(BuildElementKind.Equipment, "AHU", "M_AHU", "Large", null, 0, null, null, null, null), CancellationToken.None));
        await Run(s => s.SaveRuleAsync(_demo.Project.Id, new BuildRuleSpec(BuildElementKind.Equipment, "fcu", "M_FCU", "Horizontal", null, 2800, null, null, null, null), CancellationToken.None));
        await Run(s => s.SaveRuleAsync(_demo.Project.Id, new BuildRuleSpec(BuildElementKind.AirTerminal, "SUPPLY DIFFUSER 600x600", "M_Supply Diffuser", "600x600", null, 2700, null, null, null, "SD"), CancellationToken.None));
        await Run(s => s.SaveRuleAsync(_demo.Project.Id, new BuildRuleSpec(BuildElementKind.Duct, "M-DUCT-SUPPLY", null, "Radius Elbows / Tees", "Supply Air", 3000, 600, 400, null, null), CancellationToken.None));
    }

    private async Task<BuildPlanId> CreatePlanAsync()
    {
        var model = await _demo.ModelAsync();
        var outcome = await Run(s => s.CreatePlanAsync(new CreatePlanRequest(_demo.Project.Id, Drawing(), model.Id, "Level 1", 100000, 0), CancellationToken.None));
        return outcome.PlanId;
    }

    [Fact]
    public async Task Drawing_IsSummarised_ByBlockAndLineLayer()
    {
        var summary = await Run(s => s.ReadDrawingAsync(Drawing(), CancellationToken.None));

        Assert.Contains(summary.Blocks, b => b.Name == "SUPPLY DIFFUSER 600x600" && b.Count == 9 && b.Layers == "M-DIFF-SUPPLY");
        Assert.Contains(summary.Blocks, b => b.Name == "AHU" && b.Attributes == "TAG");
        Assert.Contains(summary.LineLayers, l => l.Layer == "M-DUCT-SUPPLY" && l.LineCount == 13 && l.LengthMetres == 68.22);
    }

    [Fact]
    public async Task Rules_AreAddedOrUpdated_ByKindAndSource()
    {
        await AddSampleRulesAsync();
        await Run(s => s.SaveRuleAsync(_demo.Project.Id, new BuildRuleSpec(BuildElementKind.Equipment, "ahu", "M_AHU", "Small", null, 150, null, null, null, null), CancellationToken.None));

        var rules = await Run(s => s.ListRulesAsync(_demo.Project.Id, CancellationToken.None));

        Assert.Equal(4, rules.Count);
        Assert.Equal(("Small", 150d), rules.Where(r => r.Source == "ahu").Select(r => (r.TypeName, r.OffsetMm)).Single());
    }

    [Fact]
    public async Task Plan_FromTheSampleDrawing_HasEquipmentTerminalsAndSplitDucts()
    {
        await AddSampleRulesAsync();
        var planId = await CreatePlanAsync();

        var items = await Run(s => s.ListItemsAsync(planId, CancellationToken.None));

        Assert.Equal(["AHU-01"], items.Where(i => i.Source == "AHU").Select(i => i.Tag));
        Assert.Equal(["FCU-01", "FCU-02"], items.Where(i => i.Source == "fcu").Select(i => i.Tag).Order());
        Assert.Equal(9, items.Count(i => i.Kind == "Air terminal"));
        Assert.Contains(items, i => i.Tag == "SD-08");
        // the 18.5 m main is split at the three branch points inside it into four pieces, plus eight branches, the
        // 3.72 m extension to the FCUs and its two branches, and the HRU's supply line
        Assert.Equal(16, items.Count(i => i.Kind == "Duct"));
        var plans = await Run(s => s.ListPlansAsync(_demo.Project.Id, CancellationToken.None));
        Assert.Equal(BuildPlanStatus.Draft, Assert.Single(plans).Status);
    }

    [Fact]
    public async Task Plan_IsSentOnlyAfterApproval_AsAPackageMatchingItsSchema()
    {
        await AddSampleRulesAsync();
        var planId = await CreatePlanAsync();

        await Assert.ThrowsAsync<DomainException>(() => Run(s => s.SendAsync(planId, CancellationToken.None)));
        await Run(s => s.ApproveAsync(planId, CancellationToken.None));
        await Run(s => s.SendAsync(planId, CancellationToken.None));

        var file = Assert.Single(Directory.GetFiles(_demo.ToRevit, "revit-build-package-*.json"));
        var json = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);
        Assert.Empty(_host.Provider.GetRequiredService<IJsonSchemaValidator>().Validate(RevitContractSchemas.Get(BuildContractTypes.BuildPackage), json, 10));
        var package = JsonSerializer.Deserialize<BuildPackage>(json, ContractJson.Options)!;
        Assert.Equal(("Level 1", DemoScenario.ModelGuid), (package.LevelName, package.TargetModel.DocumentCreationGuid));
        var ahu = Assert.Single(package.Items, i => i.Mark == "AHU-01");
        Assert.Equal((103000d, 10000d, BuildItemKind.Equipment), (ahu.X, ahu.Y, ahu.Kind));
        await Assert.ThrowsAsync<DomainException>(() => Run(s => s.SendAsync(planId, CancellationToken.None)));
    }

    [Fact]
    public async Task RevitResult_CompletesThePlan_WithElementIds()
    {
        await AddSampleRulesAsync();
        var planId = await CreatePlanAsync();
        await Run(s => s.ApproveAsync(planId, CancellationToken.None));
        await Run(s => s.SendAsync(planId, CancellationToken.None));
        var package = JsonSerializer.Deserialize<BuildPackage>(
            await File.ReadAllTextAsync(Directory.GetFiles(_demo.ToRevit, "revit-build-package-*.json").Single(), TestContext.Current.CancellationToken), ContractJson.Options)!;

        var result = new BuildResult(
            new ContractHeader(BuildContractTypes.BuildResult, RevitContractTypes.Version, Guid.NewGuid(), _demo.Project.Id.Value, _host.Clock.GetUtcNow()),
            package.Header.PackageId,
            new RevitHost("2026", "26.0.4.409", "2026.0", "0.1.0"),
            package.TargetModel,
            PackageOutcome.PartiallyCompleted,
            "Built 23 of 24.",
            [.. package.Items.Select((i, n) => new BuildItemResult(i.ItemId, n > 0, n > 0 ? $"uid-{n}" : null, n > 0 ? "Built." : "Could not place."))]);
        RevitExchangeFolder.WriteAtomically(_demo.FromRevit, RevitExchangeFolder.FileName(result.Header.ContractType, result.Header.PackageId), JsonSerializer.Serialize(result, ContractJson.Options));

        var outcome = await _demo.ReceiveAsync();

        Assert.Contains("build PartiallyCompleted", Assert.Single(outcome.Lines), StringComparison.Ordinal);
        var items = await Run(s => s.ListItemsAsync(planId, CancellationToken.None));
        Assert.Equal(package.Items.Count - 1, items.Count(i => i.Status == nameof(BuildItemStatus.Built) && i.ElementUniqueId is not null));
        Assert.Equal(BuildPlanStatus.PartiallyCompleted, (await Run(s => s.ListPlansAsync(_demo.Project.Id, CancellationToken.None))).Single().Status);
    }

    [Fact]
    public async Task Catalog_OfARegisteredModel_IsKept_AndOffered()
    {
        await Run(s => s.RequestCatalogAsync(_demo.Project.Id, CancellationToken.None));
        var model = await _demo.ModelAsync();
        var catalog = new ModelCatalog(
            new ContractHeader(BuildContractTypes.ModelCatalog, RevitContractTypes.Version, Guid.NewGuid(), _demo.Project.Id.Value, _host.Clock.GetUtcNow()),
            Guid.NewGuid(),
            new RevitHost("2026", "26.0.4.409", "2026.0", "0.1.0"),
            new RevitModelIdentity(DemoScenario.ModelGuid, "Tower A - MEP", null, false, null, 3),
            [new CatalogLevel("Level 2", 4000), new CatalogLevel("Level 1", 0)],
            [new CatalogFamilyType("Mechanical Equipment", "M_AHU", "Large", "OneLevelBased")],
            [new CatalogDuctType("Radius Elbows / Tees", "Rectangular")],
            ["Supply Air", "Return Air"]);
        RevitExchangeFolder.WriteAtomically(_demo.FromRevit, RevitExchangeFolder.FileName(catalog.Header.ContractType, catalog.Header.PackageId), JsonSerializer.Serialize(catalog, ContractJson.Options));

        var outcome = await _demo.ReceiveAsync();

        Assert.True(Assert.Single(outcome.Lines).Contains("catalog of 'Tower A - MEP'", StringComparison.Ordinal), outcome.Lines[0]);
        var view = await Run(s => s.GetCatalogAsync(model.Id, CancellationToken.None));
        Assert.Equal(["Level 1", "Level 2"], view!.Levels);
        Assert.Equal(["Return Air", "Supply Air"], view.DuctSystemTypes);
    }

    [Fact]
    public async Task Design_FromLinkedRooms_MakesOnePlanPerLevel_SentWithTheLevelElevation()
    {
        await Run(s => s.RequestCatalogAsync(_demo.Project.Id, CancellationToken.None));
        var model = await _demo.ModelAsync();
        static CatalogRoom Room(string number, string name, string level, double elevation, double x) =>
            new("Arch.rvt", number, number, name, level, elevation, 120, 3500, 2700, [new(x, 0), new(x + 12000, 0), new(x + 12000, 10000), new(x, 10000)]);
        var catalog = new ModelCatalog(
            new ContractHeader(BuildContractTypes.ModelCatalog, RevitContractTypes.Version, Guid.NewGuid(), _demo.Project.Id.Value, _host.Clock.GetUtcNow()),
            Guid.NewGuid(),
            new RevitHost("2026", "26.0.4.409", "2026.0", "0.1.0"),
            new RevitModelIdentity(DemoScenario.ModelGuid, "Tower A - MEP", null, false, null, 3),
            [new CatalogLevel("Level 1", 0)],
            [
                new CatalogFamilyType("Mechanical Equipment", "M_Air Handling Unit - Split System - Vertical", "10", "OneLevelBased"),
                new CatalogFamilyType("Air Terminals", "M_Supply Diffuser", "600 x 600", "OneLevelBased"),
                new CatalogFamilyType("Air Terminals", "M_Return Diffuser", "600 x 600", "OneLevelBased"),
            ],
            [new CatalogDuctType("Radius Elbows / Tees", "Rectangular")],
            ["Supply Air", "Return Air"],
            [Room("101", "Office", "L1", 0, 0) with { Exposures = [new CatalogExposure(180, 42, 12.5)] }, Room("201", "Office", "L2", 4000, 0), Room("S1", "Stair", "L2", 4000, 20000)]);
        RevitExchangeFolder.WriteAtomically(_demo.FromRevit, RevitExchangeFolder.FileName(catalog.Header.ContractType, catalog.Header.PackageId), JsonSerializer.Serialize(catalog, ContractJson.Options));
        await _demo.ReceiveAsync();

        var outcome = await Run(s => s.DesignFromRoomsAsync(_demo.Project.Id, model.Id, CancellationToken.None));

        Assert.Equal(2, outcome.PlanIds.Count);
        Assert.Equal(3, outcome.Rooms.Count);
        var level2 = outcome.PlanIds[1];
        await Run(s => s.ApproveAsync(level2, CancellationToken.None));
        await Run(s => s.SendAsync(level2, CancellationToken.None));
        var json = await File.ReadAllTextAsync(Assert.Single(Directory.GetFiles(_demo.ToRevit, "revit-build-package-*.json")), TestContext.Current.CancellationToken);
        Assert.Empty(_host.Provider.GetRequiredService<IJsonSchemaValidator>().Validate(RevitContractSchemas.Get(BuildContractTypes.BuildPackage), json, 10));
        var package = JsonSerializer.Deserialize<BuildPackage>(json, ContractJson.Options)!;
        Assert.Equal(("L2", 4000d), (package.LevelName, package.LevelElevationMm));
        Assert.Contains(package.Items, i => i.Kind == BuildItemKind.Equipment && i.Mark == "AHU-L2-1"); // zoned by default: the level's rooms share a unit
        Assert.Contains(package.Items, i => i.Kind == BuildItemKind.Duct);
    }

    [Fact]
    public async Task CatalogRequest_CanAskRevitToLinkAModel_ButOnlyAnExistingRvt()
    {
        var path = Path.Combine(_host.Root, "inputs", "Arch.rvt");
        await File.WriteAllTextAsync(path, "x", TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<InputFileException>(() => Run(s => s.RequestCatalogAsync(_demo.Project.Id, [Path.Combine(_host.Root, "missing.rvt")], CancellationToken.None)));
        await Run(s => s.RequestCatalogAsync(_demo.Project.Id, [path], CancellationToken.None));

        var json = await File.ReadAllTextAsync(Assert.Single(Directory.GetFiles(_demo.ToRevit, "revit-catalog-request-*.json")), TestContext.Current.CancellationToken);
        Assert.Empty(_host.Provider.GetRequiredService<IJsonSchemaValidator>().Validate(RevitContractSchemas.Get(BuildContractTypes.CatalogRequest), json, 10));
        Assert.Equal([path], JsonSerializer.Deserialize<CatalogRequest>(json, ContractJson.Options)!.LinkModelPaths);
    }

    [Fact]
    public async Task DesignBasis_StartsFromTheDefault_IsSavedInRevisions_AndRefusesBadValues()
    {
        var start = await Run(s => s.GetDesignBasisAsync(_demo.Project.Id, CancellationToken.None));
        Assert.Equal(0, start.Revision);
        Assert.Contains(start.Document.Standards, x => x.Reference.Contains("62.1", StringComparison.Ordinal));
        Assert.Null(start.Document.Climate.CoolingDryBulbC);

        var basis = start.Document with
        {
            Climate = start.Document.Climate with { Location = "Test site", LatitudeDeg = 25.3, CoolingDryBulbC = 45, CoolingCoincidentWetBulbC = 24, DailyRangeK = 10 },
            Ducts = start.Document.Ducts with { FrictionPaPerM = 1.0 },
        };
        var first = await Run(s => s.SaveDesignBasisAsync(_demo.Project.Id, basis, CancellationToken.None));
        Assert.Contains("revision 1", first, StringComparison.Ordinal);
        Assert.Contains("U-values", first, StringComparison.Ordinal);
        await Run(s => s.SaveDesignBasisAsync(_demo.Project.Id, basis, CancellationToken.None));

        var saved = await Run(s => s.GetDesignBasisAsync(_demo.Project.Id, CancellationToken.None));
        Assert.Equal(2, saved.Revision);
        Assert.Equal(45, saved.Document.Climate.CoolingDryBulbC);
        Assert.Equal(1.0, saved.Document.Ducts.FrictionPaPerM);
        Assert.Equal(basis.SpaceTypes.Count, saved.Document.SpaceTypes.Count);
        Assert.Equal(basis.SpaceTypes[6].EquipmentWM2, saved.Document.SpaceTypes[6].EquipmentWM2);

        var wrong = basis with { Climate = basis.Climate with { CoolingCoincidentWetBulbC = 50 }, Ducts = basis.Ducts with { FrictionPaPerM = 9 } };
        var error = await Assert.ThrowsAsync<DomainException>(() => Run(s => s.SaveDesignBasisAsync(_demo.Project.Id, wrong, CancellationToken.None)));
        Assert.Contains("friction", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, (await Run(s => s.GetDesignBasisAsync(_demo.Project.Id, CancellationToken.None))).Revision);
    }

    [Fact]
    public async Task NotADrawing_IsRefused_AsAnInputFile()
    {
        var path = Path.Combine(_host.Root, "inputs", "plan.pdf");
        await File.WriteAllTextAsync(path, "x", TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<InputFileException>(() => Run(s => s.ReadDrawingAsync(path, CancellationToken.None)));
    }
}
