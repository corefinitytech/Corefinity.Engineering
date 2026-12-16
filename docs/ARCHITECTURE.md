# Architecture

*Reflects the code as of Milestone 8. Intended future structure is marked as such.*

## Style

A **modular monolith**: one desktop process, layered projects with compile-time dependency rules, and a
separately built Revit add-in that communicates through versioned contracts. No services, no network
infrastructure, no plugin framework (master context §4.8).

## Projects

| Project | TFM | Responsibility | Contents today |
|---|---|---|---|
| `Corefinity.Domain` | `net10.0` | Engineering information model and invariants. Framework-free. | Projects, documents/revisions, source references, engineering entities, observations, interpretations, conflicts, Revit models, snapshots, model references, parameter mappings, model operations and execution records (see DATA_MODEL.md). |
| `Corefinity.Contracts` | `net10.0;net8.0` | Stable, versioned integration contracts shared with the Revit add-in and file packages. Framework-free. | `ContractHeader`, `ContractSchemaVersion`, `ContractHeaderValidator`, `ContractJson`; Revit exchange contracts, `OperationPreconditions`, `RevitExchangeFolder`, embedded `schemas/revit`. |
| `Corefinity.AI.Contracts` | `net10.0` | AI request/response contracts and their validation. | `ExtractionRequest`, `ObservationPackage`, contract type constants, embedded JSON Schemas (`schemas/`). |
| `Corefinity.Application` | `net10.0` | Use cases and the abstractions infrastructure must implement. | Project, document, extraction, observation-package, review, Revit-integration and operation services, execution-result reconciliation; repository and exchange-folder abstractions. |
| `Corefinity.OperationEngine` | `net10.0` | Operation planning, preconditions, approval rules, reconciliation. No Autodesk API. | `ElementMatcher` (Mark = tag suggestions), `OperationPlanner` (proposals, re-check before sending), `MissingInformationDetector`. Revit-side preconditions are in Contracts so the add-in shares them. |
| `Corefinity.DocumentProcessing` | `net10.0` | One adapter per input format, returning extraction results with provenance. | CSV (in-house), XLSX and DOCX (OpenXml SDK) adapters implementing `Contracts.Extraction.IDocumentExtractor`. |
| `Corefinity.Infrastructure` | `net10.0` | Persistence, file storage, configuration binding and other external concerns. | EF Core/SQLite `CorefinityDbContext` + migrations, repositories, local file store, JSON Schema validator, exchange-folder client. |
| `Corefinity.Desktop` | `net10.0-windows` | WPF/MVVM presentation and **composition root**. | Shell and pages: Projects, Documents, Engineering Data, Conflicts and Reviews, Revit Model, Model Operations. |
| `Corefinity.Revit.Addin` | `net10.0-windows` (configurable; `net8.0-windows` for Revit 2026.0) | Revit integration boundary. | `IExternalApplication`, ribbon commands, exchange-folder watcher + `ExternalEvent`, snapshot reader, operation executor. Built via `Corefinity.Revit.sln`. |


## Dependency graph (enforced)

```text
                   Desktop (WPF, composition root)
                    │            │
                    ▼            ▼
            Infrastructure ──► Application ──► Contracts ◄── AI.Contracts
                    │            │                ▲   ▲
                    └──► Domain ◄┘                │   └── DocumentProcessing
                           ▲                      │
                           └── OperationEngine ───┘
                                                  ▲
                         Revit.Addin ─────────────┘   (separate solution; + RevitAPI/RevitAPIUI)

Desktop also references DocumentProcessing, only to register its adapters (composition root).
Application also references AI.Contracts, to export requests and import observation packages,
and OperationEngine, whose pure planning and matching rules it orchestrates (D-026).
```

Allowed project references, exactly:

| Project | May reference |
|---|---|
| Domain | – |
| Contracts | – |
| AI.Contracts | Contracts |
| Application | Domain, Contracts, AI.Contracts, OperationEngine |
| OperationEngine | Domain, Contracts |
| DocumentProcessing | Contracts |
| Infrastructure | Application, Domain |
| Desktop | Application, Infrastructure, DocumentProcessing |
| Revit.Addin | Contracts |

