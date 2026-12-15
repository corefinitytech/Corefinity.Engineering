using System.Xml.Linq;

namespace Corefinity.Architecture.Tests;

/// <summary>A project file as declared on disk: what it references, not what happened to compile.</summary>
internal sealed record ProjectInfo(
    string Name,
    string Path,
    IReadOnlySet<string> ProjectReferences,
    IReadOnlySet<string> PackageReferences,
    IReadOnlySet<string> AssemblyReferences,
    IReadOnlyDictionary<string, string> Properties);

/// <summary>
/// Reads every project under src/ from its .csproj. Parsing project files (rather than loading assemblies)
/// lets the rules cover the Windows-only Desktop project and the Revit add-in, which this net10.0 test
/// project cannot reference.
/// </summary>
internal static class ProjectGraph
{
    private static readonly Lazy<IReadOnlyDictionary<string, ProjectInfo>> Projects = new(Load);

    public static string RepositoryRoot { get; } = FindRepositoryRoot();

    public static IReadOnlyDictionary<string, ProjectInfo> SourceProjects => Projects.Value;

    public static ProjectInfo Get(string name) =>
        SourceProjects.TryGetValue(name, out var project)
            ? project
            : throw new InvalidOperationException($"Project '{name}' was not found under src/.");

    private static Dictionary<string, ProjectInfo> Load()
    {
        var src = System.IO.Path.Combine(RepositoryRoot, "src");
        return Directory.EnumerateFiles(src, "*.csproj", SearchOption.AllDirectories)
            .Select(Parse)
            .ToDictionary(p => p.Name, StringComparer.Ordinal);
    }

    private static ProjectInfo Parse(string path)
    {
        var document = XDocument.Load(path);
        var items = document.Descendants().Where(e => e.Parent?.Name.LocalName == "ItemGroup").ToList();

        static HashSet<string> Includes(IEnumerable<XElement> elements, Func<string, string> map) =>
            elements.Select(e => (string?)e.Attribute("Include"))
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .Select(v => map(v!))
                .ToHashSet(StringComparer.Ordinal);

        var projectReferences = Includes(
            items.Where(e => e.Name.LocalName == "ProjectReference"),
            include => System.IO.Path.GetFileNameWithoutExtension(include.Replace('\\', '/')));
        var packageReferences = Includes(items.Where(e => e.Name.LocalName == "PackageReference"), v => v);
        var assemblyReferences = Includes(items.Where(e => e.Name.LocalName == "Reference"), v => v);

        var properties = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in document.Descendants().Where(e => e.Parent?.Name.LocalName == "PropertyGroup"))
        {
            properties[property.Name.LocalName] = property.Value.Trim();
        }

        return new ProjectInfo(
            System.IO.Path.GetFileNameWithoutExtension(path),
            path,
            projectReferences,
            packageReferences,
            assemblyReferences,
            properties);
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(System.IO.Path.Combine(directory.FullName, "Corefinity.Engineering.sln")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Could not locate Corefinity.Engineering.sln above the test output directory.");
    }
}
