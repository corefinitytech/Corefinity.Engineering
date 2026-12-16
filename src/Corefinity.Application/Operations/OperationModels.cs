using Corefinity.Domain.Common;
using Corefinity.Domain.Operations;

namespace Corefinity.Application.Operations;

public sealed record ParameterMappingView(ParameterMappingId Id, string AttributeKey, string ParameterName, string CreatedBy, DateTimeOffset CreatedAtUtc);

/// <summary>Everything the approver must see (§15 step 9): target element, previous value, new value, supporting source.</summary>
public sealed record OperationView(
    ModelOperationId Id,
    OperationStatus Status,
    string EntityTag,
    string ModelTitle,
    string ElementUniqueId,
    long ElementId,
    string? ElementMark,
    string AttributeKey,
    string ParameterName,
    string? ExpectedPreviousValue,
    string NewValue,
    string SupportingSources,
    string CreatedBy,
    DateTimeOffset CreatedAtUtc,
    string? ApprovedBy,
    DateTimeOffset? ApprovedAtUtc,
    string? ReviewComment,
    DateTimeOffset? SentAtUtc,
    string? ObservedBefore,
    string? ObservedAfter,
    DateTimeOffset? CompletedAtUtc,
    string? Message)
{
    public string Target => $"{ModelTitle}: element {ElementId} (Mark '{ElementMark}'), parameter '{ParameterName}'";

    public string Change => $"'{ExpectedPreviousValue ?? string.Empty}' → '{NewValue}'";

    public bool CanApprove => Status == OperationStatus.Validated;

    public bool CanReject => Status is OperationStatus.Proposed or OperationStatus.Validated or OperationStatus.Approved;

    public bool CanSetAside => Status == OperationStatus.Executing;
}

public sealed record ExecutionRecordView(
    ExecutionRecordId Id,
    string ModelTitle,
    ExecutionOutcome Outcome,
    string Message,
    DateTimeOffset ExecutedAtUtc,
    DateTimeOffset ReceivedAtUtc,
    string HostVersion,
    int OperationCount);

public sealed record PlanOutcome(int Proposed, IReadOnlyList<string> Lines)
{
    public string Summary => Proposed == 0
        ? "No changes to propose." + (Lines.Count > 0 ? Environment.NewLine + string.Join(Environment.NewLine, Lines) : string.Empty)
        : $"{Proposed} operation(s) proposed and validated. Review and approve each one." + Environment.NewLine + string.Join(Environment.NewLine, Lines);
}
