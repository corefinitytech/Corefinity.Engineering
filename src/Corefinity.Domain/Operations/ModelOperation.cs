using System.Security.Cryptography;
using System.Text;

using Corefinity.Domain.Common;
using Corefinity.Domain.EngineeringEntities;

namespace Corefinity.Domain.Operations;

/// <summary>Lifecycle of master specification §12.</summary>
public enum OperationStatus
{
    Proposed = 1,
    Validated = 2,
    Approved = 3,
    Executing = 4,
    Reconciled = 5,
    Completed = 6,
    Rejected = 7,
    Blocked = 8,
    Stale = 9,
    Failed = 10,
    PartiallyCompleted = 11,
    RequiresReview = 12,
}

/// <summary>What the add-in reported for one operation.</summary>
public enum OperationResultKind
{
    Completed = 1,
    Stale = 2,
    Blocked = 3,
    NotAttempted = 4,
    Failed = 5,
}

/// <summary>Everything an operation is planned from. The planner fills it; the operation validates it.</summary>
public sealed record OperationProposal(
    ProjectId ProjectId,
    RevitModelId RevitModelId,
    ModelSnapshotId PlannedFromSnapshotId,
    ModelReferenceId ModelReferenceId,
    EngineeringEntityId EngineeringEntityId,
    string EntityTag,
    string ElementUniqueId,
    long ElementId,
    string? ElementMark,
    AttributeKey AttributeKey,
    string ParameterName,
    string? ExpectedPreviousValue,
    string NewValue,
    InterpretationId? BasisInterpretationId,
    string SupportingSources);

/// <summary>
/// A proposed change to one parameter of one model element (master specification §8 "Operation", §12). Its content is
/// fixed when proposed; the approval records a fingerprint of exactly that content. Statuses only move forward.
/// </summary>
public sealed class ModelOperation : Entity<ModelOperationId>
{
    public const int ValueMaxLength = 1000;
    public const int TextMaxLength = 4000;
    public const int ByMaxLength = 200;

    private ModelOperation(ModelOperationId id)
        : base(id)
    {
        EntityTag = null!;
        ElementUniqueId = null!;
        AttributeKey = null!;
        ParameterName = null!;
        NewValue = null!;
        SupportingSources = null!;
        CreatedBy = null!;
        Fingerprint = null!;
    }

    public ProjectId ProjectId { get; private set; }

    public RevitModelId RevitModelId { get; private set; }

    public ModelSnapshotId PlannedFromSnapshotId { get; private set; }

    public ModelReferenceId ModelReferenceId { get; private set; }

    public EngineeringEntityId EngineeringEntityId { get; private set; }

    public string EntityTag { get; private set; }

    public string ElementUniqueId { get; private set; }

    public long ElementId { get; private set; }

    public string? ElementMark { get; private set; }

    public AttributeKey AttributeKey { get; private set; }

    public string ParameterName { get; private set; }

    /// <summary>The value the snapshot showed. Revit must still hold it, or the operation is stale. Null means empty.</summary>
    public string? ExpectedPreviousValue { get; private set; }

    public string NewValue { get; private set; }

    /// <summary>The accepted interpretation the new value comes from.</summary>
    public InterpretationId? BasisInterpretationId { get; private set; }

    /// <summary>Source locations behind the new value, as shown to the approver.</summary>
    public string SupportingSources { get; private set; }

    /// <summary>SHA-256 of the operation's content. An approval is for exactly this content.</summary>
    public string Fingerprint { get; private set; }

    public OperationStatus Status { get; private set; }

