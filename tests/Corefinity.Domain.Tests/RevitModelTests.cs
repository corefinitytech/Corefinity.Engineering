using Corefinity.Domain.Common;
using Corefinity.Domain.Models;

namespace Corefinity.Domain.Tests;

public class RevitModelTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);
    private static readonly ProjectId Project = ProjectId.New();

    private static SnapshotElementData Element(string uniqueId, string? mark, params SnapshotParameter[] parameters) =>
        new(uniqueId, 100, "Mechanical Equipment", "AHU", "Type A", mark, parameters);

    private static ModelSnapshot Capture(RevitModel model, DateTimeOffset at, params SnapshotElementData[] elements)
    {
        var snapshot = ModelSnapshot.Capture(model, Guid.NewGuid(), new string('b', 64), at, at, "engineer", "Revit 2026", "Renamed model", null, true, Guid.NewGuid(), 7,
            ["OST_MechanicalEquipment"], elements);
        model.RecordSnapshot(snapshot);
        return snapshot;
    }

    private static RevitModel Model() => RevitModel.Register(Project, Guid.NewGuid(), "Tower A", @"C:\m\a.rvt", false, Now);

    [Fact]
    public void Model_RequiresCreationGuid()
    {
        Assert.Throws<DomainException>(() => RevitModel.Register(Project, Guid.Empty, "Tower A", null, false, Now));
    }

    [Fact]
    public void Snapshot_UpdatesTheModelsDescription_ButNotItsIdentity()
    {
        var model = Model();
        var guid = model.DocumentCreationGuid;

        var snapshot = Capture(model, Now.AddMinutes(1), Element("u1", "AHU-01"));

        Assert.Equal(("Renamed model", true, 7, snapshot.Id, guid), (model.Title, model.IsWorkshared, model.LatestNumberOfSaves, model.LatestSnapshotId, model.DocumentCreationGuid));
    }

    [Fact]
    public void OlderSnapshotImportedLate_DoesNotBecomeLatest()
    {
        var model = Model();
        var newer = Capture(model, Now.AddMinutes(10));

        Capture(model, Now.AddMinutes(5));

        Assert.Equal(newer.Id, model.LatestSnapshotId);
    }

    [Fact]
    public void Snapshot_RejectsDuplicateElements()
    {
        Assert.Throws<DomainException>(() => Capture(Model(), Now, Element("u1", "A"), Element("u1", "B")));
    }

    [Fact]
    public void ParametersSharingOneName_AreMarkedAmbiguous_AndNotWritable()
    {
        var text = new SnapshotParameter("CF_Airflow", ModelParameterStorage.Text, "1", false, true, false);
        var snapshot = Capture(Model(), Now, Element("u1", "A", text, text with { Value = "2" }));

        var parameter = Assert.Single(snapshot.Elements[0].Parameters);
        Assert.True(parameter.IsAmbiguous);
        Assert.Null(parameter.Value);
        Assert.False(parameter.IsWritableText);
    }

    [Theory]
    [InlineData(ModelParameterStorage.Text, false, false, true)]
    [InlineData(ModelParameterStorage.Text, true, false, false)]
    [InlineData(ModelParameterStorage.Text, false, true, false)]
    [InlineData(ModelParameterStorage.Number, false, false, false)]
    public void OnlyWritableProjectOrSharedTextParameters_AreWritable(ModelParameterStorage storage, bool readOnly, bool builtIn, bool expected)
    {
        Assert.Equal(expected, new SnapshotParameter("P", storage, null, readOnly, !builtIn, builtIn).IsWritableText);
    }

    [Fact]
    public void Reference_BecomesMissing_WhenTheElementDisappears_AndActiveWhenItReturns()
    {
        var model = Model();
        var first = Capture(model, Now, Element("u1", "AHU-01"));
        var reference = ModelReference.Link(Project, EngineeringEntityId.New(), first, first.Elements[0], ModelMatchMethod.MarkEqualsTag, "engineer", Now);

        reference.CheckAgainst(Capture(model, Now.AddMinutes(1), Element("u2", "AHU-02")));
        Assert.Equal(ModelReferenceStatus.Missing, reference.Status);

        reference.CheckAgainst(Capture(model, Now.AddMinutes(2), Element("u1", "AHU-01")));
        Assert.Equal(ModelReferenceStatus.Active, reference.Status);
    }

    [Fact]
    public void Unlinked_IsFinal_AndIgnoresLaterSnapshots()
    {
        var model = Model();
        var snapshot = Capture(model, Now, Element("u1", "AHU-01"));
        var reference = ModelReference.Link(Project, EngineeringEntityId.New(), snapshot, snapshot.Elements[0], ModelMatchMethod.Manual, "engineer", Now);

        reference.Unlink("engineer", Now.AddMinutes(1));
        reference.CheckAgainst(Capture(model, Now.AddMinutes(2)));

        Assert.Equal(ModelReferenceStatus.Unlinked, reference.Status);
        Assert.Throws<DomainException>(() => reference.Unlink("engineer", Now.AddMinutes(3)));
    }

    [Fact]
    public void Link_RequiresAnElementOfTheSnapshot()
    {
        var model = Model();
        var a = Capture(model, Now, Element("u1", "AHU-01"));
        var b = Capture(model, Now.AddMinutes(1), Element("u1", "AHU-01"));

        Assert.Throws<DomainException>(() => ModelReference.Link(Project, EngineeringEntityId.New(), a, b.Elements[0], ModelMatchMethod.Manual, "engineer", Now));
    }
}
