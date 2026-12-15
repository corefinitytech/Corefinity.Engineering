using Corefinity.Contracts.Common;

namespace Corefinity.Application.Common.Diagnostics;

/// <summary>Facts about the running application, shown to the user and written to the log at startup.</summary>
/// <param name="ProductVersion">Informational version of the application.</param>
/// <param name="RuntimeVersion">The .NET runtime the application is executing on.</param>
/// <param name="LocalDataRoot">Root of local data storage.</param>
/// <param name="ContractSchemaVersion">Contract schema version this build writes.</param>
public sealed record ApplicationEnvironmentInfo(
    string ProductVersion,
    string RuntimeVersion,
    string LocalDataRoot,
    ContractSchemaVersion ContractSchemaVersion);
