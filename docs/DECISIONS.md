# Decision Records

Format: ID, status, context, decision, consequences. Status is **Accepted** (from the master context or
implemented with no conflict), **Proposed** (implemented as a refinement in M0, awaiting owner confirmation) or
**Open** (not decided). Changing an Accepted decision needs owner approval and a new entry.

---

## D-001 Modular monolith with layered projects — Accepted
Source: master context §4.8, §7. Projects as listed in docs/ARCHITECTURE.md. No services, no plugin framework.

## D-002 .NET 10 baseline, SDK pinned by `global.json` — Accepted
`sdk.version = 10.0.100`, `rollForward = latestFeature`, no prereleases. Any 10.0.1xx+ SDK builds; .NET 11 SDKs are not
silently used. Microsoft.Extensions packages are pinned to **10.0.16** to match the .NET 10 LTS runtime, even though
11.0.x packages exist.

## D-003 Two solution files; standalone solution excludes the Revit add-in — Proposed
Context: the desktop solution must build without Revit (§7), and the add-in must build when Autodesk assemblies exist.
Options considered: (a) add-in in the main solution with conditional compilation that silently builds nothing;
(b) solution filter; (c) separate solution. (a) hides failures; (b) still loads the project in the parent solution.
Decision: `Corefinity.Engineering.sln` (all projects except the add-in, plus tests) and `Corefinity.Revit.sln`
(add-in + Contracts). An architecture test enforces this.
The solution file uses the classic `.sln` format as the spec names it. The .NET 10 SDK defaults to `.slnx`, so this
is an explicit choice.

## D-004 Revit API references from a configurable local path, never faked — Accepted
`RevitApiPath` property (command line, git-ignored `Revit.local.props`, or default install path), `Private=false`,
hard error CFREVIT001 when missing. Not used: community NuGet packages that redistribute Autodesk assemblies (e.g.
`Nice3point.Revit.Api.*`). They would make CI builds possible, but they redistribute Autodesk binaries outside an
authorised installation. **Open sub-question for the owner:** whether such packages are acceptable for compile-only CI.

## D-005 Project dependency graph — Proposed
Spec states Application depends on "Domain and application abstractions". Implemented: Application → Domain +
Contracts, because use cases will produce and consume integration packages (operation proposals, execution results)
and mapping belongs in the application layer, not in Infrastructure. Also: OperationEngine → Domain + Contracts
(not Application) so that operation rules can be reused by any host; DocumentProcessing → Contracts only;
AI.Contracts → Contracts (shares `ContractHeader`); Revit.Addin → Contracts only. Full table in ARCHITECTURE.md.

## D-006 Architecture tests project — Proposed (addition to §7 tree)
`tests/Corefinity.Architecture.Tests` turns the dependency rules into failing tests by parsing project files (so
Windows-only projects are covered from a `net10.0` test) plus assembly reference checks. No third-party architecture
library (e.g. NetArchTest) is used. Project-level rules don't need one, and namespace-level rules can be added later if needed.

## D-007 Generic Host as desktop composition root — Accepted
`Microsoft.Extensions.Hosting` 10.0.16 (MIT, Microsoft, ships with .NET 10) provides configuration, logging and DI
in one supported model. It is referenced by Desktop only. Libraries reference only abstractions.

## D-008 MVVM toolkit — Open (decide in M2)
M0 uses a 25-line in-house `ObservableObject`. Candidate: `CommunityToolkit.Mvvm` 8.4.2 (MIT, .NET Foundation,
actively maintained, source generators for properties/commands). Decide when the first commands and navigation are
built in M2. Not adding it now avoids a dependency with no consumer yet.

## D-009 Log sinks — Open (decide before any user testing, latest M2)
M0 registers Debug and EventSource providers only. A desktop product needs persistent, rolling log files under
`LocalDataLocation.LogsPath`. Options: Serilog (`Serilog.Extensions.Logging` + `Serilog.Sinks.File`, Apache-2.0)
or a small in-house file provider. Either way, code logs only via Microsoft.Extensions.Logging.

