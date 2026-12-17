using System.Text.Json;

using Corefinity.Application.Common.Abstractions;
using Corefinity.Application.Integrations;
using Corefinity.Contracts.Common;
using Corefinity.Contracts.Revit;
using Corefinity.Domain.Common;
using Corefinity.Domain.Models;

using Microsoft.Extensions.DependencyInjection;

namespace Corefinity.Infrastructure.Tests.Workflows;

/// <summary>§15 step 7 on the desktop side: identify the model, read its elements, map them to entities.</summary>
public sealed class RevitModelWorkflowTests : IAsyncLifetime
{
    private TestHost _host = null!;
    private DemoScenario _demo = null!;

    public async ValueTask InitializeAsync()
    {
        _host = await TestHost.StartAsync();
        _demo = await DemoScenario.CreateAsync(_host);
    }

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task SnapshotRequest_IsWrittenForTheAddin_AndMatchesItsSchema()
    {
        var path = await _host.RunAsync<IRevitIntegrationService, string>(s => s.RequestSnapshotAsync(_demo.Project.Id, ["OST_MechanicalEquipment", "OST_DuctTerminal"], CancellationToken.None));

        Assert.Equal(_demo.ToRevit, Path.GetDirectoryName(path));
        var json = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        var validator = _host.Provider.GetRequiredService<IJsonSchemaValidator>();
        Assert.Empty(validator.Validate(RevitContractSchemas.Get(RevitContractTypes.SnapshotRequest), json, 10));
        var request = JsonSerializer.Deserialize<SnapshotRequest>(json, ContractJson.Options)!;
        Assert.Equal(_demo.Project.Id.Value, request.Header.ProjectId);
        Assert.DoesNotContain(Directory.GetFiles(_demo.ToRevit), f => f.EndsWith(RevitExchangeFolder.TemporarySuffix, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("MechanicalEquipment")]
    [InlineData("OST_Bad Name")]
    public async Task InvalidCategory_IsRefused(string category)
    {
        await Assert.ThrowsAsync<DomainException>(() =>
            _host.RunAsync<IRevitIntegrationService, string>(s => s.RequestSnapshotAsync(_demo.Project.Id, [category], CancellationToken.None)));
    }

    [Fact]
    public async Task Snapshot_RegistersTheModel_WithItsIdentity_AndListsElements()
    {
        _demo.WriteStandardSnapshot();

        var outcome = await _demo.ReceiveAsync();

        Assert.Contains("new model registered", Assert.Single(outcome.Lines), StringComparison.Ordinal);
        var model = await _demo.ModelAsync();
        Assert.Equal((DemoScenario.ModelGuid, "Tower A - MEP", 3), (model.DocumentCreationGuid, model.Title, model.LatestNumberOfSaves));
        var elements = await _demo.ElementsAsync();
        Assert.Equal(["AHU-01", "ahu-02", null], elements.Select(e => e.Mark));
        Assert.Equal(["CF_Airflow"], elements[0].WritableTextParameters);
        Assert.Equal(["AHU-01", "AHU-02"], elements.Where(e => e.CanLinkSuggested).Select(e => e.SuggestedTag));
        Assert.Empty(Directory.GetFiles(_demo.FromRevit, "*.json"));
        Assert.Single(Directory.GetFiles(Path.Combine(_demo.FromRevit, "imported")));
    }

    [Fact]
    public async Task SecondSnapshot_OfTheSameModel_UpdatesIt_InsteadOfRegisteringAnother()
    {
        _demo.WriteStandardSnapshot();
        await _demo.ReceiveAsync();

        _demo.WriteSnapshot(numberOfSaves: 4, title: "Tower A - MEP (renamed)", elements: DemoScenario.Element("uid-ahu-01", 1001, "AHU-01"));
        await _demo.ReceiveAsync();

        var model = await _demo.ModelAsync();
        Assert.Equal(("Tower A - MEP (renamed)", 4), (model.Title, model.LatestNumberOfSaves));
        Assert.Single(await _demo.ElementsAsync());
    }

    [Fact]
    public async Task LinkSuggested_LinksMarkEqualsTag_AndAudits()
    {
        _demo.WriteStandardSnapshot();
        await _demo.ReceiveAsync();

        var line = await _demo.LinkSuggestedAsync();

        Assert.Contains("Linked 2 element(s)", line, StringComparison.Ordinal);
        var references = await _host.RunAsync<IRevitIntegrationService, IReadOnlyList<ModelReferenceView>>(s => s.ListReferencesAsync(_demo.Project.Id, CancellationToken.None));
        Assert.Equal([("AHU-01", "uid-ahu-01"), ("AHU-02", "uid-ahu-02")], references.Select(r => (r.EntityTag, r.ElementUniqueId)));
        Assert.All(references, r => Assert.Equal(ModelMatchMethod.MarkEqualsTag, r.MatchMethod));
        Assert.Equal("No unambiguous Mark = tag matches to link.", await _demo.LinkSuggestedAsync());
    }

    [Fact]
    public async Task ManualLink_ToElementWithoutMark_AndDuplicateLinksAreRefused()
    {
        _demo.WriteStandardSnapshot();
        await _demo.ReceiveAsync();
        var model = await _demo.ModelAsync();

        var line = await _host.RunAsync<IRevitIntegrationService, string>(s => s.LinkAsync(model.Id, "uid-fcu", "AHU-01", CancellationToken.None));

        Assert.Contains("Linked AHU-01", line, StringComparison.Ordinal);
        await Assert.ThrowsAsync<DomainException>(() => _host.RunAsync<IRevitIntegrationService, string>(s => s.LinkAsync(model.Id, "uid-ahu-01", "AHU-01", CancellationToken.None)));
        await Assert.ThrowsAsync<DomainException>(() => _host.RunAsync<IRevitIntegrationService, string>(s => s.LinkAsync(model.Id, "uid-fcu", "AHU-02", CancellationToken.None)));
        await Assert.ThrowsAsync<DomainException>(() => _host.RunAsync<IRevitIntegrationService, string>(s => s.LinkAsync(model.Id, "uid-ahu-02", "FCU-03", CancellationToken.None)));
    }

    [Fact]
    public async Task LinkedElementMissingFromANewSnapshot_IsMarkedMissing()
    {
        _demo.WriteStandardSnapshot();
        await _demo.ReceiveAsync();
        await _demo.LinkSuggestedAsync();

        _demo.WriteSnapshot(elements: DemoScenario.Element("uid-ahu-02", 1002, "AHU-02"));
        var outcome = await _demo.ReceiveAsync();

        Assert.Contains("1 linked element(s) are missing", Assert.Single(outcome.Lines), StringComparison.Ordinal);
        var references = await _host.RunAsync<IRevitIntegrationService, IReadOnlyList<ModelReferenceView>>(s => s.ListReferencesAsync(_demo.Project.Id, CancellationToken.None));
        Assert.Equal(ModelReferenceStatus.Missing, references.Single(r => r.EntityTag == "AHU-01").Status);
    }

    [Fact]
    public async Task Unlink_KeepsHistory_AndFreesTheElement()
    {
        _demo.WriteStandardSnapshot();
        await _demo.ReceiveAsync();
        await _demo.LinkSuggestedAsync();
        var reference = (await _host.RunAsync<IRevitIntegrationService, IReadOnlyList<ModelReferenceView>>(s => s.ListReferencesAsync(_demo.Project.Id, CancellationToken.None)))[0];

        await _host.RunAsync<IRevitIntegrationService, string>(s => s.UnlinkAsync(reference.Id, CancellationToken.None));

        Assert.True((await _demo.ElementsAsync()).Single(e => e.UniqueId == reference.ElementUniqueId).CanLinkSuggested);
        Assert.Equal("Linked 1 element(s) whose Mark equals an entity tag: AHU-01.", await _demo.LinkSuggestedAsync());
    }

    [Fact]
    public async Task ResponsesForAnotherProject_AreLeftInPlace()
    {
        var path = _demo.WriteSnapshot(projectId: Guid.NewGuid(), elements: DemoScenario.Element("u", 1, "X"));

        var outcome = await _demo.ReceiveAsync();

        Assert.Empty(outcome.Lines);
        Assert.True(File.Exists(path));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"header\":{\"contractType\":\"corefinity.revit-model-snapshot\"}}")]
    public async Task UnreadableResponses_AreSetAside(string content)
    {
        Directory.CreateDirectory(_demo.FromRevit);
        await File.WriteAllTextAsync(Path.Combine(_demo.FromRevit, "bad.json"), content, TestContext.Current.CancellationToken);

        var outcome = await _demo.ReceiveAsync();

        Assert.Contains("rejected", Assert.Single(outcome.Lines), StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(_demo.FromRevit, "rejected", "bad.json")));
    }

