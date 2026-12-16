# Implementation Plan

Milestones from master context §16. Every milestone must compile, be tested and meet explicit acceptance criteria.
No milestone is skipped to make the product look more complete.

## Milestone 0 — Foundation ✅ (2026-12-15)

Delivered:
- Repository, `Corefinity.Engineering.sln` (8 src + 4 test projects) and `Corefinity.Revit.sln`.
- .NET 10 configuration (`global.json`, `Directory.Build.props`, central packages, analyzers, formatting).
- Dependency rules enforced by `Corefinity.Architecture.Tests`.
- DI + configuration + logging via the generic host in Desktop. Validated storage options.
- Contract header, schema versioning and strict JSON settings (the base every contract family will use).
- Revit add-in project with configurable, non-faked API references and a clear failure without Revit.
- Docs: README, ARCHITECTURE, PRODUCT_SCOPE, IMPLEMENTATION_PLAN, DECISIONS, REVIT_INTEGRATION. CI workflow (Windows).

Verified in a Linux container (no Windows, no Revit): standalone solution Release build with 0 warnings / 0 errors
(including WPF compilation via `EnableWindowsTargeting`); 63/63 tests pass; `dotnet format --verify-no-changes` clean;
Revit solution fails with CFREVIT001 as designed.

Not verified: launching the WPF app (needs Windows); the CI workflow (no remote yet); the add-in against real
Revit assemblies.

Not created yet, by design: `Corefinity.Domain.Tests`, `Corefinity.DocumentProcessing.Tests`,
`Corefinity.OperationEngine.Tests` (created with the first code they test, in M1/M3/M7), and docs `DATA_MODEL.md`,
`JSON_CONTRACTS.md` and `SECURITY.md` (M1/M4/M2).

## Milestone 1 — Domain and persistence ✅ (2026-12-15)

Delivered:
- Domain: `Project` (+ `ProjectCode`), `Document`/`DocumentRevision` (+ `ContentHash`, `DocumentFormat`,
  `RevisionProcessingStatus`), `SourceReference` hierarchy (spreadsheet cell, document paragraph, document table
  cell), `EngineeringEntity` (+ `EntityTag`, `AttributeKey`, `AttributeValue`, `AttributeEntry`). Strongly typed ids.
- Infrastructure: `CorefinityDbContext`, entity configurations, generic id converter, save-time guards for revision
  and source-reference immutability, `InitialCreate` migration, design-time factory, `IDatabaseInitializer`.
- Local `dotnet-ef` tool manifest. New `Corefinity.Domain.Tests`; real-SQLite persistence tests.
- Decisions D-015 (updated), D-018 – D-021. `DATA_MODEL.md`.
- Fixed: architecture test failing since the Revit 2026.0 build change (add-in `UseWPF`), see D-015.

Verified on Windows (.NET SDK 10.0.302): Release build 0 warnings; 127/127 tests; `dotnet format` clean.

## Milestone 2 — Desktop project management ✅ (2026-12-15)

Delivered:
- Application: `IProjectService` (create, list, update, archive, reactivate, history), `IDocumentService`
  (register document, import revision, list), repository/unit-of-work/file-store/current-user abstractions,
  `DocumentFormats` (extension mapping + content signature check), application error types.
- Domain: `AuditEvent` (append-only). Migration `AddAuditEvents`.
- Infrastructure: repositories, `LocalDocumentFileStore` (hash-verified, read-only, never-overwrite storage),
  `WindowsCurrentUser`, Serilog rolling file logs, storage size limit option.
- Desktop: WPF shell with navigation (Projects, Documents), open-project context, project create/open/archive,
  project history, document registration and revision import with revision list and hashes. CommunityToolkit.Mvvm.
- Tests: application workflows against the real composition (temp data root, real SQLite file, fake clock).
- Docs: `SECURITY.md`; decisions D-008, D-009, D-016, D-017, D-022.

Verified: Release build 0 warnings; all tests pass; `dotnet format` clean; the desktop app starts, applies
migrations and writes filtered file logs. Not verified by automation: clicking through the WPF screens.

## Milestone 3 — Document ingestion (CSV, XLSX, DOCX) ✅ (2026-12-16)

Delivered:
- Contracts: `Extraction` — `IDocumentExtractor`, the format-neutral `ExtractedContent` result (tables, rows, cells,
  paragraphs with heading paths, warnings), `DocumentExtractionException`, `ExtractionLimits`.
