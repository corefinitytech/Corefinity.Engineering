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

## D-008 MVVM toolkit — Proposed (M2)
`CommunityToolkit.Mvvm` 8.4.2 (MIT, Microsoft/.NET Foundation, actively maintained, no runtime dependencies). Used for
`ObservableObject`, `[ObservableProperty]` and `[RelayCommand]` (async commands with can-execute). Referenced by
Desktop only. The M0 in-house `ObservableObject` was removed. Navigation is view-model-first with `DataTemplate`s;
no navigation framework.

## D-009 Log sinks — Proposed (M2)
Serilog as a file sink only: `Serilog.Extensions.Logging` 10.0.0 + `Serilog.Sinks.File` 7.0.0 (Apache-2.0, widely
used, maintained). An in-house rolling file writer was rejected: rolling, retention, size limits and concurrent
writes are easy to get subtly wrong. Code still logs only through Microsoft.Extensions.Logging. The provider is
registered directly (not `AddSerilog`, which adds a Trace-level filter) so the `Logging` configuration section
controls file output. Wired in `Infrastructure/Logging`.

## D-010 Test stack — Accepted
xUnit v3 (`xunit.v3` 4.0.4, Apache-2.0) on Microsoft.Testing.Platform, selected in `global.json` (`test.runner`).
Run with `dotnet test --solution …`. No VSTest adapter or `Microsoft.NET.Test.Sdk` is referenced. Visual Studio 2026
and Rider support MTP natively. Add `xunit.runner.visualstudio` only if an IDE needs it.
Test-only packages: `Microsoft.Extensions.DependencyInjection` and `Microsoft.Extensions.Configuration` (10.0.16, MIT)
for real composition tests.

## D-011 JSON Schema validation library — Proposed (M4)
Requirement from §5/§9: validate contract packages against published JSON Schemas (draft 2020-12).
Chosen: `LateApexEarlySpeed.Json.Schema` 5.0.1 (BSD-3-Clause; System.Text.Json based; draft 2020-12; actively
released through 2026-12; ~400k downloads). Its dependencies are BSD-3-Clause (`LateApexEarlySpeed.Nullability.Generic`)
and MIT (`Microsoft.Extensions.Http`, `System.Text.Json`).
Rejected: `JsonSchema.Net` 9.x (no longer under a plain OSS licence: OSMF EULA / maintenance fee), `NJsonSchema`
(MIT but Newtonsoft-based, drafts 4–7 only), `Corvus.Json.Validator` (Apache-2.0, but pulls in Roslyn at run time).
Risk: one maintainer. Mitigation: used only in Infrastructure behind `Application.IJsonSchemaValidator`; replacing it
touches one class. Schemas are embedded and self-contained; no `$ref` to external or HTTP documents is ever added,
so the library's HTTP document loading is never used. Schema validation is the first gate; strict deserialization
(`ContractJson`) and domain rules run after it.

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

## D-015 Revit add-in UI and WPF — Proposed (updated M1)
Spec: add-in "never on WPF or desktop UI". RevitAPIUI itself is built on WPF and WinForms, and referencing it from a
project without `UseWPF`/`UseWindowsForms` produces framework conflicts (found when building against Revit 2026.0).
Decision: the add-in sets both properties, and the architecture test allows exactly Desktop and the add-in to do so.
The add-in still never references `Corefinity.Desktop`, and it has no custom windows: it uses Revit's ribbon and
`TaskDialog` only. Interpreted as: "never on the desktop app's UI".

## D-016 Local data location — Proposed
Default `%LOCALAPPDATA%\Corefinity\Engineering` with `Projects` and `Logs` subfolders. Override with
`Corefinity:Storage:RootPath` (absolute, env vars expanded). Relative or blank paths fail startup validation.
Workspace layout (M2): `corefinity.db`, `Projects\{projectId}\documents\{documentId}\r{NNN}\{file}`, `Logs`. See SECURITY.md.

## D-017 UI-thread exception policy — Proposed (revisited M2)
Unhandled dispatcher exceptions are logged, shown to the user and marked handled, so the shell keeps running.
Revisited with persistence: each user action runs in its own DI scope and unit of work (`UseCaseRunner`), and a
fault discards that scope's uncommitted changes; file imports delete their copy if the commit fails. Expected
failures (`DomainException`, `NotFoundException`, `InputFileException`) are shown inline on the page instead.