`tests/Corefinity.Architecture.Tests` reads every `src/**/*.csproj` and fails when:

- a project declares a reference outside this table, or a new project has no rule;
- Domain, Contracts, AI.Contracts or OperationEngine has any NuGet package, or DocumentProcessing uses any package
  other than `DocumentFormat.OpenXml` (its compile assets are private, so consumers never see OpenXml types);
- Application uses any package other than `Microsoft.Extensions.*.Abstractions`;
- any project other than Desktop sets `UseWPF`/`UseWindowsForms`;
- any project other than the add-in references Revit/Autodesk assemblies or packages;
- the add-in references Autodesk assemblies other than via `$(RevitApiPath)` with `Private=false`;
- anything references Desktop or the add-in;
- the project graph contains a cycle;
- the standalone solution contains the add-in, or misses any other `src` project.

It also checks the compiled Domain and Contracts assemblies bind only to the base class library. The rules were
verified to fail by temporarily adding a forbidden reference.

Changing a rule is an architectural decision: update this file and [DECISIONS.md](DECISIONS.md) with the test.

## Composition and runtime

`Corefinity.Desktop/App.xaml.cs` builds a `Microsoft.Extensions.Hosting` generic host:

1. Configuration: `appsettings.json`, optional git-ignored `appsettings.Local.json`, environment variables, command line.
2. Logging: providers cleared, then Debug, EventSource and the rolling file provider (D-009).
3. Services: `AddCorefinityApplication()` then `AddCorefinityInfrastructure(configuration)`; view models and windows are
   registered in the host and resolved from DI (no `StartupUri`).
4. `StartAsync` triggers `ValidateOnStart` options validation. Invalid configuration (e.g. a relative storage root)
   stops startup with a logged critical error and a message box, rather than running with ambiguous storage.
5. Local data directories are created, pending migrations are applied, then the shell is shown on the Projects page.

Each user action runs through `UseCaseRunner`: a new DI scope, so a fresh `DbContext` and unit of work per action.
Page view models are singletons that reload their data on every visit.

Unhandled UI-thread exceptions are logged and shown to the user. Domain and unobserved-task exceptions are logged.

Logging uses `[LoggerMessage]` source-generated methods. Analyzer rules CA1848/CA1873 are errors, so ad-hoc
`logger.LogX("...")` calls do not compile.

## Contracts

Every contract package will start with `ContractHeader`: `contractType`, `schemaVersion`, `packageId`,
`projectId`, `createdAtUtc` (master context §9). Rules implemented in M0:

- `schemaVersion` is `MAJOR.MINOR` and serialized as a string. A reader at X.Y accepts same-MAJOR, MINOR ≤ Y.
- `ContractJson.Options`: camelCase members, kebab-case string enums (integers rejected), **unknown members rejected**,
  required constructor parameters enforced, nullable annotations enforced, no comments/trailing commas, strict numbers.
  The instance is read-only.
- `ContractHeaderValidator` returns a `ContractValidationResult` listing every problem. It never throws for invalid input.

Payload families and JSON Schemas: see JSON_CONTRACTS.md.

## Revit isolation

See [REVIT_INTEGRATION.md](REVIT_INTEGRATION.md). In short: separate solution, references only from an authorised
local install via `RevitApiPath`, hard build error when absent, no stubs, depends only on Contracts. The desktop never
calls Revit API. They exchange versioned JSON packages through a local exchange folder (D-026): the desktop
writes requests to `to-revit`, the add-in answers in `from-revit`.

## Build conventions

- `global.json`: SDK 10.0.100, `rollForward: latestFeature`; test runner Microsoft.Testing.Platform.
- `Directory.Build.props`: nullable, implicit usings, `TreatWarningsAsErrors`, `AnalysisLevel=latest-recommended`,
  code style enforced in build, deterministic builds, XML docs generated (CS1591 suppressed).
- `Directory.Packages.props`: central package versions. Every package is justified in DECISIONS.md.
- `.editorconfig`: .NET default template (final newline enabled). `dotnet format --verify-no-changes` runs in CI.
- `.github/workflows/build.yml`: restore, format check, build and test the standalone solution on `windows-latest`.
