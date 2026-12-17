# Demonstration

The §15 vertical slice with the controlled demonstration dataset in `samples/`. Everything in it is synthetic.
`tests/Corefinity.Infrastructure.Tests/Workflows/DemonstrationTests.cs` runs the same steps automatically on every
build (with the Revit side simulated), so the script below and the code cannot drift apart silently.

## What the dataset shows

| Item | Schedule (CSV) | Specification (DOCX) | Expected in the app |
|---|---|---|---|
| AHU-01 airflow | 5000 L/s | 5500 L/s | **Conflict**, both sources shown |
| AHU-02 airflow | 3500 L/s | 3500 L/s | Agreement, one value |
| FCU-03 cooling capacity | empty cell | not listed | **Missing information** (FCU-01 and FCU-02 have one) |

## Before you start

- Build: `dotnet build Corefinity.Engineering.sln -c Release`.
- For steps 7–11 with real Revit: Revit 2026 with the add-in installed (`tools/Install-RevitAddin.ps1`, see
  REVIT_INTEGRATION.md) and a test model containing a Mechanical Equipment instance with Mark `AHU-01` and a text
  project or shared parameter `CF_Airflow` on it. Without Revit, the automated test covers these steps with a
  simulated add-in; there is no simulator in the desktop app.

## Steps

1. **Project.** Start `Corefinity.Desktop`. Projects page: create a project (any code and name).
2. **Inputs.** Documents page: *Register document…* `samples/schedules/equipment-schedule.csv`, then
   `samples/specifications/mechanical-specification.docx`. Select each revision and *Extract selected revision*.
   Every cell, paragraph and table cell becomes a source reference with its location.
3. **Extraction request.** Engineering Data page: *Export AI extraction request…* and save it, for example as
   `request.json`. Nothing is sent anywhere.
4. **Observations.** In production an AI model or a person answers the request. For the demonstration, bind the
   hand-written sample answer to your request (it checks that the request contains the unchanged sample files):

   ```powershell
   dotnet run --project tools/Corefinity.SampleGenerator -- answer request.json answer.json
   ```

   Then *Import observation package…* `answer.json`. Expected: accepted, 20 observations, 1 new conflict. Every value
   is a *proposed* interpretation; nothing is confirmed yet.
5. **Discrepancy and gap.** Conflicts and Reviews page: AHU-01 airflow with 5000 L/s (equipment-schedule, cell D2)
   and 5500 L/s (mechanical-specification, paragraph under 3.1). *Missing information*: FCU-03 has no
   cooling-capacity.
6. **Engineer review.** Type a note and *Leave unresolved (save note)*; then select 5500 L/s and *Confirm selected
   value*. The conflict is resolved, 5000 L/s is superseded (kept, not deleted) and AHU-01 becomes a confirmed entity.
   The same can be done on the **Review Changes** page (D-029): the AHU-01 airflow card lists both values with their
   sources; press *Use* on 5500 L/s and *Approve*. *Mark* flags a card to come back to; *Deny* keeps the current value.
7. **Read the model.** Revit Model page: *Request snapshot from Revit*. In Revit the add-in answers (or press
   *Corefinity > Process requests*). *Receive from Revit*, then *Link all suggested (Mark = tag)*: AHU-01 is linked.
8. **Prepare.** Model Operations page, *Parameter mappings*: attribute `airflow`, Revit parameter `CF_Airflow`,
   *Add mapping*. *Prepare operations*: one operation for AHU-01.
9. **Approve.** Select it and *Approve…*: the dialog shows the target element, previous value, new value
   (5500 L/s) and the supporting source. Confirm.
10. **Execute and verify.** *Send approved to Revit*. The add-in checks every precondition again (element, Mark,
    parameter, current value), changes the value in one transaction and reads it back.
11. **Record.** *Receive from Revit*: the operation is Completed with the read-back value; *Execution history*
    shows the record.

### Safety checks to show

- Edit `CF_Airflow` by hand in Revit after step 9 and before step 10: the result is **Stale** and Revit is unchanged.
- Request a new snapshot after editing it, then send: the desktop marks it Stale and sends nothing.
- Change the element's Mark: **Blocked**. Close the model before sending: **Blocked** (model not open).
- Map an attribute to a read-only or built-in parameter: no operation is proposed, with the reason.

## HVAC builder from a drawing (D-030)

Needs a model registered on the Revit Model page (one snapshot received) and open in Revit with some Mechanical
Equipment and Air Terminal families loaded.

1. **HVAC Builder** page, pick the model, *Request catalog from Revit*, then *Receive from Revit*.
2. **1 · Drawing**: *Choose DWG…* `samples/drawings/hvac-level1-plan.dwg`. Blocks and line layers are listed.
3. **2 · Rules**: select each block (AHU, HRU, FCU, SUPPLY DIFFUSER 600x600, RETURN GRILLE 600x300) and each duct
   layer (M-DUCT-SUPPLY, M-DUCT-RETURN) and pick a loaded family type, or a duct type, system and size; *Save rule*.
4. **3 · Build plans**: choose the level and where the drawing's origin goes in the model (mm), *Make build plan*.
   Review the items and notes, *Approve*, then *Send to Revit*.
5. *Receive from Revit*: the plan is Completed (or PartiallyCompleted with each refused item's reason). In Revit the
   elements are on the level; *Undo* there removes the whole build.

## Recording

The demonstration has not yet been recorded: the desktop UI has not been clicked through end to end by a person and
the add-in has not run inside Revit (see LIMITATIONS.md). Record it once steps 7–11 have been performed in Revit.
