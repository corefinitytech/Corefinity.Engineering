# Prototype limitations

This is a prototype vertical slice (master specification §15), not production-ready engineering automation. As of
Milestone 8:

## Not yet verified
- **Revit.** The add-in compiles against the installed Revit 2026.0 API, and its rules (`OperationPreconditions`)
  are unit-tested, but it has **never been loaded or run inside Revit**: the ribbon, folder watcher, snapshot
  reader, transaction, failure handling and read-back are unproven. Follow REVIT_INTEGRATION.md, "Manual test".
- **Desktop UI.** Every use case behind the UI is covered by workflow tests against a real SQLite database, and the
  app starts and migrates its database, but the pages have not been clicked through end to end by a person.
- **CI.** The GitHub Actions workflow has not run on these commits (they have not been pushed yet).

## Scope limits (by design for the MVP)
- Inputs: CSV, XLSX and DOCX only. No PDF, DWG, IFC or images (D-023).
- The AI step is manual: the app exports a request and imports a validated answer; it calls no AI service (D-024).
  The demonstration answer is hand-written.
- Conflicts are exact disagreements of the same attribute of the same tag. Values are compared as written, with no
  unit conversion (D-020, D-025).
- Missing information is a simple, explainable peer rule (D-028); it does not know what a specification requires.
- Revit: one category per snapshot by default (Mechanical Equipment), instance parameters only, element matching by
  Mark = tag or by hand (D-026). Only text project/shared parameters can be written; no geometry, families, types or
  built-in parameters (D-027).
- Communication is a local exchange folder; Revit must be running with the model open. No queueing in Revit.
- Single user, local SQLite. No permissions or roles; the Windows user name is recorded as the actor.

## Known gaps
- An operation that is sent but never answered stays Executing until an engineer sets it aside.
- Large models: snapshots stop at 20,000 elements; packages at 500 operations.
- The add-in targets .NET 8 for Revit 2026.0; Revit 2026.5.1 and later move to .NET 10 (REVIT_INTEGRATION.md).
- No customer requirements are captured. The Qatar prospect's needs are unknown and nothing here is based on them.
