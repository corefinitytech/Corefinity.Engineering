using Corefinity.Domain.Common;
using Corefinity.Domain.Documents;
using Corefinity.Domain.EngineeringEntities;
using Corefinity.Domain.Observations;
using Corefinity.Domain.Sources;

namespace Corefinity.Domain.Tests;

public class ObservationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);
    private static readonly ProjectId Project = ProjectId.New();
    private static readonly ContractImportId Import = ContractImportId.New();

    private static Observation Observe(string tag, string key, AttributeValue value, params SourceReferenceId[] sources) =>
        Observation.Create(Project, Import, EntityTag.Create(tag), null, null, AttributeKey.Create(key), value, 0.9m, null,
            sources.Length == 0 ? [SourceReferenceId.New()] : sources, Now);

    [Fact]
    public void Observation_RequiresAtLeastOneSource()
    {
        var error = Assert.Throws<DomainException>(() => Observation.Create(Project, Import, EntityTag.Create("AHU-01"), null, null,
            AttributeKey.Create("airflow"), AttributeValue.FromNumber(5000, "L/s"), null, null, [], Now));

        Assert.Contains("at least one source", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(1.01)]
    public void Observation_RejectsConfidenceOutsideZeroToOne(double confidence) =>
        Assert.Throws<DomainException>(() => Observation.Create(Project, Import, EntityTag.Create("AHU-01"), null, null,
            AttributeKey.Create("airflow"), AttributeValue.FromNumber(5000, "L/s"), (decimal)confidence, null, [SourceReferenceId.New()], Now));

    [Fact]
    public void Observation_DeduplicatesSources_AndNormalizesTag()
    {
        var source = SourceReferenceId.New();

        var observation = Observe("ahu - 01", "airflow", AttributeValue.FromNumber(5000, "L/s"), source, source);

        Assert.Equal([source], observation.SourceReferenceIds);
        Assert.Equal("AHU-01", observation.NormalizedTag);
    }

    [Fact]
    public void Interpretation_MergesIdenticalClaims_AndStartsProposed()
    {
        var a = Observe("AHU-02", "airflow", AttributeValue.FromNumber(3500, "L/s"));
        var b = Observe("ahu-02", "airflow", AttributeValue.FromNumber(3500.0m, "L/s"));

        var interpretation = Interpretation.Propose([a, b], ProducerKind.Ai, Now);

        Assert.Equal(InterpretationStatus.Proposed, interpretation.Status);
        Assert.Equal([a.Id, b.Id], interpretation.ObservationIds);
        Assert.Equal("3500 L/s", interpretation.ProposedValue.ToString());
    }

    [Fact]
    public void Interpretation_RefusesDifferentValues()
    {
        var a = Observe("AHU-01", "airflow", AttributeValue.FromNumber(5000, "L/s"));
        var b = Observe("AHU-01", "airflow", AttributeValue.FromNumber(5500, "L/s"));

        Assert.Throws<DomainException>(() => Interpretation.Propose([a, b], ProducerKind.Ai, Now));
    }

    [Fact]
    public void Interpretation_IsReviewedOnce()
    {
        var interpretation = Interpretation.Propose([Observe("AHU-01", "airflow", AttributeValue.FromNumber(5000, "L/s"))], ProducerKind.Ai, Now);

        interpretation.Reject("engineer", "Superseded by the specification.", Now.AddMinutes(5));

        Assert.Equal(InterpretationStatus.Rejected, interpretation.Status);
        Assert.Equal("engineer", interpretation.ReviewedBy);
        Assert.Throws<DomainException>(() => interpretation.Accept("engineer", null, Now.AddMinutes(6)));
        Assert.Throws<DomainException>(() => interpretation.Supersede("engineer", "x", Now.AddMinutes(6)));
    }

    [Fact]
    public void Interpretation_ReviewCannotPredateCreation()
    {
        var interpretation = Interpretation.Propose([Observe("AHU-01", "airflow", AttributeValue.FromNumber(5000, "L/s"))], ProducerKind.Ai, Now);

        Assert.Throws<DomainException>(() => interpretation.Accept("engineer", null, Now.AddMinutes(-1)));
    }

    [Fact]
    public void ContractImport_AcceptedNeedsItems_RejectedNeedsReasons()
    {
        var hash = ContentHash.FromHex(new string('a', 64));

        Assert.Throws<DomainException>(() => ContractImport.Accepted(ContractImportId.New(), Project, "corefinity.observation-package", "1.0",
            Guid.NewGuid(), "p.json", hash, Now, "me", ProducerKind.Ai, "model", 0, "none"));
        Assert.Throws<DomainException>(() => ContractImport.Rejected(Project, "corefinity.observation-package", null, null, "p.json", hash, Now, "me", " "));

        var rejected = ContractImport.Rejected(Project, "corefinity.observation-package", null, Guid.Empty, "p.json", hash, Now, "me", "bad");
        Assert.Null(rejected.PackageId);
        Assert.Equal(ContractImportStatus.Rejected, rejected.Status);
    }

    [Theory]
    [InlineData("Equipment", 2, 4, "Equipment!D2")]
    [InlineData(null, 12, 28, "AB12")]
    public void SpreadsheetCells_HaveStableLocationKeys(string? sheet, int row, int column, string expected) =>
        Assert.Equal(expected, SpreadsheetCellReference.Create(Project, DocumentRevisionId.New(), sheet, row, column, null, "x").LocationKey);

    [Fact]
    public void ParagraphsAndTableCells_HaveStableLocationKeys()
    {
        Assert.Equal("P7", DocumentParagraphReference.Create(Project, DocumentRevisionId.New(), 7, null, false, "x").LocationKey);
        Assert.Equal("T1.R2C3", DocumentTableCellReference.Create(Project, DocumentRevisionId.New(), 1, 2, 3, null, null, "x").LocationKey);
    }
}
