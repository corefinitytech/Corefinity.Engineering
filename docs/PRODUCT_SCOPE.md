# Product Scope

Source of truth: the master project context (v1.0), *Corefinity Engineering Workflow Intelligence — Master
Project Context & Technical Specification*. This file summarises it for contributors. If the two disagree,
the master context wins until a change is recorded in [DECISIONS.md](DECISIONS.md).

## What the product is

A standalone, local-first Windows desktop environment for engineering project information:

1. Register project inputs (schedules, specifications, PDFs, drawings, models) as documents with immutable revisions.
2. Extract structured information through per-format adapters, keeping provenance (document, revision, page/sheet/row/cell).
3. Use AI only as an **interpreter**, exchanged through versioned JSON contracts. Never as source of truth.
4. Represent observations, interpretations, requirements, entities, systems and conflicts in a discipline-neutral model.
5. Let engineers review uncertainty and conflicts, and confirm or reject information.
6. Plan operations against connected software, require explicit approval, execute deterministically,
   read back and reconcile the result.
7. Keep an audit trail of information, reviews, approvals and executions.

Revit is the first connected environment, through a separate add-in. The platform must work without it.

## What the product is not

Not a PDF chatbot, not a replacement for engineering judgement, not a BIM authoring tool, not an autonomous
design system, not a universal drawing interpreter, and not a cloud multi-tenant SaaS in the MVP. It must not
claim to understand a file type just because it can open it.

## Customisation boundary

Customer-specific workflows, standards and integrations are **configuration and extensions on top of** the
core platform, never hardcoded into it. Customer data and IP stay with the customer.

The Qatar prospect signals demand for process customisation. **No customer requirements have been captured.**
Nothing in this repository is derived from, or should be presented as, that customer's workflow.

## First MVP (target of Milestones 1–8)

One controlled vertical slice: import one equipment schedule (XLSX/CSV) and one specification (DOCX or text PDF),
extract equipment data with provenance, surface a discrepancy, let the engineer resolve it, map one equipment
item to a Revit element, and apply one approved, verified metadata change with a recorded outcome.
Acceptance criteria are listed in the master context §15.

## Delivered so far

| Capability | State |
|---|---|
| Solution, project boundaries, dependency rules (enforced by tests) | Done (M0) |
| DI, configuration, logging, local data location | Done (M0) |
| Contract header + `MAJOR.MINOR` schema versioning + strict JSON settings | Done (M0) |
| Projects, documents, revisions, persistence | Not started (M1) |
| Desktop navigation and project management | Not started (M2); M0 shell shows environment info only |
| Document ingestion, AI contracts, conflicts, Revit, operations | Not started (M3–M7) |