## D-018 Identifiers: strongly typed GUID v7, generated in the domain — Proposed (M1)
Each aggregate/entity has its own `readonly record struct` id wrapping a `Guid` (`ProjectId`, `DocumentId`, …).
New ids are `Guid.CreateVersion7()` (time-ordered, .NET 9+ BCL). Why: identity exists before persistence (so
contracts and source references can be built in memory), ids are globally unique for exchange packages and future
multi-user/PostgreSQL use, and v7 ordering keeps B-tree inserts sequential. Rejected: database-generated integers
(need a round-trip, leak between installations) and plain `Guid` everywhere (ids of different types get mixed up).
Ids are stored as `Guid` columns via one generic converter.

## D-019 EF Core 10 + SQLite provider; migrations tooling — Accepted (spec §5), details Proposed (M1)
`Microsoft.EntityFrameworkCore.Sqlite` 10.0.16 (MIT, Microsoft; pulls SQLitePCLRaw, Apache-2.0, and the SQLite
native library, public domain). `Microsoft.EntityFrameworkCore.Design` 10.0.16 (MIT) is build-time only
(`PrivateAssets=all`). `dotnet-ef` 10.0.16 is a repository-local tool (`.config/dotnet-tools.json`). EF 11.x exists
but targets .NET 11; 10.0.x matches the .NET 10 LTS runtime (same reasoning as D-002).
PostgreSQL readiness: no raw SQL in the application, enums as strings, Guid keys, decimal attributes with explicit
precision. The only SQLite-specific mapping is `DateTimeOffset` → UTC ticks, applied when the provider is SQLite.
Moving to PostgreSQL would need its own migration set (EF migrations are provider-specific).
One database per installation (`corefinity.db` in the data root), not one per project: cross-project lists are
simple, and project isolation is by `ProjectId` foreign keys.

## D-020 Typed attribute storage (EAV with typed columns) — Proposed (M1)
Context: §8 asks for discipline-neutral entities with extensible typed attributes and no unvalidated JSON.
Options: (a) one table per entity type (rigid, needs code per discipline), (b) JSON column (unvalidated, hard to
query portably), (c) attribute rows with one column per value type. Decision: (c). `AttributeKey` is a configurable
lower-case identifier, `AttributeValue` is Text | Number(+unit) | Boolean, validated in the domain. Trade-off: no
database-level type per key yet; a per-customer attribute catalogue (key → expected kind/unit) is a later,
configuration-driven addition. Units are stored as written and not converted.

## D-021 Document revision rules — Proposed (M1)
Revision = one imported file, numbered sequentially per document. Content identity is SHA-256 of the exact bytes.
Re-importing identical content is rejected with the existing revision number (not silently ignored, not duplicated).
Revisions and source references are permanent and their file facts immutable; enforced in the domain and again at
`SaveChanges`. A source label (e.g. "C02") is kept as free text and never used for ordering.

## D-022 Audit events from M2; use-case and repository shape — Proposed (M2)
§8 lists AuditEvent; §13 requires audit history for important operations. Introduced in M2 (rather than M5) so that
project and document history is complete from the first import. Append-only, enforced at `SaveChanges`.
Application layer: one service per area (`IProjectService`, `IDocumentService`), scoped, returning immutable
summary records (never tracked entities) to the UI. Repositories only for aggregates use cases load
(`IProjectRepository`, `IDocumentRepository`, `IAuditLog`) plus `IUnitOfWork`. No generic repository, no mediator
library: neither earns its complexity at this size.

## D-023 Document extraction adapters and libraries — Proposed (M3)
Shape: the adapter interface and its result (`IDocumentExtractor`, `ExtractedContent`) live in
`Contracts.Extraction`, so DocumentProcessing depends only on Contracts and the Application layer never sees a
format library. Desktop, as composition root, registers the adapters (dependency table updated). An adapter only
reports *where text is* (sheet/row/column/header, paragraph/heading path, table cell); one immutable
`SourceReference` is stored per non-empty cell or paragraph. Interpretation is a later, separate step.
Libraries: `DocumentFormat.OpenXml` 3.5.1 (MIT, Microsoft, maintained, no native dependencies) for XLSX and DOCX.
Rejected: EPPlus (Polyform Noncommercial / commercial licence), ClosedXML (MIT but a larger surface than needed
and builds on OpenXml anyway), NPOI (Apache-2.0, but a heavier port of a Java API). CSV is parsed in-house
(RFC 4180, ~150 lines, fully tested): CsvHelper (MS-PL/Apache-2.0) would add a package for little gain.
Its compile assets are private (`PrivateAssets=compile`) so its `DocumentFormat` root namespace never clashes with
`Domain.Documents.DocumentFormat` in consumers.
Safety: files are opened read-only from an in-memory copy; formulas and macros are never evaluated; external links
are never followed; limits on cells, paragraphs and cell length (`ExtractionLimits`) bound memory use. A corrupt or
mislabelled file marks the revision Failed with the reason; it never crashes the app.
PDF: not supported yet (stored, marked NotSupported). Choosing a PDF library is a separate decision.

