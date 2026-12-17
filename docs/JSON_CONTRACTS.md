# JSON Contracts

Versioned contracts between Corefinity and anything outside it (master specification §9). Every contract is a JSON
object with a `header`, uses camelCase member names and kebab-case enum values, and is read strictly: unknown
members, missing required members and nulls where a value is required are errors (`ContractJson`, D-012).

Schemas: `schemas/` (draft 2020-12), embedded into `Corefinity.AI.Contracts`. C# types: `Corefinity.AI.Contracts`.

## Common header

| Field | Type | Rule |
|---|---|---|
| `contractType` | string | Fixed per family, e.g. `corefinity.observation-package`. |
| `schemaVersion` | string | `MAJOR.MINOR`. A reader of X.Y accepts X.0 … X.Y. |
| `packageId` | uuid | Unique per package. |
| `projectId` | uuid | Must equal the project the package is imported into. |
| `createdAtUtc` | date-time | UTC (`Z` or `+00:00`). |

## The manual AI exchange (M4)

```text
Desktop ──export──► extraction-request.json ──(user hands it to an AI model)──► observation-package.json ──import──► Desktop
```

The application never calls an AI service. The user decides where the request goes (§13).

### `corefinity.extraction-request` 1.0 (written by Corefinity)

| Field | Meaning |
|---|---|
| `instructions` | Generic instructions: report only stated values, cite every location, never infer or convert. |
| `response` | `contractType`, `schemaVersion` and the full `jsonSchema` the answer must satisfy. |
| `documents[]` | `alias` (`D1`, `D2`, …), `documentRevisionId`, `title`, `fileName`, `revisionNumber`, `revisionLabel`, `contentSha256`. |
| `sources[]` | One per extracted location: `document` (alias), `location` (location key), `kind`, `context` (column header or heading path), `text`. |

### `corefinity.observation-package` 1.0 (read by Corefinity)

| Field | Meaning |
|---|---|
| `requestId` | Optional: the request's `packageId`. |
| `producer` | `kind` (`ai` / `rule` / `manual`), `name`, optional `version`. Recorded, never trusted. |
| `documents[]` | `alias` + `contentSha256`. The hash must match a revision already imported **and extracted** in the project. |
| `observations[]` | `entityTag`, `attributeKey` (`^[a-z][a-z0-9._-]*$`), `value`, `sources[]` (1–20 × `{document, location}`), optional `entityCategory`, `entityType`, `confidence` (0–1), `note`. |
| `value` | `{ "kind": "number", "number": 5000, "unit": "L/s" }`, `{ "kind": "text", "text": "…" }` or `{ "kind": "boolean", "boolean": true }`. Only the member of its kind is set. |

Location keys (exactly as listed in the request): `Equipment!D2` (worksheet cell), `D2` (CSV cell), `P12`
(paragraph 12), `T1.R2C3` (table 1, row 2, column 3).

Example:

```json
{
  "header": {
    "contractType": "corefinity.observation-package",
    "schemaVersion": "1.0",
    "packageId": "0f8a3c2e-6d1b-4c55-9a7e-2b9f0d4e1a11",
    "projectId": "<the project's id, as given in the request>",
    "createdAtUtc": "2026-12-16T10:00:00Z"
  },
  "requestId": "<the request's packageId>",
  "producer": { "kind": "ai", "name": "Example model", "version": null },
  "documents": [
    { "alias": "D1", "contentSha256": "<from the request>" },
    { "alias": "D2", "contentSha256": "<from the request>" }
  ],
  "observations": [
    {
      "entityTag": "AHU-01", "entityCategory": "Air Handling Unit", "entityType": null,
      "attributeKey": "airflow",
      "value": { "kind": "number", "text": null, "number": 5000, "unit": "L/s", "boolean": null },
      "sources": [ { "document": "D1", "location": "D2" } ],
      "confidence": 0.95, "note": null
    },
    {
      "entityTag": "AHU-01", "entityCategory": "Air Handling Unit", "entityType": null,
      "attributeKey": "airflow",
      "value": { "kind": "number", "text": null, "number": 5500, "unit": "L/s", "boolean": null },
      "sources": [ { "document": "D2", "location": "P5" } ],
      "confidence": 0.9, "note": "Specification section 3.1"
    }
  ]
}
```

