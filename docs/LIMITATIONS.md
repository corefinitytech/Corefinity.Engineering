# Prototype limitations

This is a prototype vertical slice (master specification §15), not production-ready engineering automation. As of
Milestone 8:

## Not yet verified
- **Revit (verified 2026-12-17 in Revit 2026.0, 26.0.4.409).** The add-in loads with Revit and answers requests
  with no clicks. On a copy of the Autodesk HVAC sample model it read 37 Mechanical Equipment elements, and an
  approved change (AHU-01 `CF_Airflow` = "5000 L/s") was committed in a transaction, read back and shown as Completed.
  Not yet tried in Revit: a workshared model, and the failure paths (stale value, deleted element, model closed), which
  are covered only by automated tests.
- **Desktop UI (clicked through 2026-12-17).** Every page was used end to end against a separate test database:
  project, document import, AI request export and answer import, conflict confirmation, missing information, Revit
  snapshot, linking, mapping, operation approval, sending and receiving the result.
- **CI.** Green on GitHub Actions (Windows runner: restore, format check, build, 294 tests). One earlier run of the
  same tests failed and its log was not available; the next run passed, so a flaky test cannot be ruled out. Failing
  tests are now reported as annotations.

- **HVAC builder (D-030).** Verified once in Revit 2026 on a test model (29 of 29 built, fittings joined). Also run on
  a new project from Revit's Metric template with its default families and rectangular ducts. Not yet tried: a DXF
  file, a drawing in another unit, a large drawing, a model where a family is missing (covered by the add-in's
  precheck, not tried in Revit).

## Scope limits (by design for the MVP)
- Inputs: CSV, XLSX and DOCX for engineering data (D-023); DWG/DXF plans for the HVAC builder only (D-030). No PDF,
  IFC or images.
- HVAC builder: families must already be loaded in the model; terminals are connected to ducts only where a drawn
  duct ends right above them or runs straight over them; equipment is connected only to an open duct end of its system within 3 m, by a simple
  stub, riser and last leg (no clash avoidance, no transitions between sizes); duct sizes come from the rule, not from airflow;
  plan-view geometry only (one level, a single height per rule); drawing curves (arcs, bulges) are read as straight
  segments.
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
- HVAC design (D-031, D-032): cooling loads use RTS only when the design basis is complete; otherwise supply air
  is the space type's rate per m². The RTS series default to no thermal storage (conservative) until the engineer
  enters the Chapter 18 series; no infiltration, schedules, shading or heating loads; true north relies on the
  model's project position; equipment capacity is read
  from type names as nominal tons; ducts are fitted under beams and the floor above by making them shallower
  (D-034), never rerouted, and columns are not read; duct pressure drop is not summed to a fan static
  pressure; exhaust ducts end open. Zoning (D-033) groups rooms along each level by capacity only (not by orientation
  or use schedule), finds plant rooms by name, and does not apply the ASHRAE 62.1 multiple-zone outdoor air
  correction; mains and room runs share one height, so they are not checked for crossings; risers (D-035) are placed
  by room names and the core, with no shaft size, fire rating or central (chilled water) plant; outdoor air branches end
  at their unit; per-room units in rooms of more than two units have middle units that may not connect.
- No customer requirements are captured. The Qatar prospect's needs are unknown and nothing here is based on them.
