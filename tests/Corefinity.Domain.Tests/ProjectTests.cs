using Corefinity.Domain.Common;
using Corefinity.Domain.Projects;

namespace Corefinity.Domain.Tests;

public class ProjectTests
{
    [Theory]
    [InlineData("qa-2026-014", "QA-2026-014")]
    [InlineData("  P1  ", "P1")]
    [InlineData("A.B_C", "A.B_C")]
    public void ProjectCode_IsTrimmedAndUpperCased(string input, string expected) =>
        Assert.Equal(expected, ProjectCode.Create(input).Value);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("-LEADING")]
    [InlineData("HAS SPACE")]
    [InlineData("SLASH/1")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456")]
    public void ProjectCode_RejectsInvalidValues(string? input) =>
        Assert.Throws<DomainException>(() => ProjectCode.Create(input));

    [Fact]
    public void Create_SetsActiveStatusAndTimestamps()
    {
        var project = Project.Create(ProjectCode.Create("P1"), " Tower A ", " ", "Client", TestClock.T0);

        Assert.NotEqual(Guid.Empty, project.Id.Value);
        Assert.Equal("Tower A", project.Name);
        Assert.Null(project.Description);
        Assert.Equal(ProjectStatus.Active, project.Status);
        Assert.Equal(TestClock.T0, project.CreatedAtUtc);
        Assert.Equal(TestClock.T0, project.UpdatedAtUtc);
    }

    [Fact]
    public void Create_RejectsNonUtcTime() =>
        Assert.Throws<DomainException>(() => Project.Create(ProjectCode.Create("P1"), "n", null, null, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.FromHours(3))));

    [Fact]
    public void Archive_BlocksChanges_UntilReactivated()
    {
        var project = Project.Create(ProjectCode.Create("P1"), "n", null, null, TestClock.T0);
        project.Archive(TestClock.At(1));

        Assert.True(project.IsArchived);
        Assert.Throws<DomainException>(() => project.UpdateDetails("x", null, null, TestClock.At(2)));
        Assert.Throws<DomainException>(project.EnsureActive);

        project.Reactivate(TestClock.At(3));
        project.UpdateDetails("x", "d", null, TestClock.At(4));
        Assert.Equal("x", project.Name);
        Assert.Equal(TestClock.At(4), project.UpdatedAtUtc);
    }

    [Fact]
    public void UpdateDetails_RejectsTimeGoingBackwards()
    {
        var project = Project.Create(ProjectCode.Create("P1"), "n", null, null, TestClock.At(10));

        Assert.Throws<DomainException>(() => project.UpdateDetails("x", null, null, TestClock.At(5)));
    }

    [Fact]
    public void Ids_AreUniqueAndRejectEmpty()
    {
        Assert.NotEqual(ProjectId.New(), ProjectId.New());
        Assert.Throws<DomainException>(() => ProjectId.From(Guid.Empty));
    }
}
