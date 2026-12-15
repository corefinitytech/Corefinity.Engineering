namespace Corefinity.Infrastructure.FileStorage;

/// <summary>Configuration for local data storage. Bound from the <c>Corefinity:Storage</c> section.</summary>
public sealed class LocalStorageOptions
{
    public const string SectionName = "Corefinity:Storage";

    /// <summary>
    /// Absolute path of the data root. When omitted, defaults to
    /// <c>%LOCALAPPDATA%\Corefinity\Engineering</c> (or the platform equivalent).
    /// Environment variables in the value (for example <c>%LOCALAPPDATA%</c>) are expanded.
    /// </summary>
    public string? RootPath { get; set; }

    /// <summary>Largest file accepted for import, in megabytes. Guards against accidental imports of huge files.</summary>
    public int MaxImportSizeMegabytes { get; set; } = 200;
}