## D-024 Observations, interpretations and the manual AI exchange — Accepted (M4; owner, 2026-12-17)
§8 lists Observation and Interpretation; §9 says AI output is validated, stored as observations or interpretations
with provenance, and never updates approved data. Decisions:
- **Observation** (immutable): one claim "these source locations state value V for attribute K of tag T", with
  producer, optional confidence and at least one cited `SourceReference`. Belongs to the `ContractImport` it came in.
- **Interpretation** (reviewable): a proposed value for (tag, attribute), supported by one or more observations
  that state exactly the same value. Status `Proposed → Accepted | Rejected`, and `Superseded` when another value
  is accepted later. Only an engineer's review (M5) moves it; accepting is what writes the entity attribute.
- Interpretations reference the *tag*, not an `EngineeringEntity`: importing AI output creates no entities. Entities
  are created or updated only from accepted interpretations (M5).
- **Requirement** (§8) is not introduced yet. The first workflow (§15) needs "confirm a value / reject an
  interpretation", which Interpretation covers. A Requirement aggregate with its own lifecycle will be proposed
  when a workflow needs requirements distinct from attribute values. No silent spec change: this is a deferral.
- **Citations** use `documents[].contentSha256` (exact bytes of an imported revision) + a per-revision
  `LocationKey` (`Equipment!D2`, `D2`, `P12`, `T1.R2C3`) instead of database ids: short and copyable for an AI,
  deterministic for the same file, and impossible to resolve against a different revision.
- **Every import is recorded** as a `ContractImport` (accepted or rejected, with reasons and SHA-256). A package id
  can be accepted once per project. A package is all-or-nothing: any error rejects it entirely.
- **Exchange is manual** (§9 "manually supplied files"): the desktop exports a `corefinity.extraction-request` with
  the extracted text, generic instructions and the response schema; the user decides where it goes. No provider API.
- Processing status (§9 "validation or processing status") is recorded on receipt (`ContractImport.Status`), not
  self-declared inside the package: a producer cannot vouch for its own validity.

## D-025 Conflicts and review rules — Accepted (M5; owner, 2026-12-17)
- **Detection** runs on every accepted import, over all attribute keys (the "selected fields" of §16 are, for now,
  every attribute a package reports; a configurable list can narrow it later without code changes to the rule).
  A conflict exists when the live interpretations (Proposed or Accepted) of one (tag, attribute) state two or more
  distinct values. Values compare exactly, units included, never converted (D-020). At most one open conflict per
  (tag, attribute); new competing values join it.
- **Confirm** (accept) a value: it becomes Accepted, proposals with the same value are accepted with it, live
  proposals with other values become Superseded (kept, with the reason), the open conflict is resolved
  (`ValueConfirmed`), and the value is written to the `EngineeringEntity` (created on first confirmation, category
  from the observations or "Unclassified"). This is the only path by which data reaches an entity.
- **Reject** a value: it becomes Rejected. If fewer than two distinct live values remain, the conflict closes as
  `RejectedToOneValue`; the remaining value is still only a proposal.
- **Leave unresolved**: the engineer records a note; the conflict stays open.
- Resolved conflicts are never reopened. A later disagreement (for example with an already confirmed value) opens a
  new conflict, so history reads in order. Every action is audited with the values involved.
- Missing values (an item that lacks an attribute other items have) are not conflicts; they are shown in M8.

## D-026 Revit integration: exchange folder, model identity, element mapping — Accepted (M6; owner, 2026-12-17)
- **Communication** (§11): versioned JSON packages in a local exchange folder,
  `%LOCALAPPDATA%\Corefinity\Engineering\Exchange` (override: environment variable `COREFINITY_EXCHANGE_PATH` for
  both sides, or `Corefinity:Exchange:RootPath` for the desktop). `to-revit` holds requests, `from-revit` holds answers.
  No service, socket or named pipe. The add-in's `FileSystemWatcher` only raises an `ExternalEvent`; all Revit API
  work runs in the event handler or in a ribbon command, on the API thread. A ribbon button processes requests on
  demand if the watcher is missed.
- **Model identity**: `Document.CreationGUID` identifies a model within a project (unique index); title and path are
  descriptive and may change. Each snapshot records `DocumentVersion` (VersionGUID, NumberOfSaves) as a fingerprint.
  Element links store the model and the element `UniqueId` together, never the `UniqueId` alone.
- **Snapshots** are immutable evidence of model state. They hold instance parameters as Revit displays them; values
  are not unit-converted (D-020). Parameters that share a name on one element are stored as ambiguous and never written.