- DocumentProcessing: `CsvExtractor` (RFC 4180, in-house; BOM/UTF-8 with Latin-1 fallback warning; `,` `;` tab
  detection), `XlsxExtractor` and `DocxExtractor` on `DocumentFormat.OpenXml` 3.5.1 (MIT). Read-only, never
  evaluate formulas or macros, never follow external links; anything not read is reported as a warning.
- Application: `IExtractionService` (extract a revision; list its source references with paging). Revisions move
  to Extracted / Failed / NotSupported with a stored message and an audit event. Extracted is final; Failed and
  NotSupported may be retried.
- Desktop: extraction runs automatically after each import; "Extract selected revision" retries; a source
  reference grid shows every cell/paragraph read with its exact location and column header.
- `tools/Corefinity.SampleGenerator` writes the synthetic samples (`samples/`), also used by tests.
- Tests: new `Corefinity.DocumentProcessing.Tests` (CSV edge cases, XLSX, DOCX, the committed samples);
  extraction workflows against the real composition (CSV, XLSX, DOCX, PDF not supported, corrupt file, retry,
  paging, audit). Decision D-023.

Verified on Windows: Release build 0 warnings; 170/170 tests; `dotnet format` clean.
Limitations: PDF, scanned documents and drawings are stored but not interpreted. XLSX formulas are read from their
cached value only (a formula never calculated by Excel yields a warning, not a value). Merged cells are reported,
not expanded. Extraction finds *where text is*; deciding what it *means* (tags, attributes) is M4.

## Milestone 4 — AI contracts and engineering data ✅ (2026-12-16)

Delivered:
- Contracts (`Corefinity.AI.Contracts`): `corefinity.extraction-request` 1.0 and `corefinity.observation-package`
  1.0, with JSON Schemas (draft 2020-12) in `schemas/`, embedded into the assembly. See `docs/JSON_CONTRACTS.md`.
- Schema validation: `LateApexEarlySpeed.Json.Schema` 5.0.1 (BSD-3-Clause) behind `IJsonSchemaValidator` (D-011).
- Domain: `ContractImport`, `Observation`, `Interpretation` (D-024); `SourceReference.LocationKey`.
  Migration `AddObservationsAndInterpretations` (backfills location keys of earlier extractions).
- Application: `IObservationPackageService` — export a request for the latest extracted revisions; import a package
  through schema → strict deserialization → header → project/document/location/domain checks; all-or-nothing;
  every import recorded and audited; identical claims merged into one interpretation; list interpretations with
  their sources and producers.
- Desktop: "Engineering Data" page (export request, import package, interpretations with sources, import history).
- Tests: observation/interpretation rules, location keys, migration backfill, export/import workflows (valid,
  duplicate, wrong project, schema violation, malformed JSON, unknown document/location, invalid tag).

Limitations: one contract family pair; no automatic AI call (by design, §9). Interpretations are listed but not yet
reviewable (M5). Attribute keys are whatever the producer chose; there is no per-customer attribute catalogue yet,
so "airflow" and "supply-airflow" are different keys until one exists.

## Milestone 5 — Conflicts and review ✅ (2026-12-16)

Delivered:
- Domain: `Conflict` (open/resolved, competing interpretations, resolution, note) and `ConflictDetector` (D-025).
  Migration `AddConflicts`.
- Application: conflicts detected on every accepted import; `IReviewService` — confirm a value (supersedes the
  others, resolves the conflict, writes the entity attribute), reject a value, leave a conflict unresolved with a
  note, list conflicts with full provenance, list confirmed entities with the accepted value behind each attribute.
  Every action audited.
- Desktop: "Conflicts and Reviews" page (competing values side by side with sources; confirm / reject / note,
  confirmation dialog before a value is set); "Engineering Data" gains review buttons and a "Confirmed entities"
  tab with provenance.
- Tests: conflict rules (units not converted, rejected values ignored, membership, finality) and review workflows on
  the sample documents (detect, confirm, reject, note, agreeing proposals, new disagreement after confirmation).

Limitations: no per-customer list of fields to compare (all keys are compared); no tolerance for numbers
(5000 and 5000.5 conflict); missing values are not yet reported (M8). Single user: the reviewer is the Windows
account.

## Milestone 6 — Revit integration ✅ (2026-12-16; not yet run inside Revit)

