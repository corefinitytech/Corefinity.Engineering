# JSON Schemas

Versioned JSON Schemas (draft 2020-12) for Corefinity contracts (master specification §9). One folder per contract
family; file name `<contract>.<MAJOR>.<MINOR>.schema.json`. The files here are the single source: the build embeds
them into `Corefinity.AI.Contracts`, and the application validates every incoming package against them.

| Contract type | Version | Schema | Direction |
|---|---|---|---|
| `corefinity.extraction-request` | 1.0 | `extraction/extraction-request.1.0.schema.json` | Written by the desktop app for an AI model or a person. |
| `corefinity.observation-package` | 1.0 | `observations/observation-package.1.0.schema.json` | Read by the desktop app. |

Rules (D-012): a MAJOR change is breaking; a MINOR change is additive. Schemas are self-contained (no external
`$ref`). See `docs/JSON_CONTRACTS.md` for field meanings, examples and the import checks beyond the schema.