    public string CreatedBy { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? ValidatedAtUtc { get; private set; }

    public string? ApprovedBy { get; private set; }

    public DateTimeOffset? ApprovedAtUtc { get; private set; }

    public string? ApprovedFingerprint { get; private set; }

    public string? ReviewComment { get; private set; }

    public string? RejectedBy { get; private set; }

    public DateTimeOffset? RejectedAtUtc { get; private set; }

    public Guid? PackageId { get; private set; }

    public DateTimeOffset? SentAtUtc { get; private set; }

    public string? ObservedBefore { get; private set; }

    public string? ObservedAfter { get; private set; }

    public DateTimeOffset? ReconciledAtUtc { get; private set; }

    public DateTimeOffset? CompletedAtUtc { get; private set; }

    /// <summary>Latest validation or execution message.</summary>
    public string? Message { get; private set; }

    public bool IsOpen => Status is OperationStatus.Proposed or OperationStatus.Validated or OperationStatus.Approved or OperationStatus.Executing;

    /// <summary>Creates the operation and validates its content. Planning checks against model state are the planner's.</summary>
    public static ModelOperation Propose(OperationProposal proposal, string createdBy, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        var time = Guard.Utc(at, "Creation time");
        var operation = new ModelOperation(ModelOperationId.New())
        {
            ProjectId = proposal.ProjectId,
            RevitModelId = proposal.RevitModelId,
            PlannedFromSnapshotId = proposal.PlannedFromSnapshotId,
            ModelReferenceId = proposal.ModelReferenceId,
            EngineeringEntityId = proposal.EngineeringEntityId,
            EntityTag = Guard.RequiredText(proposal.EntityTag, "Entity tag", Corefinity.Domain.EngineeringEntities.EntityTag.MaxLength),
            ElementUniqueId = Guard.RequiredText(proposal.ElementUniqueId, "Element UniqueId", 100),
            ElementId = proposal.ElementId,
            ElementMark = Guard.OptionalText(proposal.ElementMark, "Element Mark", 256),
            AttributeKey = proposal.AttributeKey ?? throw new DomainException("Attribute key is required."),
            ParameterName = Guard.RequiredText(proposal.ParameterName, "Parameter name", ParameterMapping.ParameterNameMaxLength),
            ExpectedPreviousValue = string.IsNullOrEmpty(proposal.ExpectedPreviousValue) ? null : proposal.ExpectedPreviousValue,
            NewValue = Guard.RequiredText(proposal.NewValue, "New value", ValueMaxLength),
            BasisInterpretationId = proposal.BasisInterpretationId,
            SupportingSources = Guard.RequiredText(proposal.SupportingSources, "Supporting sources", TextMaxLength),
            CreatedBy = Guard.RequiredText(createdBy, "Created by", ByMaxLength),
            CreatedAtUtc = time,
            Status = OperationStatus.Proposed,
        };
        if (string.Equals(operation.ExpectedPreviousValue ?? string.Empty, operation.NewValue, StringComparison.Ordinal))
        {
            throw new DomainException("The new value equals the current value; there is nothing to change.");
        }

        operation.Fingerprint = operation.ComputeFingerprint();
        operation.Status = OperationStatus.Validated;
        operation.ValidatedAtUtc = time;
        operation.Message = "Validated against the latest snapshot.";
        return operation;
    }

    public void Approve(string approver, string? comment, DateTimeOffset at)
    {
        Require(OperationStatus.Validated, "approved");
        var time = NotBefore(at, CreatedAtUtc, "Approval");
        if (ComputeFingerprint() != Fingerprint)
        {
            throw new DomainException("The operation's content changed after it was proposed; it cannot be approved.");
        }

        ApprovedBy = Guard.RequiredText(approver, "Approver", ByMaxLength);
        ApprovedAtUtc = time;
        ApprovedFingerprint = Fingerprint;
        ReviewComment = Guard.OptionalText(comment, "Comment", TextMaxLength);
        Status = OperationStatus.Approved;
        Message = $"Approved by {ApprovedBy}.";
    }

    public void Reject(string reviewer, string? comment, DateTimeOffset at)
    {
        if (Status is not (OperationStatus.Proposed or OperationStatus.Validated or OperationStatus.Approved))
        {
            throw new DomainException($"An operation that is {Status} cannot be rejected.");
        }

        RejectedBy = Guard.RequiredText(reviewer, "Reviewer", ByMaxLength);
        RejectedAtUtc = NotBefore(at, CreatedAtUtc, "Rejection");
        ReviewComment = Guard.OptionalText(comment, "Comment", TextMaxLength) ?? ReviewComment;
        Status = OperationStatus.Rejected;
        Message = $"Rejected by {RejectedBy}.";
    }

    /// <summary>The desktop found the target changed before sending: nothing is sent.</summary>
    public void MarkStaleBeforeSending(string reason, DateTimeOffset at)
    {
        Require(OperationStatus.Approved, "marked stale");
        NotBefore(at, CreatedAtUtc, "Check");
        Status = OperationStatus.Stale;
        Message = Guard.RequiredText(reason, "Reason", TextMaxLength);
    }

    public void MarkExecuting(Guid packageId, DateTimeOffset at)
    {
        Require(OperationStatus.Approved, "sent");
        if (ApprovedFingerprint != ComputeFingerprint())
        {
            throw new DomainException("The operation differs from what was approved; it cannot be sent.");
        }

        if (packageId == Guid.Empty)
        {
            throw new DomainException("A package id is required.");
        }

        PackageId = packageId;
        SentAtUtc = NotBefore(at, ApprovedAtUtc!.Value, "Sending");
        Status = OperationStatus.Executing;
        Message = "Sent to Revit; waiting for the result.";
    }

    /// <summary>
    /// Applies the add-in's result. Success counts only when Revit read back exactly the new value; then the operation
    /// is reconciled with the model and completed.
    /// </summary>
    public void RecordResult(OperationResultKind result, string? valueBefore, string? valueAfter, string message, DateTimeOffset at)
    {
        Require(OperationStatus.Executing, "given a result");
        var time = NotBefore(at, SentAtUtc!.Value, "Result");
        ObservedBefore = Guard.OptionalText(valueBefore, "Value before", TextMaxLength);
        ObservedAfter = Guard.OptionalText(valueAfter, "Value after", TextMaxLength);
        Message = Guard.RequiredText(message, "Message", TextMaxLength);
        switch (Guard.Defined(result, "Result"))
        {
            case OperationResultKind.Completed when string.Equals(valueAfter, NewValue, StringComparison.Ordinal):
                Status = OperationStatus.Reconciled;
                ReconciledAtUtc = time;
                Status = OperationStatus.Completed;
                CompletedAtUtc = time;
                break;
            case OperationResultKind.Completed:
                Status = OperationStatus.PartiallyCompleted;
                Message = $"Revit reported success but read back '{valueAfter}' instead of '{NewValue}'.";
                break;
            case OperationResultKind.Stale:
                Status = OperationStatus.Stale;
                break;
            case OperationResultKind.Blocked:
                Status = OperationStatus.Blocked;
                break;
            case OperationResultKind.NotAttempted:
                Status = OperationStatus.RequiresReview;
                Message = $"Not attempted because another operation in the package failed. {Message}";
                break;
            default:
                Status = OperationStatus.Failed;
                break;
        }
    }

    /// <summary>No result arrived (for example Revit was closed). The engineer sets the operation aside for review.</summary>
    public void SetAsideWithoutResult(string reviewer, string reason, DateTimeOffset at)
    {
        Require(OperationStatus.Executing, "set aside");
        NotBefore(at, SentAtUtc!.Value, "Review");
        Status = OperationStatus.RequiresReview;
        Message = $"Set aside by {Guard.RequiredText(reviewer, "Reviewer", ByMaxLength)}: {Guard.RequiredText(reason, "Reason", 1000)} " +
            "Check the model before preparing it again.";
    }

    private string ComputeFingerprint()
    {
        var text = string.Join('\u001f', ProjectId, RevitModelId, PlannedFromSnapshotId, ModelReferenceId, ElementUniqueId, ElementMark ?? string.Empty,
            AttributeKey.Value, ParameterName, ExpectedPreviousValue ?? string.Empty, NewValue, BasisInterpretationId?.ToString() ?? string.Empty);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    private void Require(OperationStatus expected, string action)
    {
        if (Status != expected)
        {
            throw new DomainException($"An operation that is {Status} cannot be {action}.");
        }
    }

    private static DateTimeOffset NotBefore(DateTimeOffset at, DateTimeOffset earliest, string what)
    {
        var time = Guard.Utc(at, $"{what} time");
        return time < earliest ? throw new DomainException($"{what} time cannot be earlier than the previous step.") : time;
    }
}