### Import checks, in order

1. Size ≤ 20 MB; UTF-8 (a BOM is allowed).
2. JSON Schema validation (D-011). Up to 100 errors are reported with their JSON pointer.
3. Strict deserialization into the C# contract.
4. Header: contract type, readable schema version, ids, UTC time; `projectId` = the open project.
5. Not already accepted in this project (same `packageId`).
6. Each document hash resolves to an extracted revision in the project; aliases are unique.
7. Each observation: tag and attribute key follow the domain rules; the value is consistent with its kind; every
   cited alias is listed and every location key exists in that revision.

Any failure rejects the **whole** package; nothing from it is stored except the `ContractImport` record with the
reasons, and an audit event. On success: one `Observation` per item, one `Interpretation` per distinct
(tag, attribute, value), status `Proposed`. No engineering entity is created or changed (D-024).

## Revit exchange (M6–M7, D-026)

C# records in `Corefinity.Contracts.Revit`; schemas in `schemas/revit/`, embedded in `Corefinity.Contracts`. The
desktop validates every incoming package against its schema and then deserializes it strictly. The add-in, which
cannot carry a schema library into Revit, deserializes strictly and validates the header.

| Contract | Direction | Purpose |
|---|---|---|
| `corefinity.revit-snapshot-request` 1.0 | desktop → Revit | Export the active model's identity and the elements of the listed `BuiltInCategory` names. |
| `corefinity.revit-model-snapshot` 1.0 | Revit → desktop | Model identity (`Document.CreationGUID`, title, path, workshared, `DocumentVersion` GUID and number of saves), Revit build, and each element's `UniqueId`, `ElementId`, category, family, type, Mark and instance parameters (name, storage, value as displayed, read-only, shared, built-in). |
| `corefinity.revit-operation-package` 1.0 | desktop → Revit | Approved text-parameter changes for one model: element `UniqueId`, expected Mark, parameter name, expected previous value, new value. |
| `corefinity.revit-execution-result` 1.0 | Revit → desktop | Package outcome (`completed`, `rejected`, `failed`, `partially-completed`) and per operation (`completed`, `stale`, `blocked`, `not-attempted`, `failed`) with the values read before and after. |
| `corefinity.revit-show-elements-request` 1.0 | Desktop → Revit | Select and zoom to elements (by UniqueId) of the target model. Read-only; ignored unless that model is the active document (D-029). |
| `corefinity.revit-catalog-request` 1.0 | desktop → Revit | Ask for the active model's catalog (D-030). Read-only. |
| `corefinity.revit-model-catalog` 1.0 | Revit → desktop | Model identity, levels (name, elevation mm), Mechanical Equipment and Air Terminal family types with placement type, duct types with shape, duct system types. |
| `corefinity.revit-build-package` 1.0 | desktop → Revit | An approved build plan for one model and level: per item id, kind (`equipment`, `air-terminal`, `duct`), Mark, family/type or duct type and system, position in mm from the model's internal origin (start and end for ducts), height above the level, rotation, size. 1–2000 items. |
| `corefinity.revit-build-result` 1.0 | Revit → desktop | Package outcome and per item: built, element `UniqueId`, message. |

Files are named `<type>-<packageId>.json` and written to a temporary name, then renamed. Handled files are moved
aside (`to-revit/processed`, `from-revit/imported`, `from-revit/rejected`), never deleted. Responses for another
project stay in the folder until that project is opened.

An execution result is accepted only when every operation it lists was sent in the named package; a result id is
imported once. Operations the result does not mention are marked Failed (D-027).

## Planned contract families

Project manifest, entity resolution proposal, requirement package and conflict report (§9) are designed with the
milestone that first needs them, not before.
