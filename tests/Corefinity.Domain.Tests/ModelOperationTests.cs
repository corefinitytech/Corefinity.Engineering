using Corefinity.Domain.Common;
using Corefinity.Domain.EngineeringEntities;
using Corefinity.Domain.Operations;

namespace Corefinity.Domain.Tests;

public class ModelOperationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);

    private static OperationProposal Proposal(string? previous = null, string next = "5500 L/s") =>
        new(ProjectId.New(), RevitModelId.New(), ModelSnapshotId.New(), ModelReferenceId.New(), EngineeringEntityId.New(), "AHU-01", "uid-1", 1001, "AHU-01",
            AttributeKey.Create("airflow"), "CF_Airflow", previous, next, InterpretationId.New(), "Spec P5");

    private static ModelOperation Approved()
    {
        var operation = ModelOperation.Propose(Proposal(), "engineer", Now);
        operation.Approve("engineer", null, Now.AddMinutes(1));
        return operation;
    }

    [Fact]
    public void Proposal_IsValidated_AndFingerprinted()
    {
        var operation = ModelOperation.Propose(Proposal(), "engineer", Now);

        Assert.Equal(OperationStatus.Validated, operation.Status);
        Assert.Equal(64, operation.Fingerprint.Length);
        Assert.True(operation.IsOpen);
    }

    [Fact]
    public void NoChange_IsNotAnOperation() =>
        Assert.Throws<DomainException>(() => ModelOperation.Propose(Proposal(previous: "5500 L/s"), "engineer", Now));

    [Fact]
    public void Approval_RecordsWhoAndExactlyWhat()
    {
        var operation = Approved();

        Assert.Equal((OperationStatus.Approved, "engineer", operation.Fingerprint), (operation.Status, operation.ApprovedBy, operation.ApprovedFingerprint));
    }

    [Fact]
    public void OnlyApproved_CanBeSent_AndOnlyExecuting_GetsResults()
    {
        var operation = ModelOperation.Propose(Proposal(), "engineer", Now);

        Assert.Throws<DomainException>(() => operation.MarkExecuting(Guid.NewGuid(), Now));
        Assert.Throws<DomainException>(() => operation.RecordResult(OperationResultKind.Completed, null, "5500 L/s", "ok", Now));
    }

    [Fact]
    public void CompletedWithMatchingReadBack_IsReconciledAndCompleted()
    {
        var operation = Approved();
        operation.MarkExecuting(Guid.NewGuid(), Now.AddMinutes(2));

        operation.RecordResult(OperationResultKind.Completed, null, "5500 L/s", "Applied.", Now.AddMinutes(3));

        Assert.Equal(OperationStatus.Completed, operation.Status);
        Assert.NotNull(operation.ReconciledAtUtc);
        Assert.False(operation.IsOpen);
    }

    [Theory]
    [InlineData(OperationResultKind.Completed, "5000", OperationStatus.PartiallyCompleted)]
    [InlineData(OperationResultKind.Stale, null, OperationStatus.Stale)]
    [InlineData(OperationResultKind.Blocked, null, OperationStatus.Blocked)]
    [InlineData(OperationResultKind.NotAttempted, null, OperationStatus.RequiresReview)]
    [InlineData(OperationResultKind.Failed, null, OperationStatus.Failed)]
    public void OtherResults_NeverCountAsSuccess(OperationResultKind result, string? after, OperationStatus expected)
    {
        var operation = Approved();
        operation.MarkExecuting(Guid.NewGuid(), Now.AddMinutes(2));

        operation.RecordResult(result, null, after, "reported", Now.AddMinutes(3));

        Assert.Equal(expected, operation.Status);
        Assert.Null(operation.CompletedAtUtc);
    }

    [Fact]
    public void SentOperation_CannotBeRejected()
    {
        var operation = Approved();
        operation.MarkExecuting(Guid.NewGuid(), Now.AddMinutes(2));

        Assert.Throws<DomainException>(() => operation.Reject("engineer", null, Now.AddMinutes(3)));
    }

    [Fact]
    public void MarkParameter_CannotBeMapped() =>
        Assert.Throws<DomainException>(() => ParameterMapping.Create(ProjectId.New(), AttributeKey.Create("tag"), "mark", "engineer", Now));

    [Fact]
    public void ExecutionRecord_RejectsDuplicateItems()
    {
        var id = ModelOperationId.New();
        Assert.Throws<DomainException>(() => ExecutionRecord.Record(ProjectId.New(), RevitModelId.New(), Guid.NewGuid(), Guid.NewGuid(), ExecutionOutcome.Completed, "ok",
            "Revit 2026", new string('c', 64), 4, Now, Now, "engineer",
            [new ExecutionItem(id, OperationResultKind.Completed, null, "a", "ok"), new ExecutionItem(id, OperationResultKind.Completed, null, "a", "ok")]));
    }
}