Delivered:
- Contracts: Revit exchange records and four JSON Schemas (`schemas/revit`), `RevitExchangeFolder` (atomic writes),
  `OperationPreconditions` (pure §12 checks shared with M7). Contracts embeds the Revit schemas.
- Add-in (`Corefinity.Revit.sln`): `CorefinityApplication` (ribbon tab "Corefinity": *Process requests*, *Model
  identity*), exchange watcher → `ExternalEvent` → `ExchangeProcessor` on the API thread, `ModelIdentityReader`,
  `SnapshotReader` (read-only, no transaction), `.addin` manifest and `tools/Install-RevitAddin.ps1`. Compiled against
  the installed Revit 2026.0 `RevitAPI.dll`/`RevitAPIUI.dll`, which confirms every API member used exists.
- Domain: `RevitModel`, `ModelSnapshot`/`SnapshotElement`/`SnapshotParameter`, `ModelReference`. Migration
  `AddRevitModels`.
- OperationEngine: `ElementMatcher`. Application: `IRevitIntegrationService` (request snapshot, receive responses,
  list models/elements/links, link suggested, link manually, unlink), `IRevitExchange`.
- Desktop: "Revit Model" page.
- Tests: preconditions, exchange helpers and schemas (Contracts.Tests), model/snapshot/link rules (Domain.Tests),
  matcher (new OperationEngine.Tests), workflows with a simulated add-in writing real packages (Infrastructure.Tests).

Limitations: the add-in has not been loaded in Revit; the folder watcher, ribbon, snapshot reader and transaction code
are verified only by compilation. Snapshots read instance parameters of the requested categories only.

## Milestone 7 — Approved operations into Revit ✅ (2026-12-16; not yet run inside Revit)

Delivered:
- Domain (`Corefinity.Domain.Operations`): `ParameterMapping` (attribute → Revit text parameter, unique per project;
  Mark refused), `ModelOperation` with the §12 lifecycle (Proposed → Validated → Approved → Executing → Reconciled →
  Completed, plus Rejected, Blocked, Stale, Failed, PartiallyCompleted, RequiresReview) and a SHA-256 fingerprint of its
  content that the approval records, `ExecutionRecord` (immutable, per package, values before/after per operation).
  Migration `AddOperations`.
- OperationEngine: `OperationPlanner.Plan` (confirmed values × active links × mappings × latest snapshot → proposals
  only where a writable text parameter differs; a note for every attribute it cannot write) and
  `CheckStillCurrent` (re-checked before sending against the newest snapshot).
- Application: `IOperationService` (mappings, prepare, approve, reject, send approved, set aside, history) and
  `ExecutionResultHandler`, the M6 `IRevitResponseHandler` hook: schema validation, matching to the sent package,
  idempotent per result id, reconciliation.
- Add-in: unchanged from M6; it already executes `revit-operation-package` (one transaction, all preconditions first,
  read-back).
- Desktop: "Model Operations" page (operations with target, previous and new value, source; approval dialog showing all
  of them; parameter mappings; execution history).
- Tests: lifecycle (Domain.Tests), planner (OperationEngine.Tests), workflows with a simulated add-in that runs the
  shared `OperationPreconditions` on real packages: completed, stale in Revit, blocked by identity, stale before
  sending, read-back mismatch, rejected never sent, duplicate result, set aside.

Limitations: only text parameters (D-027); the add-in's execution path has not run inside Revit.

## Milestone 8 — Demonstration and hardening ✅ (2026-12-16; demonstration not yet recorded)

Delivered:
- Demonstration dataset: `samples/ai-responses/demo-observation-package.template.json` (hand-written answer, 20
  observations citing the sample files by content hash) and `SampleGenerator answer`, which binds it to a request
  exported from the app. Sample CSV line endings fixed in `.gitattributes` so its hash is the same on every checkout.
- Missing information detection (`OperationEngine.Validation.MissingInformationDetector`, D-028), shown on the
  Conflicts and Reviews page.
- Tests: the whole §15 slice with the dataset (`DemonstrationTests`); stale model state (in Revit and in a newer
  snapshot, deleted element); invalid operations and mappings; Revit failures (transaction failure, model not open,
  malformed and foreign results).
- Docs: DEMONSTRATION.md (script), LIMITATIONS.md.

Not done: recording the demonstration, which needs the add-in run in Revit and the UI clicked through by a person.