    [Fact]
    public async Task SnapshotViolatingTheSchema_IsRejected_AndAudited()
    {
        var path = _demo.WriteStandardSnapshot();
        var json = (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).Replace("\"mark\": \"AHU-01\"", "\"mark\": 42", StringComparison.Ordinal);
        await File.WriteAllTextAsync(path, json, TestContext.Current.CancellationToken);

        var outcome = await _demo.ReceiveAsync();

        Assert.Contains("rejected", Assert.Single(outcome.Lines), StringComparison.Ordinal);
        Assert.Empty(await _host.RunAsync<IRevitIntegrationService, IReadOnlyList<RevitModelView>>(s => s.ListModelsAsync(_demo.Project.Id, CancellationToken.None)));
    }

    [Fact]
    public async Task ShowInRevit_FindsTheElementByMark_AndWritesARequestMatchingItsSchema()
    {
        _demo.WriteStandardSnapshot();
        await _demo.ReceiveAsync();

        var message = await _host.RunAsync<IRevitIntegrationService, string>(s => s.ShowInRevitAsync(_demo.Project.Id, "AHU-02", "AHU-02 airflow", CancellationToken.None));

        Assert.Contains("Asked Revit to select", message, StringComparison.Ordinal);
        var file = Assert.Single(Directory.GetFiles(_demo.ToRevit, "revit-show-elements-request-*.json"));
        var json = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);
        var validator = _host.Provider.GetRequiredService<IJsonSchemaValidator>();
        Assert.Empty(validator.Validate(RevitContractSchemas.Get(RevitContractTypes.ShowElementsRequest), json, 10));
        var request = JsonSerializer.Deserialize<ShowElementsRequest>(json, ContractJson.Options)!;
        Assert.Equal(["uid-ahu-02"], request.ElementUniqueIds);
        Assert.Equal(DemoScenario.ModelGuid, request.TargetModel.DocumentCreationGuid);
    }

    [Fact]
    public async Task ShowInRevit_WithoutAMatchingElement_SendsNothing()
    {
        _demo.WriteStandardSnapshot();
        await _demo.ReceiveAsync();

        var message = await _host.RunAsync<IRevitIntegrationService, string>(s => s.ShowInRevitAsync(_demo.Project.Id, "FCU-99", "FCU-99", CancellationToken.None));

        Assert.Contains("no element in the latest snapshot", message, StringComparison.Ordinal);
        Assert.Empty(Directory.Exists(_demo.ToRevit) ? Directory.GetFiles(_demo.ToRevit, "revit-show-elements-request-*.json") : []);
    }
}
