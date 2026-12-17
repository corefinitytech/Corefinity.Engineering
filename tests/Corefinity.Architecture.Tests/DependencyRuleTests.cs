using System.Reflection;

namespace Corefinity.Architecture.Tests;

/// <summary>
/// Enforces the dependency rules in docs/ARCHITECTURE.md (master specification §7).
/// A failure here means a layering decision changed: update ARCHITECTURE.md and DECISIONS.md, not just this test.
/// </summary>
public class DependencyRuleTests
{
    private const string Domain = "Corefinity.Domain";
    private const string Contracts = "Corefinity.Contracts";
    private const string AiContracts = "Corefinity.AI.Contracts";
    private const string Application = "Corefinity.Application";
    private const string OperationEngine = "Corefinity.OperationEngine";
    private const string DocumentProcessing = "Corefinity.DocumentProcessing";
    private const string Infrastructure = "Corefinity.Infrastructure";
    private const string Desktop = "Corefinity.Desktop";
    private const string RevitAddin = "Corefinity.Revit.Addin";

    /// <summary>The complete set of project references each project is allowed to declare.</summary>
    public static TheoryData<string, string[]> AllowedProjectReferences => new()
    {
        { Domain, [] },
        { Contracts, [] },
        { AiContracts, [Contracts] },
        { Application, [Domain, Contracts, AiContracts, OperationEngine] },
        { OperationEngine, [Domain, Contracts] },
        { DocumentProcessing, [Contracts] },
        { Infrastructure, [Application, Domain] },
        { Desktop, [Application, Infrastructure, DocumentProcessing] },
        { RevitAddin, [Contracts] },
    };

