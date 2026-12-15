using Microsoft.Extensions.Options;

namespace Corefinity.Infrastructure.FileStorage;

/// <summary>Rejects storage configuration that would make data location ambiguous.</summary>
internal sealed class LocalStorageOptionsValidator : IValidateOptions<LocalStorageOptions>
{
    public ValidateOptionsResult Validate(string? name, LocalStorageOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.MaxImportSizeMegabytes is < 1 or > 4096)
        {
            return ValidateOptionsResult.Fail($"{LocalStorageOptions.SectionName}:MaxImportSizeMegabytes must be between 1 and 4096.");
        }

        if (options.RootPath is null)
        {
            return ValidateOptionsResult.Success;
        }

        var expanded = Environment.ExpandEnvironmentVariables(options.RootPath);

        if (string.IsNullOrWhiteSpace(expanded))
        {
            return ValidateOptionsResult.Fail($"{LocalStorageOptions.SectionName}:RootPath must not be blank. Omit it to use the default location.");
        }

        if (expanded.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
        {
            return ValidateOptionsResult.Fail($"{LocalStorageOptions.SectionName}:RootPath contains invalid path characters.");
        }

        // Relative paths would resolve against the process working directory, which differs between
        // launch methods (shortcut, debugger, installer). Require an explicit absolute location.
        if (!Path.IsPathFullyQualified(expanded))
        {
            return ValidateOptionsResult.Fail($"{LocalStorageOptions.SectionName}:RootPath must be an absolute path. Received '{options.RootPath}'.");
        }

        return ValidateOptionsResult.Success;
    }
}
