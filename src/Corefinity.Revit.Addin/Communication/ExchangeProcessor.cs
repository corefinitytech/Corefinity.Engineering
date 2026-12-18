using System.Text.Json;

using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

using Corefinity.Contracts.Common;
using Corefinity.Contracts.Revit;
using Corefinity.Revit.Addin.Building;
using Corefinity.Revit.Addin.Logging;
using Corefinity.Revit.Addin.ModelReading;
using Corefinity.Revit.Addin.Operations;

namespace Corefinity.Revit.Addin.Communication;

/// <summary>
/// Handles the request files the desktop application placed in the exchange folder, oldest first, and writes a
/// response for each. Runs on the Revit API thread only. Every request file is moved to <c>to-revit\processed</c>
/// after handling so it is never applied twice.
/// </summary>
internal sealed class ExchangeProcessor(string root)
{
    public const int MaxRequestBytes = 20 * 1024 * 1024;
    public const int MaxOperationsPerPackage = 500;
    public const int MaxBuildItems = 2000;

    public string Root { get; } = root;

    public string Inbox => Path.Combine(Root, RevitExchangeFolder.ToRevit);

    public string Outbox => Path.Combine(Root, RevitExchangeFolder.FromRevit);

    public string ProcessedFolder => Path.Combine(Inbox, RevitExchangeFolder.Processed);

    public IReadOnlyList<string> PendingFiles() =>
        Directory.Exists(Inbox)
            ? [.. new DirectoryInfo(Inbox).GetFiles("*.json").OrderBy(f => f.CreationTimeUtc).ThenBy(f => f.Name, StringComparer.Ordinal).Select(f => f.FullName)]
            : [];