- **Element mapping**: an element is suggested for an entity when its Mark equals the entity tag after the same
  normalization as tags, and no other element has that Mark. Suggestions are applied only by an engineer ("Link all
  suggested" or one manual link). One live link per entity per model and per element per model. A link whose element
  is absent from a newer snapshot becomes Missing; unlinking keeps history.
- **References**: Application may now reference OperationEngine (pure rules: matching now, planning in M7).
- **Revit 2026.0 runs .NET 8**: the add-in builds as `net8.0-windows` locally until Revit 2026.5.1 is installed (see
  REVIT_INTEGRATION.md). It was compiled against the installed RevitAPI.dll; it has **not** been run inside Revit.

## D-027 Model operations: mapping, approval and reconciliation — Accepted (M7; owner, 2026-12-17)
- **What can be written**: only instance parameters with text storage that are project or shared parameters, not
  read-only and not ambiguous; never Mark (it identifies elements) and never built-in parameters. Which parameter
  receives which attribute is a per-project `ParameterMapping` set by an engineer, so no customer's parameter names
  are in code. Values are written as the confirmed value's display text (for example `5500 L/s`); no unit conversion.
- **Planning** compares confirmed values with the latest snapshot and proposes a change only where it differs; the
  snapshot value becomes the expected previous value. No proposal while another for the same parameter is open, or
  when a completed operation already applied that value after the snapshot was taken.
- **Approval** is per operation, explicit (a dialog showing target, previous value, new value and source) and records
  the approver, time, comment and the operation's content fingerprint. Rejected operations are never sent.
- **Sending** re-checks each approved operation against the newest snapshot; a changed value or removed link makes it
  Stale without sending. One package per model; operations are marked Executing and saved before the file is written.
- **Execution** (add-in, M6): all preconditions are checked first; if any fails nothing changes (package Rejected).
  Then one transaction; any Revit error rolls back all.
- **Reconciliation**: an operation is Completed only when Revit read back exactly the new value. Otherwise Stale,
  Blocked, Failed or PartiallyCompleted; a not-attempted operation goes to RequiresReview. An operation without a
  result can be set aside for review by an engineer. Results are stored as immutable `ExecutionRecord`s; a result
  is imported once.

## D-028 Missing information detection — Accepted (M8; owner, 2026-12-17)
Within a category (as the sources name it) of at least three items, an attribute that more than half of the items
have is expected of all of them; the others are listed with the peers that have it. Computed from proposed and
accepted values, shown for follow-up and never filled in. It is a deliberately simple, explainable rule, not a
requirement check; requirement-based checks need customer requirements, which have not been captured.

## D-029 Review Changes screen: approve, deny, mark and final value — Accepted (requested by the owner, 2026-12-17)
The owner asked for pending values to be reviewed as a list of changes rather than highlighted rows: each change
shows *current → proposed* with **Approve** and **Deny** buttons (like a permission prompt) and a **Mark** button;
where documents disagree, every competing value is listed against its source references, with an editable
**Final value** field.
- **Approve** writes the final value. If a document states it, it is confirmed through the normal path (D-025), so it
  keeps its sources. If no document states it, a **reason is required**; the value is stored with who typed it and
  why (`EntityAttributes.SetBy`/`Reason`), every competing value is superseded (kept), the conflict is resolved as
  `EngineerValue`, and Model Operations shows "typed by … (no document states it): reason" as its basis.
- **Deny** rejects every proposed value; the current value is kept; a conflict left with fewer than two live values
  is resolved as `Denied`.
- **Mark** flags the change and takes the person to the component in Revit (owner, 2026-12-17: "the mark button
  actually takes you to that component on the revit model"): a read-only `revit-show-elements-request` asks the
  add-in to select and zoom to the linked element, or to the elements of the latest snapshot whose Mark is the tag.
  The add-in acts only when that model is the active document. *Show in Revit* does the same without flagging.
  The flag changes no value; Approve or Deny removes it.
- The Conflicts and Reviews page stays for history and notes. Nothing on this screen touches a Revit model.

## D-030 HVAC builder: DWG plan → rules → approved build plan → Revit — Accepted (requested by the owner, 2026-12-17)
The owner asked for the HVAC builder as the core module: "make it taking DWG file as an input", then place equipment,
air terminals and route ducts, milestone by milestone, with Autodesk default families, on Revit 2026.
- **Reading DWG/DXF.** ACadSharp 3.8.30 (MIT, pure .NET, no AutoCAD needed), referenced only by
  `Corefinity.DocumentProcessing` (`AcadCadReader`) and the sample generator. Model space only; block inserts (name,
  layer, position, rotation, attributes), lines and polylines, texts. Coordinates are converted to millimetres from
  the drawing's units; a unitless drawing is read as millimetres with a warning. Limits: 200 MB, 500 000 entities.
  The reader's result is the `CadLayout` contract; nothing downstream sees the library.
- **Rules are project configuration, written by the engineer** (`BuildRules`), never guessed: a block name becomes an
  equipment or air terminal family type at a height above the level; lines on a layer become ducts of a duct type,
  system type and size (width x height or diameter) at a height. No customer workflow or naming is assumed; the screen
  only pre-fills a kind when a block name contains DIFF, GRILLE, REGISTER or TERMINAL.
- **Tags.** From a block attribute (TAG, MARK, NAME, ID…), else the nearest unused tag-like text within 1.5 m, else
  prefix + number. Duplicates are renumbered and noted. Duct lines are split where another line ends on them, so
  branches meet the main at a point (needed for tees and crosses).
- **Build plan with approval.** A plan freezes the items (type, position in model mm = drawing + origin, height,
  rotation, size) against one registered model and level. Draft → Approved (engineer) → Sent → Completed /
  PartiallyCompleted / Rejected / Failed, or Discarded. Nothing is sent before approval; a plan is sent once.
- **Families must already be loaded in the model.** A new project from Revit's own Metric Multi-discipline template
  already holds Autodesk default AHU, VAV unit, diffuser and grille families and rectangular duct types, which is
  enough for the sample. This PC's Revit 2026 has no local MEP family library and the cloud
  "Load Autodesk Family" did not open (owner, 2026-12-15), so the builder does not load families. A read-only
  catalog request returns the model's levels, Mechanical Equipment and Air Terminal types (with placement type),
  duct types and duct system types, so rules can be picked from lists.
- **In Revit (add-in, API thread, one transaction "Corefinity: build from drawing").** Every item is checked first
  (level, family type loaded, duct type and system exist, shape matches the size); if any check fails nothing is
  changed and the package is Rejected with the names that do exist. Level-based families are placed at the point with
  their elevation set; work-plane-based families on a reference plane at the requested height. Each item is its own
  sub-transaction: an item Revit refuses is reported NotBuilt and the rest continue (PartiallyCompleted). Duct ends
  that meet are joined with the duct type's routing-preference fittings (2 → elbow or union, 3 → tee, 4 → cross),
  each in a sub-transaction. Read back by element after commit; Undo in Revit removes the whole build.
- **Terminals are connected to the duct drawn to them:** when an open duct end of the same system classification lies
  within 50 mm in plan above a terminal's free duct connector, a vertical drop of the duct's type and size is created
  and joined with an elbow. The duct must be at least its size + 50 mm above the connector, or the terminal is left
  unconnected with that reason. Terminals with no duct end above them are reported, not guessed.
- **Equipment is connected by a simple route:** for each free duct connector of a unit, the nearest open duct end of
  the same system within 3 m is reached with a few straight pieces of that duct's type and size plus elbows: a stub
  out of a sideways connector, a riser to the duct's height, then across into the duct end. The last leg jogs across
  to the duct's axis only when the jog has room for two elbows (2.5 duct sizes); otherwise it runs straight into the
  duct end at an angle, because a jog shorter than its elbows is refused by Revit (drawn ducts rarely line up with a
  family's connectors). Each route is its own transaction inside the build's transaction group (Revit reports some
  route errors only when a transaction ends), so a route Revit rejects is rolled back alone and reported; the build
  stays and Undo still removes everything.
- **Connections run one per transaction:** after the elements and duct fittings are committed, each terminal and
  equipment connection is its own transaction in the build's transaction group, because Revit reports some
  connection errors only when a transaction ends. A terminal under a duct run (not at its end) joins it with a tee.
- Not done yet: sizing from airflow, and pipes.

## D-031 HVAC design from the building: rooms → rules → designed plans → Revit — Accepted (requested by the owner, 2026-12-18)
- **Why:** the owner judged the DWG builder (D-030) not enough: it only rebuilds what someone drew. The tool must
  design the HVAC of any building whose inputs are given, large ones included. It is developed on Snowdon Towers and
  will then be tried on a blind project.
- **Input is the architectural model:** the catalog request can name `.rvt` files to link into the active (MEP)
  model, origin to origin (`ModelLinker`, one transaction per link). The catalog then carries every placed room of
  the model and its links (`RoomReader`): number, name, level and elevation, area, height, the outline (longest
  boundary loop, host coordinates) and, where a ceiling stands in the room, its height.
- **Design is a pure, explainable C# step** (`HvacDesign.HvacDesigner`, no AI, deterministic), one zone per room:
  1. The room type is the first rule whose keyword is in the room name (`DesignRules.AshraeDefaults`, shown in the
     app with its basis). Outdoor air = Rp × people + Ra × area (ASHRAE 62.1 ventilation rate procedure, Table
     6.2.2.1 values; exhaust rates from Table 6.5). Supply air = the larger of outdoor air and a cooling rate per m²,
     which is an **estimate** until loads are calculated. Stairs, lifts, shafts and outdoor spaces are not served.
     Unmatched rooms are designed as offices and say so. Supplied rooms under 12 m² get no unit of their own.
  2. Terminals on a square grid aligned with the room's longest wall, as many as the air needs at 180 L/s per
     diffuser (spacing 1.8 to 4.5 m, 600 mm off the walls). Return grilles (90 % of supply) sit between them;
     exhaust rooms get exhaust grilles instead.
  3. A unit per room, the smallest type that handles its air; more when one is not enough. Capacity is read from
     the first number of the type name as nominal tons at 189 L/s per ton — an assumption for families that carry
     no airflow. One end of the room is kept free of terminals for the unit.
  4. Ducts as a fishbone above the ceiling: a trunk from the unit between the middle terminal rows, a branch along
     each column of terminals, split where they meet; every piece sized from the air it carries (trunk 5 m/s,
     branch 4 m/s, 250 mm deep, widths in 50 mm steps). Supply 350 mm above the ceiling (room for the drop elbow),
     return/exhaust 350 mm higher. Exhaust ducts end open for a fan or shaft and the room's note says so.
- **Output reuses D-030:** one draft build plan per level, approved and sent as before (also all at once). A plan
  carries the level elevation; Revit creates a missing level there (its own transaction). Revit places, joins and
  connects exactly as for drawn plans.
- **Defaults, not customer rules:** every rate is ASHRAE 62.1 or labelled an estimate, and editable in code; no Qatar
  or customer requirement is assumed. QCS 2014 Section 22 governs HVAC in Qatar; whether and which edition of ASHRAE
  62.1 it adopts is **not yet confirmed**.
- Not done yet: load calculation, keeping ducts clear of beams and inside the ceiling void, central plant, risers
  and shafts, editing rules in the app.
- **Superseded in part by D-032:** duct sizing is now equal friction, and the rules come from the project's design
  basis instead of code.

## D-032 Standards-based design: the project's design basis, and ducts sized by equal friction — Accepted (requested by the owner, 2026-12-18)
- **Why:** the owner sells to large corporate clients; the design must rest on named standards and project inputs,
  like a consultant's, not on rules of thumb. Order of work agreed with the owner: design basis, equal-friction
  ducts, RTS loads, zoning and system choice, beam- and ceiling-void-aware routing, shafts and risers; each tried on
  Snowdon Towers.
- **Design basis per project** (`DesignBasis` entity, one per project, a JSON document with a revision that goes up
  on every save; audit `build.design-basis-saved`). Laid out like a Basis of Design: codes and standards; outdoor
  design conditions (location, latitude, elevation, 0.4 % cooling dry bulb and coincident wet bulb, daily range,
  99.6 % heating dry bulb, source); indoor conditions (default 24 °C, 50 % RH, 21 °C, ASHRAE 55 comfort range, to
  confirm with the client); envelope (wall, roof and glass U, SHGC, window-to-wall ratio); system and terminal air;
  duct criteria; space types (keywords, ASHRAE 62.1 Rp, Ra and occupancy, lighting and equipment W/m², supply rate
  until loads, exhaust). The app's **Design basis** tab edits all of it; the designer uses only the saved basis
  (or the default, revision 0, and says so).
- **Nothing site-specific is assumed:** climate and envelope start empty. Saving says what loads will still need.
  Lighting and equipment W/m² are labelled typical allowances to replace with the electrical design.
- **Ducts by equal friction** (ASHRAE Handbook—Fundamentals, Duct Design; SMACNA HVAC Systems Duct Design): each
  piece is the smallest size, in 50 mm steps, whose friction does not exceed the design rate (default 0.8 Pa/m),
  with velocity limits as the noise check (trunk 7.5, branch 5 m/s) and depth up to the basis's largest duct
  (default 400 mm, aspect ratio up to 4). Friction: Darcy–Weisbach with the Altshul–Tsal factor, galvanized steel
  (0.09 mm), standard air; rectangular ducts through Huebscher's equivalent diameter. Trunks step down after each
  branch; every piece of a run shares one centre line so the deepest sits at the run's bottom. When the depth limit
  cannot carry the air at the design friction, the size says so.
- **Cooling loads by the Radiant Time Series method** (ASHRAE Handbook—Fundamentals, nonresidential load chapter),
  `HvacDesign.CoolingLoadCalculator`, run per room when the basis is complete and Revit reported the room's exterior
  walls:
  - Outdoor temperature each hour from the 0.4 % dry bulb and the daily range (ASHRAE fraction-of-range profile).
  - Sun position and clear-sky beam and diffuse from the site's τb and τd for the design month (21st; July north,
    January south unless set). Checked against ASHRAE's published noon values for Doha (2021 data, July).
  - Sol-air temperature on each wall and the roof; conduction spread by conduction time series; glass conduction
    and solar (SHGC at normal incidence, no interior shading); people, lighting and equipment at full value every
    hour; radiant parts spread by the nonsolar or solar radiant time series. Radiant splits from Spitler, Fisher
    and Pedersen (1997).
  - **Series default to no storage** (conservative). The engineer enters the Chapter 18 series for the project; one
    cited preset, a heavy brick wall (Spitler et al. 1997, wall type 10), is offered.
  - Room supply air = max(outdoor air, sensible load ÷ (1.2072 × (room − supply temperature))). The coil load adds
    room latent and the outdoor air's sensible and latent load (psychrometrics per ASHRAE, Hyland–Wexler).
  - Not included: infiltration, schedules (diversity), interior shading, angle-dependent SHGC, heating loads.
- **Exterior walls from Revit:** the add-in reports, per room, each boundary wall of exterior function (or curtain
  wall): facing (outward normal, degrees from true north via the project's position angle), gross area over the
  room's height, and the area of windows hosted in it along the segment (all of it for curtain walls). A room is
  under the roof when no room of a higher level covers its centre. When the model has no windows at all, the basis's
  window-to-wall ratio is used.

## D-033 Zoning: rooms share an air handling unit per zone — Accepted (requested by the owner, 2026-12-18)
- **Why:** one unit per room is not how large buildings are served; consultants group rooms into zones on one air
  handling unit in a plant room, with supply and return mains along the corridor.
- **System type in the design basis:** "Air handling unit per zone" (the default) or "Air handling unit per room".
  Space types carry **Own unit** (default on for residential units): those rooms keep a unit of their own, as a flat
  has its own fan coil.
- **Zones:** per level, rooms that are not own-unit and need no more air than the largest loaded unit are grouped
  along the level, in order, until the next room would exceed that unit's capacity. Each zone gets one unit, the
  smallest loaded type that carries the zone (`AHU-<level>-<n>`), in the nearest room named mechanical, plant, AHU,
  fan room or HVAC; with none, at the end of the main, and the plan says so.
- **Mains:** along the zone's largest corridor (its terminals hang off the main), else along the median line of the
  zone's rooms; a lead from the unit, the main, and square branches to each room's run. Each piece carries the air
  beyond it and is sized by equal friction (trunk velocity on the main, branch velocity on branches). Return mains
  follow the supply; exhaust stays per room. Supply, return and exhaust sit at fixed heights per level above the
  highest ceiling of the zoned rooms (350 mm clear), one duct depth plus 100 mm apart.
- **Buildable fittings:** every leg next to an elbow or tee is at least the duct's width plus 300 mm: a room's run
  square to the main is carried out to it; a run along the main is moved off it or its start lengthened so its jog
  and take-off leave room for the fittings; take-offs keep the main's width plus 300 mm apart.
- **Revit:** each duct joint is its own transaction; a joint Revit refuses is rolled back alone and reported, and
  the rest of the level is kept. A unit's lead may be up to 4.5 m in plan.
- **Unit duty:** a unit carries the larger of its rooms' supply air and their coil load read as supply air at the
  basis convention of 400 cfm (188.8 L/s) per nominal ton; zones are grouped and units chosen on that duty.
- **Storeys:** rooms on a level within 250 mm of a level with more rooms (a stair core modelled on its own level
  20 mm up, a split finish level) are designed with that level as one storey, their heights measured from it; the
  notes list each merge. A room too narrow or L-shaped for the terminal grid gets one terminal at its point farthest
  from its walls. The add-in counts a wall (curtain or exterior type) as facade only when no other room lies on its
  far side, so glazed partitions and storage cages carry no outdoor load.
- **Standards check** (`DesignAudit`), shown beside the rooms: every room matched to a space type of the basis (a
  room no keyword matches is designed as an office and fails this check, so a model in another language or naming
  scheme is caught, not silently designed as offices); ASHRAE 62.1 §6.2.2 breathing-zone outdoor air per
  room; Table 6.5 exhaust; equal friction and velocity limits per duct piece (from the flow each piece was sized
  for); unit air and nominal cooling against the rooms served; ducts below the floor above (the rooms' height from
  Revit) and inside the ceiling void when the basis gives one. Listed as not checked: 62.1 §6.2.5 multiple-zone
  correction, beams and columns, fan static pressure, diffuser throw and noise, fire and smoke dampers.
- Not included: ASHRAE 62.1 multiple-zone outdoor air correction (system ventilation efficiency), zoning by
  orientation or schedule, fan static pressure.


## D-034 Physical fit: ducts under the beams and the floor above — Accepted (requested by the owner, 2026-12-18)

- **Inputs:** the add-in reads every beam (structural framing with a straight location line) of the model and of its
  linked models, in host coordinates: centre line, soffit, top and width. The architectural and structural models are
  linked together from the "Design from building" tab (paths separated by `;`). The catalog schema gains an optional
  `beams` array.
- **Space above the ceiling:** per level, the highest a duct top may reach is the lowest of: the floor above (the rooms'
  height from Revit, less 50 mm), the soffit of any beam over the level's served rooms (less 50 mm) and the ceiling
  void of the design basis. Ducts run in layers (supply, return, and exhaust where a room has exhaust) with the
  terminal drop below and 100 mm between layers; the depth that fits becomes the level's duct depth limit and equal
  friction widens the ducts (up to 8:1 instead of the usual 4:1) to carry the same air. When not even 150 mm deep
  ducts fit, the ducts keep their design-basis size, so friction and velocity still hold, and the level's notes and
  the clash checks state the space they need: undersized ducts would only hide the clash. Risers (in a shaft, not a
  ceiling void) may be up to 1000 mm deep, and every piece between a riser and a level's ducts is sized as a main.
- **Typical structure:** ducts are fitted under the typical beam soffit over the level's rooms (the soffit that a
  quarter of the beam length sits below), not the deepest beam; deeper beams (transfer beams, girders) are listed by
  the clash check for local coordination. Rooms with no ceiling in the model get an assumed ceiling lowered in 100 mm
  steps, not below 2400 mm, until the ducts fit, and the level's notes say so. Exhaust runs in the return layer (a
  room has return grilles or exhaust, never both), so two layers are fitted.
- **Check:** every duct piece is tested against every beam it passes under (plan overlap of duct and beam widths, duct
  top above the soffit); the standards check lists the clashes, or "not checked" when no beams were read.
- Not included: penetrations through beams (sleeves need the structural engineer), columns, sprinkler mains and cable
  trays, and routing around a clash in plan; ducts only get shallower.

## D-035 Shafts and risers: outdoor air from a roof FAHU, exhaust to a roof fan — Accepted (requested by the owner, 2026-12-18)

- **When:** served rooms on more than one level. One riser stack serves the building.
- **Where:** in a room named as a shaft or riser (`SHAFT`, `RISER`, `DUCT`), the one found at the same place on the most
  levels; else just outside the stair or lift core nearest the middle of the served rooms, 600 mm clear, with a note
  that the architect must give the risers a shaft there; else the middle of the served rooms.
- **Outdoor air:** a fresh air handling unit (FAHU-1, the smallest loaded unit type that carries all the outdoor air)
  on the roof; an outdoor air riser down to every level; on each level a branch from the riser to each unit with the
  unit's outdoor air (ASHRAE 62.1 Vbz of the rooms it serves), in the layer above supply, return and exhaust. The
  ducts carry the mark `OA`; the add-in leaves them out of unit connections because the unit families have no
  outdoor air connector, so each branch ends at its unit.
- **Exhaust:** each room's exhaust duct is collected on its level by a main to the exhaust riser at the exhaust
  ducts' height; the riser rises to an exhaust fan on the roof (the first loaded Mechanical Equipment family with
  "fan" and not "coil" in its name), or ends open at the roof with a note when none is loaded.
- **Sizing:** each storey's riser piece by equal friction for the air of every level below it (outdoor air: the levels
  it feeds; exhaust: the levels it collects), velocity limit of trunks, aspect ratio at most 2:1, at least the basis
  duct depth or 500 mm. A riser is one vertical duct per storey (contract field `topOffsetMm`).
- Not included: chilled water risers and a central plant (the units are air-cooled DX as loaded), shaft size and
  fire rating, dampers at floor penetrations, the FAHU's own psychrometric selection (energy recovery, pre-cooling),
  and pressure drop up the risers to the fan.
---

## Open items carried from master context §18
- PDF library (later), after licence/compatibility checks. XLSX/CSV and DOCX: decided in D-023. JSON Schema: D-011.
- Revit communication mechanism beyond JSON packages in the project workspace (M6).
- Exact domain relationships: initial ones decided in M1 (D-018, D-020, D-021); later concepts per milestone.
- Future AI provider integration, customer configuration model, multi-user/PostgreSQL migration strategy.
- Qatar prospect requirements: **none captured. Do not infer.**
- Source hosting: `github.com/corefinitytech/Corefinity.Engineering` is the remote; commits are pushed by the owner.
