using Corefinity.Contracts.Revit;

namespace Corefinity.Contracts.Tests;

public class OperationPreconditionsTests
{
    private static readonly ParameterOperation Operation = new(Guid.NewGuid(), "uid-1", "AHU-01", "CF_Airflow", "5000 L/s", "5500 L/s");

    private static ObservedTarget Target(string? value = "5000 L/s") =>
        new(ElementExists: true, Mark: "ahu-01", ParameterExists: true, ParameterCount: 1, ParameterStorage.Text, IsReadOnly: false, IsBuiltIn: false, value);

    [Fact]
    public void MatchingTarget_MayRun() => Assert.Null(OperationPreconditions.Check(Operation, Target()));

    [Fact]
    public void EmptyAndNull_AreTheSame() =>
        Assert.Null(OperationPreconditions.Check(Operation with { ExpectedValue = null }, Target(value: string.Empty)));

    [Fact]
    public void ChangedValue_IsStale()
    {
        var result = OperationPreconditions.Check(Operation, Target("4800 L/s"));

        Assert.Equal(OperationOutcome.Stale, result!.Value.Outcome);
    }

    public static TheoryData<ObservedTarget, string> BlockedTargets => new()
    {
        { Target() with { ElementExists = false }, "no longer exists" },
        { Target() with { Mark = "AHU-02" }, "identity changed" },
        { Target() with { ParameterExists = false, ParameterCount = 0 }, "does not exist" },
        { Target() with { ParameterCount = 2 }, "ambiguous" },
        { Target() with { IsBuiltIn = true }, "built-in" },
        { Target() with { Storage = ParameterStorage.Number }, "not a text parameter" },
        { Target() with { IsReadOnly = true }, "read-only" },
        { Target() with { EditableByCurrentUser = false }, "borrowed" },
    };

    [Theory]
    [MemberData(nameof(BlockedTargets))]
    public void UnsafeTargets_AreBlocked(ObservedTarget target, string reason)
    {
        var result = OperationPreconditions.Check(Operation, target);

        Assert.Equal(OperationOutcome.Blocked, result!.Value.Outcome);
        Assert.Contains(reason, result.Value.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void OverlongValue_IsBlocked() =>
        Assert.Equal(OperationOutcome.Blocked, OperationPreconditions.Check(Operation with { NewValue = new string('x', 1001) }, Target())!.Value.Outcome);

    [Fact]
    public void ExchangeFileNames_AreDistinctPerPackage()
    {
        var id = Guid.Parse("0c1d2e3f-0000-4000-8000-000000000001");

        Assert.Equal("revit-operation-package-0c1d2e3f000040008000000000000001.json", RevitExchangeFolder.FileName(RevitContractTypes.OperationPackage, id));
    }

    [Fact]
    public void WriteAtomically_LeavesNoPartialFile()
    {
        var folder = Path.Combine(Path.GetTempPath(), "corefinity-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var path = RevitExchangeFolder.WriteAtomically(folder, "a.json", "{}");

            Assert.Equal(["a.json"], Directory.GetFiles(folder).Select(Path.GetFileName));
            Assert.Equal("{}", File.ReadAllText(path));
            Assert.Throws<IOException>(() => RevitExchangeFolder.WriteAtomically(folder, "a.json", "{}"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData(RevitContractTypes.SnapshotRequest)]
    [InlineData(RevitContractTypes.ModelSnapshot)]
    [InlineData(RevitContractTypes.OperationPackage)]
    [InlineData(RevitContractTypes.ExecutionResult)]
    [InlineData(RevitContractTypes.ShowElementsRequest)]
    [InlineData(BuildContractTypes.BuildPackage)]
    [InlineData(BuildContractTypes.BuildResult)]
    [InlineData(BuildContractTypes.CatalogRequest)]
    [InlineData(BuildContractTypes.ModelCatalog)]
    public void EverySchema_IsEmbedded(string contractType) =>
        Assert.Contains($"\"const\": \"{contractType}\"", RevitContractSchemas.Get(contractType), StringComparison.Ordinal);
}