    /// <summary>Returns a one-line summary per handled file.</summary>
    public IReadOnlyList<string> ProcessPending(UIApplication uiApplication)
    {
        ArgumentNullException.ThrowIfNull(uiApplication);
        var summaries = new List<string>();
        foreach (var file in PendingFiles())
        {
            string summary;
            try
            {
                summary = ProcessFile(uiApplication, file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or Autodesk.Revit.Exceptions.ApplicationException)
            {
                AddinLog.Error($"Could not process {Path.GetFileName(file)}.", ex);
                summary = $"{Path.GetFileName(file)}: failed ({ex.Message})";
            }

            summaries.Add(summary);
            MoveToProcessed(file);
        }

        return summaries;
    }

    private string ProcessFile(UIApplication uiApplication, string file)
    {
        var name = Path.GetFileName(file);
        if (new FileInfo(file).Length > MaxRequestBytes)
        {
            return $"{name}: ignored (larger than {MaxRequestBytes / (1024 * 1024)} MB)";
        }

        var json = File.ReadAllText(file);
        string contractType;
        using (var document = JsonDocument.Parse(json))
        {
            contractType = document.RootElement.GetProperty("header").GetProperty("contractType").GetString() ?? string.Empty;
        }

        return contractType switch
        {
            RevitContractTypes.SnapshotRequest => HandleSnapshotRequest(uiApplication, name, Read<SnapshotRequest>(json, contractType)),
            RevitContractTypes.OperationPackage => HandleOperationPackage(uiApplication, name, Read<OperationPackage>(json, contractType)),
            RevitContractTypes.ShowElementsRequest => HandleShowElements(uiApplication, name, Read<ShowElementsRequest>(json, contractType)),
            BuildContractTypes.CatalogRequest => HandleCatalogRequest(uiApplication, name, Read<CatalogRequest>(json, contractType)),
            BuildContractTypes.BuildPackage => HandleBuildPackage(uiApplication, name, Read<BuildPackage>(json, contractType)),
            _ => $"{name}: ignored (unknown contract type '{contractType}')",
        };
    }

    private static T Read<T>(string json, string contractType)
        where T : class
    {
        var value = JsonSerializer.Deserialize<T>(json, ContractJson.Options) ?? throw new InvalidOperationException("The package is empty.");
        var header = value switch
        {
            SnapshotRequest request => request.Header,
            OperationPackage package => package.Header,
            ShowElementsRequest show => show.Header,
            CatalogRequest catalog => catalog.Header,
            BuildPackage build => build.Header,
            _ => null,
        };
        var validation = ContractHeaderValidator.Validate(header, contractType, RevitContractTypes.Version);
        if (!validation.IsValid)
        {
            throw new InvalidOperationException(string.Join(" ", validation.Errors.Select(e => e.Message)));
        }

        return value;
    }

    private string HandleSnapshotRequest(UIApplication uiApplication, string name, SnapshotRequest request)
    {
        var document = uiApplication.ActiveUIDocument?.Document;
        if (document is null || document.IsFamilyDocument)
        {
            throw new InvalidOperationException("No project model is active. Open the model, then run Corefinity > Process requests.");
        }

        var categories = new List<BuiltInCategory>();
        foreach (var category in request.Categories)
        {
            if (!Enum.TryParse<BuiltInCategory>(category, ignoreCase: false, out var parsed) || parsed == BuiltInCategory.INVALID)
            {
                throw new InvalidOperationException($"Unknown Revit category '{category}'.");
            }

            categories.Add(parsed);
        }

        var elements = SnapshotReader.Read(document, categories);
        var snapshot = new ModelSnapshot(
            new ContractHeader(RevitContractTypes.ModelSnapshot, RevitContractTypes.Version, Guid.NewGuid(), request.Header.ProjectId, DateTimeOffset.UtcNow),
            request.Header.PackageId,
            ModelIdentityReader.Host(uiApplication.Application),
            ModelIdentityReader.Read(document),
            request.Categories,
            elements);
        Write(snapshot.Header, JsonSerializer.Serialize(snapshot, ContractJson.Options));
        AddinLog.Info($"Snapshot of '{document.Title}' written: {elements.Count} element(s).");
        return $"{name}: snapshot of '{document.Title}' with {elements.Count} element(s)";
    }

    /// <summary>Selects and zooms to elements of the active model. Read-only: no transaction, nothing is changed.</summary>
    private static string HandleShowElements(UIApplication uiApplication, string name, ShowElementsRequest request)
    {
        var active = uiApplication.ActiveUIDocument;
        if (active?.Document is not { IsFamilyDocument: false } document || document.CreationGUID != request.TargetModel.DocumentCreationGuid)
        {
            return $"{name}: not shown ('{request.TargetModel.Title}' is not the active model)";
        }

        var ids = new List<ElementId>();
        foreach (var uniqueId in request.ElementUniqueIds.Take(100))
        {
            if (document.GetElement(uniqueId) is { } element)
            {
                ids.Add(element.Id);
            }
        }

        if (ids.Count == 0)
        {
            return $"{name}: none of the elements for '{request.Label}' exist in '{document.Title}'";
        }

        active.Selection.SetElementIds(ids);
        active.ShowElements(ids);
        return $"{name}: selected and zoomed to {ids.Count} element(s) for '{request.Label}'";
    }

    private string HandleCatalogRequest(UIApplication uiApplication, string name, CatalogRequest request)
    {
        var document = uiApplication.ActiveUIDocument?.Document;
        if (document is null || document.IsFamilyDocument)
        {
            throw new InvalidOperationException("No project model is active. Open the model, then run Corefinity > Process requests.");
        }

        var linked = ModelLinker.Link(document, request.LinkModelPaths ?? []);
        var (levels, types, ducts, systems) = CatalogReader.Read(document);
        var rooms = RoomReader.Read(document);
        var beams = BeamReader.Read(document);
        var catalog = new ModelCatalog(
            new ContractHeader(BuildContractTypes.ModelCatalog, RevitContractTypes.Version, Guid.NewGuid(), request.Header.ProjectId, DateTimeOffset.UtcNow),
            request.Header.PackageId,
            ModelIdentityReader.Host(uiApplication.Application),
            ModelIdentityReader.Read(document),
            levels,
            types,
            ducts,
            systems,
            rooms,
            beams);
        Write(catalog.Header, JsonSerializer.Serialize(catalog, ContractJson.Options));
        var line = $"{name}: catalog of '{document.Title}': {levels.Count} level(s), {types.Count} family type(s), {ducts.Count} duct type(s), {systems.Count} duct system(s), {rooms.Count} room(s), {beams.Count} beam(s){(linked.Count > 0 ? $"; linked {string.Join(", ", linked)}" : string.Empty)}";
        AddinLog.Info(line);
        return line;
    }

    private string HandleBuildPackage(UIApplication uiApplication, string name, BuildPackage package)
    {
        (PackageOutcome Outcome, string Message, IReadOnlyList<BuildItemResult> Results) outcome;
        RevitModelIdentity? observedModel = null;
        var document = ModelIdentityReader.FindOpenModel(uiApplication.Application, package.TargetModel.DocumentCreationGuid);
        if (package.Items.Count is 0 or > MaxBuildItems || package.Items.Select(i => i.ItemId).Distinct().Count() != package.Items.Count)
        {
            outcome = (PackageOutcome.Rejected, $"A build package must hold 1 to {MaxBuildItems} items with distinct ids.",
                [.. package.Items.Select(i => new BuildItemResult(i.ItemId, false, null, "Invalid package."))]);
        }
        else if (document is null)
        {
            var message = $"The target model '{package.TargetModel.Title}' is not open in this Revit session; nothing was changed. Open it and send the plan again as a new plan.";
            outcome = (PackageOutcome.Rejected, message, [.. package.Items.Select(i => new BuildItemResult(i.ItemId, false, null, message))]);
        }
        else
        {
            try
            {
                outcome = BuildExecutor.Execute(document, package);
            }
            catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.ApplicationException or InvalidOperationException)
            {
                // The build runs in a transaction group; leaving it without assimilating rolls everything back.
                AddinLog.Error("Build stopped.", ex);
                var message = $"The build stopped and was rolled back; the model was not changed. {ex.Message}";
                outcome = (PackageOutcome.Failed, message, [.. package.Items.Select(i => new BuildItemResult(i.ItemId, false, null, message))]);
            }

            observedModel = ModelIdentityReader.Read(document);
        }

        var result = new BuildResult(
            new ContractHeader(BuildContractTypes.BuildResult, RevitContractTypes.Version, Guid.NewGuid(), package.Header.ProjectId, DateTimeOffset.UtcNow),
            package.Header.PackageId,
            ModelIdentityReader.Host(uiApplication.Application),
            observedModel,
            outcome.Outcome,
            outcome.Message,
            outcome.Results);
        Write(result.Header, JsonSerializer.Serialize(result, ContractJson.Options));
        AddinLog.Info($"Build package {package.Header.PackageId}: {outcome.Outcome}. {outcome.Message}");
        return $"{name}: {outcome.Outcome} ({outcome.Message})";
    }

