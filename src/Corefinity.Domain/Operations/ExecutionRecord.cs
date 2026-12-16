using Corefinity.Domain.Common;

namespace Corefinity.Domain.Operations;

public enum ExecutionOutcome
{
    Completed = 1,
    Rejected = 2,
    Failed = 3,
    PartiallyCompleted = 4,
}

/// <summary>
/// What Revit reported for one operation package (master specification §8 "ExecutionRecord"). Immutable: it is the
/// record of what actually happened, including the values read back from the model.
/// </summary>
public sealed class ExecutionRecord : Entity<ExecutionRecordId>
{
    public const int MessageMaxLength = 8000;

    private readonly List<ExecutionItem> _items = [];

    private ExecutionRecord(ExecutionRecordId id)
        : base(id)
    {
        Message = null!;
        HostVersion = null!;
        ContentHash = null!;
        ReceivedBy = null!;
    }

    public ProjectId ProjectId { get; private set; }

    public RevitModelId RevitModelId { get; private set; }

    public Guid OperationPackageId { get; private set; }

    public Guid ResultPackageId { get; private set; }

    public ExecutionOutcome Outcome { get; private set; }

    public string Message { get; private set; }

    public string HostVersion { get; private set; }

    public string ContentHash { get; private set; }

    /// <summary>The model's save count as Revit reported it after execution, when the model was open.</summary>
    public int? ObservedNumberOfSaves { get; private set; }

    public DateTimeOffset ExecutedAtUtc { get; private set; }

    public DateTimeOffset ReceivedAtUtc { get; private set; }

    public string ReceivedBy { get; private set; }

    public IReadOnlyList<ExecutionItem> Items => _items;

    public static ExecutionRecord Record(
        ProjectId projectId,
        RevitModelId modelId,
        Guid operationPackageId,
        Guid resultPackageId,
        ExecutionOutcome outcome,
        string message,
        string hostVersion,
        string contentHash,
        int? observedNumberOfSaves,
        DateTimeOffset executedAtUtc,
        DateTimeOffset receivedAtUtc,
        string receivedBy,
        IEnumerable<ExecutionItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (operationPackageId == Guid.Empty || resultPackageId == Guid.Empty)
        {
            throw new DomainException("Package ids are required.");
        }

        var record = new ExecutionRecord(ExecutionRecordId.New())
        {
            ProjectId = projectId,
            RevitModelId = modelId,
            OperationPackageId = operationPackageId,
            ResultPackageId = resultPackageId,
            Outcome = Guard.Defined(outcome, "Outcome"),
            Message = Guard.RequiredText(message, "Message", MessageMaxLength),
            HostVersion = Guard.RequiredText(hostVersion, "Revit version", 200),
            ContentHash = Guard.RequiredText(contentHash, "Content hash", 64),
            ObservedNumberOfSaves = observedNumberOfSaves,
            ExecutedAtUtc = Guard.Utc(executedAtUtc, "Execution time"),
            ReceivedAtUtc = Guard.Utc(receivedAtUtc, "Receive time"),
            ReceivedBy = Guard.RequiredText(receivedBy, "Received by", 200),
        };
        record._items.AddRange(items);
        if (record._items.Select(i => i.OperationId).Distinct().Count() != record._items.Count)
        {
            throw new DomainException("An operation appears twice in the result.");
        }

        return record;
    }
}

public sealed record ExecutionItem(ModelOperationId OperationId, OperationResultKind Result, string? ValueBefore, string? ValueAfter, string Message);
