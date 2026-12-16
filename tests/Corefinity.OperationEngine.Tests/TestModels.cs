using Corefinity.Domain.Common;
using Corefinity.Domain.Models;

namespace Corefinity.OperationEngine.Tests;

internal static class TestModels
{
    public static readonly DateTimeOffset Now = new(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);

    public static SnapshotParameter Text(string name, string? value, bool readOnly = false, bool builtIn = false) =>
        new(name, ModelParameterStorage.Text, value, readOnly, IsShared: !builtIn, builtIn);

    public static SnapshotElementData Element(string uniqueId, string? mark, params SnapshotParameter[] parameters) =>
        new(uniqueId, Math.Abs(uniqueId.GetHashCode(StringComparison.Ordinal)), "Mechanical Equipment", "AHU", "Type A", mark, parameters);

    public static (RevitModel Model, ModelSnapshot Snapshot) Snapshot(ProjectId project, params SnapshotElementData[] elements) =>
        Snapshot(project, null, Now, elements);

    public static (RevitModel Model, ModelSnapshot Snapshot) Snapshot(ProjectId project, RevitModel? model, DateTimeOffset at, params SnapshotElementData[] elements)
    {
        model ??= RevitModel.Register(project, Guid.Parse("6f1c0b52-2f3a-4d0e-9a7c-1b2c3d4e5f60"), "Test model", @"C:\models\test.rvt", false, at);
        var snapshot = ModelSnapshot.Capture(model, Guid.NewGuid(), new string('a', 64), at, at, "engineer", "Revit 2026", "Test model", null, false,
            Guid.NewGuid(), 3, ["OST_MechanicalEquipment"], elements);
        model.RecordSnapshot(snapshot);
        return (model, snapshot);
    }
}