    private string HandleOperationPackage(UIApplication uiApplication, string name, OperationPackage package)
    {
        (PackageOutcome Outcome, string Message, IReadOnlyList<OperationResult> Results) outcome;
        RevitModelIdentity? observedModel = null;
        var document = ModelIdentityReader.FindOpenModel(uiApplication.Application, package.TargetModel.DocumentCreationGuid);
        if (package.Operations.Count == 0 || package.Operations.Count > MaxOperationsPerPackage
            || package.Operations.Select(o => o.OperationId).Distinct().Count() != package.Operations.Count)
        {
            outcome = (PackageOutcome.Rejected, $"A package must hold 1 to {MaxOperationsPerPackage} operations with distinct ids.",
                [.. package.Operations.Select(o => new OperationResult(o.OperationId, OperationOutcome.Blocked, null, null, "Invalid package."))]);
        }
        else if (document is null)
        {
            var message = $"The target model '{package.TargetModel.Title}' is not open in this Revit session; nothing was changed. Open it and send the operations again.";
            outcome = (PackageOutcome.Rejected, message,
                [.. package.Operations.Select(o => new OperationResult(o.OperationId, OperationOutcome.Blocked, null, null, message))]);
        }
        else
        {
            outcome = OperationExecutor.Execute(document, package);
            observedModel = ModelIdentityReader.Read(document);
        }

        var result = new ExecutionResult(
            new ContractHeader(RevitContractTypes.ExecutionResult, RevitContractTypes.Version, Guid.NewGuid(), package.Header.ProjectId, DateTimeOffset.UtcNow),
            package.Header.PackageId,
            ModelIdentityReader.Host(uiApplication.Application),
            observedModel,
            outcome.Outcome,
            outcome.Message,
            outcome.Results);
        Write(result.Header, JsonSerializer.Serialize(result, ContractJson.Options));
        AddinLog.Info($"Operation package {package.Header.PackageId}: {outcome.Outcome}. {outcome.Message}");
        return $"{name}: {outcome.Outcome} ({outcome.Message})";
    }

    private void Write(ContractHeader header, string json) =>
        RevitExchangeFolder.WriteAtomically(Outbox, RevitExchangeFolder.FileName(header.ContractType, header.PackageId), json);

    private void MoveToProcessed(string file)
    {
        try
        {
            Directory.CreateDirectory(ProcessedFolder);
            File.Move(file, Path.Combine(ProcessedFolder, Path.GetFileName(file)), overwrite: true);
        }
        catch (IOException ex)
        {
            AddinLog.Error($"Could not move {Path.GetFileName(file)} to processed; it will be offered again.", ex);
        }
    }
}
