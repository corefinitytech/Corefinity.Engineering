using Corefinity.Application.Common.Diagnostics;

namespace Corefinity.Desktop.ViewModels;

/// <summary>Shell view model. Milestone 0 only shows environment facts; navigation arrives in Milestone 2.</summary>
public sealed class MainWindowViewModel : ObservableObject
{
    public MainWindowViewModel(IApplicationEnvironmentService environmentService)
    {
        ArgumentNullException.ThrowIfNull(environmentService);
        var info = environmentService.GetEnvironmentInfo();

        ProductVersion = info.ProductVersion;
        RuntimeVersion = info.RuntimeVersion;
        LocalDataRoot = info.LocalDataRoot;
        ContractSchemaVersion = info.ContractSchemaVersion.ToString();
    }

    public string Title { get; } = "Corefinity Engineering";

    public string ProductVersion { get; }

    public string RuntimeVersion { get; }

    public string LocalDataRoot { get; }

    public string ContractSchemaVersion { get; }
}
