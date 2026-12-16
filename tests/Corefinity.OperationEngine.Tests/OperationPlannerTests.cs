using Corefinity.Domain.Common;
using Corefinity.Domain.EngineeringEntities;
using Corefinity.Domain.Models;
using Corefinity.Domain.Operations;
using Corefinity.OperationEngine.Planning;

using static Corefinity.OperationEngine.Tests.TestModels;

namespace Corefinity.OperationEngine.Tests;

public class OperationPlannerTests
{
    private static readonly ProjectId Project = ProjectId.New();

    private static EngineeringEntity Entity(string tag, decimal airflow)
    {
        var entity = EngineeringEntity.Create(Project, EntityTag.Create(tag), "Air Handling Unit", null, null, Now);
        entity.SetAttribute(AttributeKey.Create("airflow"), AttributeValue.FromNumber(airflow, "L/s"), Now);
        return entity;
    }

    private static (PlanningInput Input, ModelReference Reference, ModelSnapshot Snapshot) Setup(string? currentValue, string parameterName = "CF_Airflow", SnapshotParameter? parameter = null, IReadOnlyCollection<ModelOperation>? open = null)
    {
        var entity = Entity("AHU-01", 5500);
        var (model, snapshot) = Snapshot(Project, Element("uid-1", "AHU-01", parameter ?? Text("CF_Airflow", currentValue)));
        var reference = ModelReference.Link(Project, entity.Id, snapshot, snapshot.Elements[0], ModelMatchMethod.MarkEqualsTag, "engineer", Now);
        var mapping = ParameterMapping.Create(Project, AttributeKey.Create("airflow"), parameterName, "engineer", Now);
        var input = new PlanningInput([entity], [reference], [mapping], new Dictionary<RevitModelId, ModelSnapshot> { [model.Id] = snapshot }, open ?? [],
            (_, _) => new ValueBasis(null, "Spec P5"));
        return (input, reference, snapshot);
    }

    [Fact]
    public void DifferentValue_IsProposed_WithTheSnapshotValueAsExpected()
    {
        var item = Assert.Single(OperationPlanner.Plan(Setup("5000 L/s").Input));

        Assert.NotNull(item.Proposal);
        Assert.Equal(("5000 L/s", "5500 L/s", "uid-1", "AHU-01"), (item.Proposal.ExpectedPreviousValue, item.Proposal.NewValue, item.Proposal.ElementUniqueId, item.Proposal.ElementMark));
    }

    [Fact]
    public void SameValue_IsNotProposed() =>
        Assert.Equal("Already in the model.", Assert.Single(OperationPlanner.Plan(Setup("5500 L/s").Input)).Note);

    [Theory]
    [InlineData("Other", "no parameter")]
    public void MissingParameter_IsReported(string mapped, string note) =>
        Assert.Contains(note, Assert.Single(OperationPlanner.Plan(Setup(null, mapped).Input)).Note, StringComparison.Ordinal);

    [Fact]
    public void ReadOnlyOrBuiltInParameters_AreNeverProposed()
    {
        Assert.Null(Assert.Single(OperationPlanner.Plan(Setup(null, parameter: Text("CF_Airflow", null, readOnly: true)).Input)).Proposal);
        Assert.Null(Assert.Single(OperationPlanner.Plan(Setup(null, parameter: Text("CF_Airflow", null, builtIn: true)).Input)).Proposal);
    }

    [Fact]
    public void OpenOperationForTheSameParameter_PreventsADuplicate()
    {
        var (input, _, _) = Setup(null);
        var first = ModelOperation.Propose(Assert.Single(OperationPlanner.Plan(input)).Proposal!, "engineer", Now);

        var item = Assert.Single(OperationPlanner.Plan(input with { Operations = [first] }));

        Assert.Null(item.Proposal);
        Assert.Contains("already open", item.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void StillCurrent_WhenNoNewerSnapshot_OrSameValue_ElseStale()
    {
        var (input, reference, snapshot) = Setup("5000 L/s");
        var operation = ModelOperation.Propose(Assert.Single(OperationPlanner.Plan(input)).Proposal!, "engineer", Now);
        var model = RevitModel.Register(Project, Guid.NewGuid(), "m", null, false, Now);

        Assert.Null(OperationPlanner.CheckStillCurrent(operation, reference, snapshot));
        var (_, same) = Snapshot(Project, model, Now.AddMinutes(1), Element("uid-1", "AHU-01", Text("CF_Airflow", "5000 L/s")));
        Assert.Null(OperationPlanner.CheckStillCurrent(operation, reference, same));
        var (_, changed) = Snapshot(Project, model, Now.AddMinutes(2), Element("uid-1", "AHU-01", Text("CF_Airflow", "4800 L/s")));
        Assert.Contains("4800 L/s", OperationPlanner.CheckStillCurrent(operation, reference, changed), StringComparison.Ordinal);
        reference.Unlink("engineer", Now.AddMinutes(3));
        Assert.Contains("link was removed", OperationPlanner.CheckStillCurrent(operation, reference, snapshot), StringComparison.Ordinal);
    }
}
