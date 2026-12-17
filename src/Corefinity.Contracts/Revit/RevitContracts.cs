using Corefinity.Contracts.Common;

namespace Corefinity.Contracts.Revit;

/// <summary>Contract types exchanged between the desktop application and the Revit add-in (master specification §11).</summary>
public static class RevitContractTypes
{
    /// <summary>Desktop → Revit: please export a snapshot of the open model.</summary>
    public const string SnapshotRequest = "corefinity.revit-snapshot-request";

    /// <summary>Revit → desktop: the model's identity and the elements of the requested categories.</summary>
    public const string ModelSnapshot = "corefinity.revit-model-snapshot";

    /// <summary>Desktop → Revit: engineer-approved parameter changes.</summary>
    public const string OperationPackage = "corefinity.revit-operation-package";

    /// <summary>Revit → desktop: what happened to each operation, with the values read back from the model.</summary>
    public const string ExecutionResult = "corefinity.revit-execution-result";

    /// <summary>Desktop → Revit: select these elements in the active view and zoom to them. Changes nothing.</summary>
    public const string ShowElementsRequest = "corefinity.revit-show-elements-request";

    public static ContractSchemaVersion Version { get; } = new(1, 0);
}

/// <summary>
/// Identifies a Revit model document. <see cref="DocumentCreationGuid"/> (Document.CreationGUID) identifies the
/// model across sessions and file moves; title and path help a person recognise it. The version fields
/// (BasicFileInfo/DocumentVersion) fingerprint the saved state at the time of reading.
/// </summary>
public sealed record RevitModelIdentity(
    Guid DocumentCreationGuid,
    string Title,
    string? PathName,
    bool IsWorkshared,
    Guid? VersionGuid,
    int? NumberOfSaves);

/// <summary>The Revit build that produced a package, for diagnosis.</summary>
public sealed record RevitHost(string VersionNumber, string VersionBuild, string? SubVersionNumber, string AddinVersion);

public sealed record SnapshotRequest(ContractHeader Header, IReadOnlyList<string> Categories);

/// <summary>
/// Select and zoom to elements of one model (the Review Changes page's Mark button). Read-only: the add-in changes no
/// element; it acts only if the target model is the active document. <see cref="Label"/> is what the person marked.
/// </summary>
public sealed record ShowElementsRequest(ContractHeader Header, RevitModelIdentity TargetModel, string Label, IReadOnlyList<string> ElementUniqueIds);

public sealed record ModelSnapshot(
    ContractHeader Header,
    Guid RequestId,
    RevitHost Host,
    RevitModelIdentity Model,
    IReadOnlyList<string> Categories,
    IReadOnlyList<ModelElement> Elements);

/// <summary>
/// One model element. <see cref="UniqueId"/> is unique only within its document (never treat it as global).
/// <see cref="ElementId"/> may change between sessions in workshared models; it is informational.
/// </summary>
public sealed record ModelElement(
    string UniqueId,
    long ElementId,
    string Category,
    string? FamilyName,
    string? TypeName,
    string? Mark,
    IReadOnlyList<ElementParameter> Parameters);

/// <summary>Mirrors Revit's StorageType. Names say what a person reads, not the CLR type.</summary>
public enum ParameterStorage
{
    None = 0,
    Text = 1,
    WholeNumber = 2,
    Number = 3,
    ElementReference = 4,
}

/// <summary>
/// An instance parameter as Revit shows it. <see cref="Value"/> is the string value for text parameters and the
/// display string (with units) for others; it is for reading, not for unit-converted comparison.
/// </summary>
public sealed record ElementParameter(string Name, ParameterStorage Storage, string? Value, bool IsReadOnly, bool IsShared, bool IsBuiltIn);

/// <summary>
/// Approved changes for one model. All operations are checked first; if any precondition fails, nothing is changed
/// (the add-in applies the package in one transaction or not at all).
/// </summary>
public sealed record OperationPackage(
    ContractHeader Header,
    RevitModelIdentity TargetModel,
    IReadOnlyList<ParameterOperation> Operations);

/// <summary>Set a text parameter of one element, only if it still holds <see cref="ExpectedValue"/> (null means empty).</summary>
public sealed record ParameterOperation(
    Guid OperationId,
    string ElementUniqueId,
    string? ExpectedMark,
    string ParameterName,
    string? ExpectedValue,
    string NewValue);

public enum PackageOutcome
{
    /// <summary>Every operation was applied and read back with the new value.</summary>
    Completed = 1,

    /// <summary>A precondition failed; nothing was changed.</summary>
    Rejected = 2,

    /// <summary>The transaction did not commit, or an error stopped execution; nothing was changed.</summary>
    Failed = 3,

    /// <summary>The transaction committed but at least one value read back differs from what was requested.</summary>
    PartiallyCompleted = 4,
}

public enum OperationOutcome
{
    /// <summary>Applied and read back with the requested value.</summary>
    Completed = 1,

    /// <summary>The element's current value no longer matches the expected previous value.</summary>
    Stale = 2,

    /// <summary>Target missing, wrong identity, parameter missing, read-only, not text, or not permitted.</summary>
    Blocked = 3,

    /// <summary>Preconditions passed but another operation in the package blocked the whole package.</summary>
    NotAttempted = 4,

    /// <summary>Attempted, but the transaction failed or the read-back value differs.</summary>
    Failed = 5,
}

public sealed record ExecutionResult(
    ContractHeader Header,
    Guid OperationPackageId,
    RevitHost Host,
    RevitModelIdentity? Model,
    PackageOutcome Outcome,
    string Message,
    IReadOnlyList<OperationResult> Operations);

public sealed record OperationResult(
    Guid OperationId,
    OperationOutcome Outcome,
    string? ValueBefore,
    string? ValueAfter,
    string Message);
