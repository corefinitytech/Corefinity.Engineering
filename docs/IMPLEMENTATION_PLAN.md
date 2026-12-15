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

## Milestone 1 — Domain and persistence (next)

Scope:
1. Domain: `Project`, `Document`, `DocumentRevision` (immutable, content hash, never overwritten), `SourceReference`
   (extensible per format: spreadsheet cell, PDF page, DOCX paragraph, …), initial `EngineeringEntity` with common
   identity/classification and a typed-attribute strategy. Strongly typed identifiers. Domain invariants with tests.
2. Decide and record: identifier strategy, typed-attribute storage (D-0xx), revision/hash rules.
3. Infrastructure: EF Core 10 + SQLite (`Microsoft.EntityFrameworkCore.Sqlite`, licence/version check first),
   `DbContext`, entity configurations, provider-specific settings kept in Infrastructure (PostgreSQL-ready).
4. Initial migration committed under `Infrastructure/Persistence/Migrations`. Design-time factory so migrations
   don't need the WPF host.
5. Repositories / unit of work only where use cases need them. Application abstractions for persistence.
6. Tests: new `Corefinity.Domain.Tests`. Infrastructure tests against real SQLite (file or in-memory connection,
   not the EF in-memory provider) covering relationships, revision immutability and round-trips.
7. Docs: `DATA_MODEL.md`, DECISIONS updates.

Acceptance: projects, documents, revisions and source references persist and reload correctly in SQLite; a new
revision never overwrites a previous one; architecture tests still pass (Domain has no EF dependency); 0 warnings.

## Milestone 2 — Desktop project management
WPF shell, navigation, project create/select, document registration; MVVM toolkit (D-008) and file logging (D-009)
decisions; `SECURITY.md`.

## Milestones 3–8
Document ingestion (CSV/XLSX, DOCX), AI contracts and engineering data, conflicts and review, Revit integration,
operations, demonstration and hardening. See master context §16.
