# Security and Data Ownership

*Reflects the code as of Milestone 4. Requirements from master context §13.*

## Where data lives

| Data | Location | Notes |
|---|---|---|
| Database | `<data root>\corefinity.db` (SQLite) | Default data root `%LOCALAPPDATA%\Corefinity\Engineering`, per Windows user. |
| Imported files | `<data root>\Projects\{projectId}\documents\{documentId}\r{NNN}\{file}` | Corefinity's own copy, set read-only. Originals are never modified or referenced in place. |
| Logs | `<data root>\Logs\corefinity-YYYYMMDD.log` | Rolling daily, 30 files, 20 MB each. |

Nothing is sent over the network. No component uploads project files, and there is no AI provider integration.
AI exchange works through files the engineer chooses to hand over and import manually (M4):

- "Export AI extraction request" writes a JSON file containing the **extracted text** of the latest extracted
  revision of every document in the project, to a location the user picks. It is audited. The user is responsible
  for only giving it to an AI service their organisation permits for that project's data.
- "Import observation package" reads a JSON file (max 20 MB, UTF-8). It is validated against the published schema,
  then strictly deserialized, then checked against the project (project id, document hashes, location keys, domain
  rules). Any error rejects the whole file; the rejection and its reasons are recorded. Accepted values are only
  proposals.

## Input files

Every import goes through `IDocumentFileStore.InspectAsync` and `DocumentFormats.CheckSignature`:

- Absolute paths only; the file must exist and must not be a symbolic link or junction.
- Size limit `Corefinity:Storage:MaxImportSizeMegabytes` (default 200 MB, validated 1–4096 at startup).
- Content must match the extension: XLSX/DOCX must be ZIP packages, PDF must start with `%PDF-`, CSV must not
  contain NUL bytes. This catches renamed or corrupt files; it is not malware scanning.
- The SHA-256 is computed on inspection and verified again on the stored copy, so a file that changes during import
  is rejected.

## Safe storage and naming

- Stored names are sanitised: invalid characters and control characters replaced, Windows device names (`CON`,
  `NUL`, …) prefixed, length capped. Directories use ids, never user text.
- Storage references are relative; resolving one outside the projects folder throws.
- Files are written with `CreateNew` in a per-revision folder, so an existing file is never overwritten.
- If the database transaction fails, the copied file is deleted (no orphaned files).

## Integrity and audit

- Document revisions, source references and audit events cannot be modified or deleted through the application:
  the domain has no API for it and `CorefinityDbContext.SaveChanges` rejects such changes.
- Audit events record the Windows account (`DOMAIN\user`), UTC time, event type, subject and a summary with the
  relevant values (for imports: file name and SHA-256). The account is recorded for traceability; it is **not**
  authentication. There are no user roles yet.
- The SQLite file itself is not encrypted or tamper-proof: anyone with access to the Windows profile can edit it.
  Encryption and access control are future work when requirements justify them (§13).

## Secrets and configuration

- No secrets exist yet. `appsettings.Local.json` (git-ignored) is for machine-specific overrides.
- Future provider credentials must use Windows Credential Manager / DPAPI or user secrets, never `appsettings.json`
  or source control.

## Execution

- Corefinity never executes scripts, macros or code from imported files or AI responses (§4.6). Contract packages
  are data only; schemas are embedded in the application and never fetched from the network.
- XLSX/DOCX are read as data with the Open XML SDK (M3); macros and external links are not evaluated.

## Customer data

- No customer data in this repository. `samples/` contains only synthetic files written for testing.
- The Qatar prospect's requirements are not captured; nothing in the code assumes them.

## Revit exchange folder (M6, D-026)

- Local folder only (`%LOCALAPPDATA%\Corefinity\Engineering\Exchange`), readable by the Windows user. Nothing is
  sent over a network. Packages contain model element data and parameter values: treat the folder like the database.
- The desktop validates every response against its JSON Schema before reading it, refuses files over 64 MB, and
  ignores file names containing folders. The add-in refuses requests over 20 MB and handles only the two request
  types it knows; it never executes code or scripts from a package.
- The add-in changes a model only from an operation package (M7), only text project/shared parameters, only after
  all preconditions pass on the live model, inside one transaction.
