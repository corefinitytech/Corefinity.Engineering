using Corefinity.Domain.Common;
using Corefinity.Domain.Conflicts;
using Corefinity.Domain.EngineeringEntities;
using Corefinity.Domain.Observations;

namespace Corefinity.Domain.Tests;

public class ConflictTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);
    private static readonly ProjectId Project = ProjectId.New();

    private static Interpretation Propose(string tag, string key, decimal value, string unit = "L/s") =>
        Interpretation.Propose(
            [Observation.Create(Project, ContractImportId.New(), EntityTag.Create(tag), null, null, AttributeKey.Create(key),
                AttributeValue.FromNumber(value, unit), null, null, [SourceReferenceId.New()], Now)],
            ProducerKind.Ai, Now);

    [Fact]
    public void DifferentValues_OpenOneConflictPerAttribute()
    {
        var a = Propose("AHU-01", "airflow", 5000);
        var b = Propose("AHU-01", "airflow", 5500);
        var agreeing = Propose("AHU-02", "airflow", 3500);
        var agreeing2 = Propose("ahu-02", "airflow", 3500);
        var otherKey = Propose("AHU-01", "cooling-capacity", 120, "kW");

        var opened = ConflictDetector.Update([a, b, agreeing, agreeing2, otherKey], [], Now);

        var conflict = Assert.Single(opened);
        Assert.Equal(("AHU-01", "airflow", ConflictStatus.Open), (conflict.NormalizedTag, conflict.AttributeKey.Value, conflict.Status));
        Assert.Equal([a.Id, b.Id], conflict.InterpretationIds);
    }

    [Fact]
    public void UnitsAreNeverConverted()
    {
        var litres = Propose("AHU-01", "airflow", 5000, "L/s");
        var cubic = Propose("AHU-01", "airflow", 18000, "m3/h");

        Assert.Single(ConflictDetector.Update([litres, cubic], [], Now));
    }

    [Fact]
    public void NewCompetingValue_JoinsTheOpenConflict()
    {
        var a = Propose("AHU-01", "airflow", 5000);
        var b = Propose("AHU-01", "airflow", 5500);
        var conflict = Assert.Single(ConflictDetector.Update([a, b], [], Now));
        var c = Propose("AHU-01", "airflow", 6000);

        var opened = ConflictDetector.Update([a, b, c], [conflict], Now.AddMinutes(1));

        Assert.Empty(opened);
        Assert.Equal(3, conflict.Members.Count);
    }

    [Fact]
    public void RejectedAndSupersededValues_DoNotCount()
    {
        var a = Propose("AHU-01", "airflow", 5000);
        var b = Propose("AHU-01", "airflow", 5500);
        b.Reject("engineer", null, Now.AddMinutes(1));

        Assert.Empty(ConflictDetector.Update([a, b], [], Now.AddMinutes(2)));
    }

    [Fact]
    public void Resolution_KeepsEveryValue_AndIsFinal()
    {
        var a = Propose("AHU-01", "airflow", 5000);
        var b = Propose("AHU-01", "airflow", 5500);
        var conflict = Conflict.Open([a, b], Now);

        conflict.ResolveByConfirmation(b.Id, "engineer", "Specification governs.", Now.AddMinutes(5));

        Assert.Equal((ConflictStatus.Resolved, ConflictResolution.ValueConfirmed, b.Id), (conflict.Status, conflict.Resolution, conflict.ConfirmedInterpretationId));
        Assert.Equal(2, conflict.Members.Count);
        Assert.Equal("Specification governs.", conflict.Note);
        Assert.Throws<DomainException>(() => conflict.AddNote("engineer", "late", Now.AddMinutes(6)));
        Assert.Throws<DomainException>(() => conflict.ResolveByRejection("engineer", null, Now.AddMinutes(6)));
    }

    [Fact]
    public void EngineerValue_NeedsAReason_AndKeepsItAsTheNote()
    {
        var conflict = Conflict.Open([Propose("AHU-01", "airflow", 5000), Propose("AHU-01", "airflow", 5500)], Now);

        Assert.Throws<DomainException>(() => conflict.ResolveByEngineerValue("engineer", " ", Now));
        conflict.ResolveByEngineerValue("engineer", "Designer email", Now.AddMinutes(1));

        Assert.Equal((ConflictStatus.Resolved, ConflictResolution.EngineerValue, "Designer email", null),
            (conflict.Status, conflict.Resolution, conflict.Note, conflict.ConfirmedInterpretationId));
    }

    [Fact]
    public void Denial_ClosesTheConflict()
    {
        var conflict = Conflict.Open([Propose("AHU-01", "airflow", 5000), Propose("AHU-01", "airflow", 5500)], Now);

        conflict.ResolveByDenial("engineer", null, Now.AddMinutes(1));

        Assert.Equal((ConflictStatus.Resolved, ConflictResolution.Denied), (conflict.Status, conflict.Resolution));
        Assert.Throws<DomainException>(() => conflict.ResolveByDenial("engineer", null, Now.AddMinutes(2)));
    }

    [Fact]
    public void ConfirmedValue_MustBeAMember()
    {
        var conflict = Conflict.Open([Propose("AHU-01", "airflow", 5000), Propose("AHU-01", "airflow", 5500)], Now);

        Assert.Throws<DomainException>(() => conflict.ResolveByConfirmation(InterpretationId.New(), "engineer", null, Now));
    }

    [Fact]
    public void Open_RequiresTwoValuesOfOneAttribute()
    {
        Assert.Throws<DomainException>(() => Conflict.Open([Propose("AHU-01", "airflow", 5000), Propose("AHU-01", "airflow", 5000)], Now));
        Assert.Throws<DomainException>(() => Conflict.Open([Propose("AHU-01", "airflow", 5000), Propose("AHU-02", "airflow", 5500)], Now));
    }

    [Fact]
    public void Note_LeavesConflictOpen()
    {
        var conflict = Conflict.Open([Propose("AHU-01", "airflow", 5000), Propose("AHU-01", "airflow", 5500)], Now);

        conflict.AddNote("engineer", "Waiting for the consultant's reply.", Now.AddMinutes(1));

        Assert.Equal(ConflictStatus.Open, conflict.Status);
        Assert.Equal("engineer", conflict.NoteBy);
    }
}
