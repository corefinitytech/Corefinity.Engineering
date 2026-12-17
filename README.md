# Corefinity Engineering Workflow Intelligence

A local-first Windows desktop platform that helps engineering and AEC teams bring project information
(schedules, specifications, drawings, models) into one traceable environment, review uncertainty and
conflicts, and prepare engineer-approved, verifiable operations for connected software such as Revit.

The platform owns project information and workflow intelligence. **Revit is one connected engineering
environment, not the centre of the system.** See [docs/PRODUCT_SCOPE.md](docs/PRODUCT_SCOPE.md).

> **Status: prototype, Milestones 0 to 8 complete.** Projects and document revisions, CSV/XLSX/DOCX extraction
> with exact source locations, AI extraction-request export and validated observation import, conflict detection
> and engineer review, missing-information checks, and engineer-approved parameter updates sent to Revit with
> read-back. The Revit add-in compiles against the Revit 2026 API but has not yet been run inside Revit.
> See [docs/IMPLEMENTATION_PLAN.md](docs/IMPLEMENTATION_PLAN.md) and [docs/LIMITATIONS.md](docs/LIMITATIONS.md).

## Requirements

| Purpose | Requirement |
|---|---|
| Build and test the standalone solution | .NET SDK 10.0.100 or later feature band (`global.json`). Windows, Linux or macOS. |
| Run the desktop application | Windows 10/11 x64 with the .NET 10 Desktop Runtime |
| Build the Revit add-in | Windows with an **authorised** Revit 2026.5.1+ installation (see [docs/REVIT_INTEGRATION.md](docs/REVIT_INTEGRATION.md)) |

## Build and test

```bash
dotnet build Corefinity.Engineering.sln
dotnet test --solution Corefinity.Engineering.sln
dotnet format Corefinity.Engineering.sln --verify-no-changes
```

`dotnet test` uses Microsoft.Testing.Platform (configured in `global.json`), so the `--solution` form is required.

The desktop project targets `net10.0-windows` and sets `EnableWindowsTargeting`, so it **compiles** on Linux
and macOS but only **runs** on Windows:

```bash
dotnet run --project src/Corefinity.Desktop   # Windows only
```

### Revit add-in

The add-in is deliberately outside `Corefinity.Engineering.sln`:

```bash
dotnet build Corefinity.Revit.sln -p:RevitApiPath="C:\Program Files\Autodesk\Revit 2026"
```

Without Revit API assemblies this build fails with `CFREVIT001`. That is intended: Autodesk assemblies are
never faked, stubbed or committed.

## Repository layout

```text
Corefinity.Engineering.sln   Standalone solution (no Autodesk dependency)
Corefinity.Revit.sln         Revit add-in + Contracts (needs an authorised Revit install)
src/                         Production projects (see docs/ARCHITECTURE.md)
tests/                       xUnit v3 test projects, including architecture rule tests
schemas/                     Versioned JSON Schemas (from Milestone 4)
samples/                     Synthetic sample inputs only. Never customer data.
docs/                        Architecture, scope, plan and decision records
```

## Configuration

`src/Corefinity.Desktop/appsettings.json` holds defaults. Put machine-specific overrides in a git-ignored
`appsettings.Local.json` beside it, or use `DOTNET_`-prefixed environment variables / command-line arguments
(standard .NET configuration precedence).

| Key | Default | Meaning |
|---|---|---|
| `Corefinity:Storage:RootPath` | `%LOCALAPPDATA%\Corefinity\Engineering` | Absolute root for local data. Environment variables are expanded; relative paths are rejected at startup. |
| `Logging:LogLevel:*` | `Information` | Standard Microsoft.Extensions.Logging filters. |

Never commit API keys or customer data.

## Documentation

- [Product scope](docs/PRODUCT_SCOPE.md)
- [Architecture](docs/ARCHITECTURE.md)
- [Implementation plan](docs/IMPLEMENTATION_PLAN.md)
- [Decisions](docs/DECISIONS.md)
- [Revit integration](docs/REVIT_INTEGRATION.md)