    [Fact]
    public void EveryProjectUnderSrc_HasADeclaredRule()
    {
        var declared = AllowedProjectReferences.Select(row => row.Data.Item1).ToHashSet(StringComparer.Ordinal);

        Assert.Equal(declared.Order(StringComparer.Ordinal), ProjectGraph.SourceProjects.Keys.Order(StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(AllowedProjectReferences))]
    public void ProjectReferences_StayWithinAllowedSet(string project, string[] allowed)
    {
        var unexpected = ProjectGraph.Get(project).ProjectReferences.Except(allowed, StringComparer.Ordinal).ToArray();

        Assert.True(unexpected.Length == 0, $"{project} must not reference: {string.Join(", ", unexpected)}");
    }

    [Theory]
    [InlineData(Domain)]
    [InlineData(Contracts)]
    [InlineData(AiContracts)]
    [InlineData(OperationEngine)]
    public void FrameworkFreeProjects_HaveNoPackageReferences(string project)
    {
        Assert.Empty(ProjectGraph.Get(project).PackageReferences);
    }

    /// <summary>Document adapters may use format libraries, and only those that are approved (D-023, D-030).</summary>
    [Fact]
    public void DocumentProcessing_UsesOnlyApprovedFormatLibraries()
    {
        string[] approved = ["DocumentFormat.OpenXml", "ACadSharp"];

        Assert.All(ProjectGraph.Get(DocumentProcessing).PackageReferences, p => Assert.Contains(p, approved));
    }

    [Fact]
    public void Application_UsesOnlyAbstractionPackages()
    {
        var packages = ProjectGraph.Get(Application).PackageReferences;

        Assert.All(packages, p => Assert.Matches(@"^Microsoft\.Extensions\.[A-Za-z.]+\.Abstractions$", p));
    }

    /// <summary>
    /// Only Desktop presents UI. The Revit add-in also sets UseWPF/UseWindowsForms because RevitAPIUI is built on
    /// both frameworks (ribbon icons, task dialogs); it still never references the desktop app (D-015).
    /// </summary>
    [Fact]
    public void OnlyDesktopAndRevitAddin_UseWpfOrWinForms()
    {
        var offenders = ProjectGraph.SourceProjects.Values
            .Where(p => p.Name != Desktop && p.Name != RevitAddin)
            .Where(p => IsTrue(p, "UseWPF") || IsTrue(p, "UseWindowsForms"))
            .Select(p => p.Name)
            .ToArray();

        Assert.Empty(offenders);
        Assert.True(IsTrue(ProjectGraph.Get(Desktop), "UseWPF"));
    }

    [Fact]
    public void OnlyTheRevitAddin_ReferencesAutodeskAssemblies()
    {
        var offenders = ProjectGraph.SourceProjects.Values
            .Where(p => p.Name != RevitAddin)
            .Where(p => p.AssemblyReferences.Any(IsAutodesk) || p.PackageReferences.Any(IsAutodesk))
            .Select(p => p.Name)
            .ToArray();

        Assert.Empty(offenders);
    }

    [Fact]
    public void RevitAddin_ReferencesAutodeskAssembliesFromConfigurablePath_WithoutCopyingThem()
    {
        var addin = ProjectGraph.Get(RevitAddin);
        var document = System.Xml.Linq.XDocument.Load(addin.Path);
        var revitReferences = document.Descendants()
            .Where(e => e.Name.LocalName == "Reference" && IsAutodesk((string?)e.Attribute("Include") ?? string.Empty))
            .ToList();

        Assert.NotEmpty(revitReferences);
        Assert.All(revitReferences, r =>
        {
            Assert.StartsWith("$(RevitApiPath)", r.Elements().Single(e => e.Name.LocalName == "HintPath").Value, StringComparison.Ordinal);
            Assert.Equal("false", r.Elements().Single(e => e.Name.LocalName == "Private").Value, ignoreCase: true);
        });
    }

    [Fact]
    public void NoProject_ReferencesDesktopOrRevitAddin()
    {
        var offenders = ProjectGraph.SourceProjects.Values
            .Where(p => p.ProjectReferences.Contains(Desktop) || p.ProjectReferences.Contains(RevitAddin))
            .Select(p => p.Name)
            .ToArray();

        Assert.Empty(offenders);
    }

    [Fact]
    public void ProjectGraph_HasNoCycles()
    {
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var done = new HashSet<string>(StringComparer.Ordinal);

        void Visit(string name, Stack<string> path)
        {
            if (done.Contains(name))
            {
                return;
            }

            path.Push(name);
            Assert.True(visiting.Add(name), $"Cycle: {string.Join(" -> ", path.Reverse())}");
            foreach (var reference in ProjectGraph.Get(name).ProjectReferences)
            {
                Visit(reference, path);
            }

            visiting.Remove(name);
            done.Add(name);
            path.Pop();
        }

        foreach (var project in ProjectGraph.SourceProjects.Keys)
        {
            Visit(project, new Stack<string>());
        }
    }

    [Fact]
    public void StandaloneSolution_ExcludesRevitAddin_AndRevitSolutionIncludesIt()
    {
        var standalone = File.ReadAllText(Path.Combine(ProjectGraph.RepositoryRoot, "Corefinity.Engineering.sln"));
        var revit = File.ReadAllText(Path.Combine(ProjectGraph.RepositoryRoot, "Corefinity.Revit.sln"));

        Assert.DoesNotContain(RevitAddin, standalone, StringComparison.Ordinal);
        Assert.Contains(RevitAddin, revit, StringComparison.Ordinal);
        Assert.All(
            ProjectGraph.SourceProjects.Keys.Where(p => p != RevitAddin),
            p => Assert.Contains($"\\{p}.csproj", standalone, StringComparison.Ordinal));
    }

    /// <summary>Compiled-assembly check: the domain assembly binds only to the .NET base class library.</summary>
    [Theory]
    [InlineData(typeof(Corefinity.Domain.AssemblyMarker))]
    [InlineData(typeof(Corefinity.Contracts.AssemblyMarker))]
    public void CoreAssemblies_ReferenceOnlyTheBaseClassLibrary(Type marker)
    {
        var references = marker.Assembly.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(n => !n.StartsWith("System", StringComparison.Ordinal) && n != "netstandard" && n != "mscorlib")
            .ToArray();

        Assert.Empty(references);
    }

    [Fact]
    public void OperationEngine_DoesNotBindToInfrastructureOrAutodesk()
    {
        var references = typeof(Corefinity.OperationEngine.AssemblyMarker).Assembly.GetReferencedAssemblies().Select(a => a.Name!);

        Assert.DoesNotContain(references, n => n.StartsWith(Infrastructure, StringComparison.Ordinal) || IsAutodesk(n));
    }

    private static bool IsTrue(ProjectInfo project, string property) =>
        project.Properties.TryGetValue(property, out var value) && string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);

    private static bool IsAutodesk(string name) =>
        name.StartsWith("Revit", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("Autodesk", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("AdWindows", StringComparison.OrdinalIgnoreCase)
        || name.Contains("Revit.Api", StringComparison.OrdinalIgnoreCase);
}
