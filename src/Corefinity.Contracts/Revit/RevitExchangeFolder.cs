namespace Corefinity.Contracts.Revit;

/// <summary>
/// The controlled exchange folder shared by the desktop application and the Revit add-in (master specification §11,
/// "Communication"). Files are written to a temporary name and then renamed, so a reader never sees half a file.
/// </summary>
public static class RevitExchangeFolder
{
    /// <summary>Environment variable that overrides the default location for both sides.</summary>
    public const string EnvironmentVariable = "COREFINITY_EXCHANGE_PATH";

    public const string ToRevit = "to-revit";
    public const string FromRevit = "from-revit";
    public const string Processed = "processed";
    public const string TemporarySuffix = ".partial";

    /// <summary><c>%LOCALAPPDATA%\Corefinity\Engineering\Exchange</c>, or the environment override.</summary>
    public static string DefaultRoot()
    {
        var configured = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return Path.GetFullPath(Environment.ExpandEnvironmentVariables(configured));
        }

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
        if (string.IsNullOrEmpty(localAppData))
        {
            throw new InvalidOperationException($"The local application data folder is not available. Set {EnvironmentVariable}.");
        }

        return Path.Combine(localAppData, "Corefinity", "Engineering", "Exchange");
    }

    /// <summary>File name for a package: type, then package id, so names never collide.</summary>
    public static string FileName(string contractType, Guid packageId) =>
        $"{contractType.Replace("corefinity.", string.Empty, StringComparison.Ordinal)}-{packageId:N}.json";

    /// <summary>Writes UTF-8 (no BOM) to a temporary file and renames it into place.</summary>
    public static string WriteAtomically(string folder, string fileName, string json)
    {
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, fileName);
        var temporary = target + TemporarySuffix;
        File.WriteAllText(temporary, json, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(temporary, target, overwrite: false);
        return target;
    }
}