## D-010 Test stack — Accepted
xUnit v3 (`xunit.v3` 4.0.4, Apache-2.0) on Microsoft.Testing.Platform, selected in `global.json` (`test.runner`).
Run with `dotnet test --solution …`. No VSTest adapter or `Microsoft.NET.Test.Sdk` is referenced. Visual Studio 2026
and Rider support MTP natively. Add `xunit.runner.visualstudio` only if an IDE needs it.
Test-only packages: `Microsoft.Extensions.DependencyInjection` and `Microsoft.Extensions.Configuration` (10.0.16, MIT)
for real composition tests.

## D-011 JSON Schema validation library — Open (M4)
Requirement from §5/§9. Not chosen. Evaluate in M4 on draft 2020-12 support, licence, maintenance status and .NET 10
compatibility. Contracts already reject unknown/missing/null members at deserialization.

## D-012 Contract versioning and serialization rules — Proposed
`ContractHeader` (contractType, schemaVersion, packageId, projectId, createdAtUtc). Versions are `MAJOR.MINOR`. A
reader at X.Y accepts same MAJOR with MINOR ≤ Y. Newer MINOR is rejected because strict deserialization refuses
unknown members. JSON: camelCase, kebab-case string enums, strict. Timestamps must be UTC. Contract type ids are
lower-case dotted (`corefinity.operation-proposal`). Current schema version written: 1.0.

## D-013 Build and formatting conventions — Accepted
Nullable enabled, warnings as errors, `AnalysisLevel=latest-recommended`, code style enforced in build, central
package management, .NET default `.editorconfig` with final newlines, `.gitattributes` with `text=auto`,
`dotnet format --verify-no-changes` in CI.

## D-014 Revit add-in target framework — Open (verify before M6)
Default `net10.0-windows` per spec, overridable via `RevitTargetFramework`. Revit 2026 originally ran on .NET 8;
Autodesk previewed 2026 on .NET 10 in April 2026. Confirm the runtime of the authorised 2026.5.1 install.
If it is .NET 8, the add-in and `Corefinity.Contracts` need `net8.0` (multi-targeting Contracts is the likely fix).

## D-015 Revit add-in UI and WPF — Open (M6)
Spec: add-in "never on WPF or desktop UI". Implemented as: no reference to Desktop, no `UseWPF`. Note that Revit
ribbon buttons take WPF `ImageSource` icons and any in-Revit dialog is WPF. M6 must decide whether the add-in may use
WPF *for its own minimal Revit-side UI* (still never the desktop app's UI). Proposed: allow that, with an updated
architecture test.

## D-016 Local data location — Proposed
Default `%LOCALAPPDATA%\Corefinity\Engineering` with `Projects` and `Logs` subfolders. Override with
`Corefinity:Storage:RootPath` (absolute, env vars expanded). Relative or blank paths fail startup validation.
Project workspace layout inside it is M1/M2 work.

## D-017 UI-thread exception policy — Proposed
Unhandled dispatcher exceptions are logged, shown to the user and marked handled, so the shell keeps running.
Revisit once persistence exists: a fault mid-write may need to close the affected project or the application.

---

## Open items carried from master context §18
- XLSX/CSV and DOCX libraries (M3), PDF library (later), after licence/compatibility checks.
- Revit communication mechanism beyond JSON packages in the project workspace (M6).
- Exact domain relationships and attribute extensibility strategy (M1). Also identifier strategy (e.g. GUID v7
  vs. sequential), and how typed engineering attributes are stored without unvalidated JSON blobs.
- Future AI provider integration, customer configuration model, multi-user/PostgreSQL migration strategy.
- Qatar prospect requirements: **none captured. Do not infer.**
- Source hosting: no remote repository exists yet (owner to decide; proposed `corefinitytech/Corefinity.Engineering`, private).
