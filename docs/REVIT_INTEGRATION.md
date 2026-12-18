# Revit Integration

*Status: add-in written and compiled against the installed Revit 2026.0 API (M6). It has **not** been run inside Revit yet.*

## Target

Master context: Revit **2026.5.1 or later**, **.NET 10**.

Revit 2026 originally shipped on .NET 8. Autodesk released a preview of Revit 2026 on .NET 10 in April 2026
([APS blog](https://aps.autodesk.com/blog/call-preview-testing-revit-20262025-migration-net-10)), and Revit 2027 runs
on .NET 10 ([Autodesk help](https://help.autodesk.com/cloudhelp/2027/ENU/Revit-WhatsNew/files/GUID-8D7A4715-EAF8-4BD1-BE78-061F900D0BCE.htm)).
**Before Milestone 6, confirm the runtime of the authorised 2026.5.1 installation** (for example, check
`Revit.exe`'s `*.runtimeconfig.json` or Autodesk's release notes for that update). If it is .NET 8, the add-in and
`Corefinity.Contracts` must target `net8.0` instead: that would be a recorded decision, not a silent change.

### Interim: Revit 2026.0 (2026-12-15)

The development PC currently has Revit 2026.0 (26.0.4.409), whose `RevitAPI.runtimeconfig.json` declares `net8.0`.
Until 2026.5.1 is installed, the add-in builds as `net8.0-windows` through a machine-local `Revit.local.props`
(`RevitTargetFramework=net8.0-windows`). To support that, `Corefinity.Contracts` multi-targets `net10.0;net8.0`.
The `net8.0` build omits `RespectNullableAnnotations` and `RespectRequiredConstructorParameters`, which .NET 8 lacks,
so strict contract validation remains the job of the `net10.0` desktop app. After the 2026.5.1 update, re-check the
runtimeconfig `tfm`; if it is `net10.0`, switch `RevitTargetFramework` back and drop `net8.0` from Contracts.

## Building

```powershell
# one-off
dotnet build Corefinity.Revit.sln -p:RevitApiPath="C:\Program Files\Autodesk\Revit 2026"

# or per machine: copy src/Corefinity.Revit.Addin/Revit.local.props.example to Revit.local.props (git-ignored)
dotnet build Corefinity.Revit.sln
```

| Property | Default | Notes |
|---|---|---|
| `RevitVersion` | `2026` | Used to derive the default path. |
| `RevitApiPath` | `$(ProgramW6432)\Autodesk\Revit $(RevitVersion)` | Folder containing `RevitAPI.dll` and `RevitAPIUI.dll`. |
| `RevitTargetFramework` | `net10.0-windows` | Change only after verifying the installed Revit runtime. |

Guarantees:

- Autodesk assemblies are referenced with `Private=false`: they are never copied to output, packaged or committed
  (`.gitignore` also excludes `RevitAPI*.dll`).
- If the assemblies are missing, the `CorefinityVerifyRevitApi` target fails with **CFREVIT001** before compilation.
- No fake Autodesk types, stubs or shims exist anywhere. Unofficial NuGet redistributions of Revit API assemblies are
  not used (DECISIONS.md D-004).
- `Corefinity.Engineering.sln` excludes the add-in, so the standalone solution never needs Revit.

## Verified in Milestone 0

Linux container, no Revit: `dotnet build Corefinity.Revit.sln` fails with CFREVIT001 as designed, after building
`Corefinity.Contracts` successfully. The add-in has **not** been compiled against real Revit assemblies.

## Rules for Milestone 6+

From master context §11–12: supported entry points only; API calls on the Revit API thread; `ExternalEvent` for
requests from modeless UI or the desktop; all changes inside checked transactions; preconditions revalidated before
every operation; read-back after every change; model identity = project + model + document identity + element
`UniqueId` (a `UniqueId` is only unique within its document). Communication starts as versioned JSON packages in the
project workspace.

## What the add-in does (M6)

| Piece | Where | Thread |
|---|---|---|
| `CorefinityApplication` (`IExternalApplication`) | Creates the ribbon tab *Corefinity* and the `ExternalEvent`, starts the watcher. | Revit start-up |
| `ExchangeWatcher` | `FileSystemWatcher` on `to-revit\*.json`. Its only action is `ExternalEvent.Raise()`. | Watcher thread, no API calls |
| `ExchangeEventHandler` → `ExchangeProcessor` | Handles each request oldest first, writes the answer to `from-revit`, moves the request to `to-revit\processed`. | API thread |
| *Process requests* button (`ProcessRequestsCommand`) | Same processing on demand, then a summary dialog. | API thread |
| *Model identity* button (`ShowModelIdentityCommand`) | Shows the identity values Corefinity records. Read-only. | API thread |
| `SnapshotReader` | `FilteredElementCollector` per requested `BuiltInCategory`, instances only; Mark from `ALL_MODEL_MARK`; family and type from the element type; all instance parameters. No transaction. At most 20 000 elements. | API thread |

Snapshot requests apply to the **active** document. Operation packages (M7) apply only to the open project document
whose `CreationGUID` matches the package; otherwise they are rejected, not queued.

## HVAC builder (D-030)

| Piece | What it does |
|---|---|
| `CatalogReader` | Levels, family symbols of `OST_MechanicalEquipment` and `OST_DuctTerminal` with placement type, `DuctType` (with shape) and `MechanicalSystemType`. No transaction. |
| `BuildExecutor` | Checks every item, then one transaction: `NewFamilyInstance` (level-based: point + level, elevation set; work-plane-based: on a new reference plane at the height), `RotateElement`, Mark; `Duct.Create` with size and offset. Sub-transaction per item. Read back after commit. |
| `TerminalConnector` | For each placed air terminal with a free duct connector, finds an open duct end of the same system within 50 mm in plan above it, creates a vertical drop of the same duct type and size, connects it to the terminal and joins it to the duct end with an elbow. When a duct runs straight over the terminal instead (away from its ends), the duct is split there (`MechanicalUtils.BreakCurve`) and the drop joins the halves with a tee. After the elements are committed, one transaction per terminal inside the build's `TransactionGroup`. |
| `EquipmentConnector` | After the elements are committed: for each free duct connector of a placed unit, the nearest open duct end of the same system within 3 m, reached with a stub, a riser and a last leg (orthogonal when there is room for two elbows, otherwise straight at an angle into the duct end), joined by elbows. Connectors the family leaves unclassified may join any system; the connector nearest an open end goes first and an end is used once, so a unit with an inlet and an outlet of one system is joined by the one the duct is drawn to. One transaction per route, all inside the build's `TransactionGroup`; a rejected route is rolled back alone and reported. |
| `DuctJoiner` | Groups open duct ends within 5 mm and asks for elbow/union, tee or cross fittings (`NewElbowFitting`, `NewTeeFitting`, `NewCrossFitting`) from the duct type's routing preferences. |

Build packages apply only to the open document whose `CreationGUID` matches; catalog requests read the active one.

## HVAC design from the building (D-031)

| Piece | What it does |
|---|---|
| `ModelLinker` | For each path in a catalog request's `linkModelPaths` not linked yet: `RevitLinkType.Create` + `RevitLinkInstance.Create` (origin to origin), one transaction each. |
| `RoomReader` | Placed rooms of the host and of every loaded link (`GetTotalTransform` into host coordinates): number, name, level and elevation, area, unbounded height, outline (longest finish-boundary loop, tessellated, at most 400 points) and the lowest ceiling standing in the room (`GetRoomAtPoint` at the ceiling's centre). No transaction. |
| `BuildExecutor` | A package with `levelElevationMm` whose level is missing creates it (`Level.Create`, own transaction) before building. |

## Installing for testing

```powershell
.\tools\Install-RevitAddin.ps1             # builds Corefinity.Revit.sln, installs for the current user
.\tools\Install-RevitAddin.ps1 -Uninstall
```

It writes only to `%APPDATA%\Autodesk\Revit\Addins\2026` (manifest `Corefinity.addin` and folder `Corefinity`).
The add-in logs to `%LOCALAPPDATA%\Corefinity\Engineering\Logs\revit-addin-*.log`.

## Verified in Revit 2026.0 (2026-12-17)

- The add-in loads at startup (log: "Revit add-in: Started").
- A snapshot request written to `to-revit` was picked up by the watcher and answered through the `ExternalEvent`
  without any click; the request moved to `to-revit/processed` and a `revit-model-snapshot` with the model's
  creation GUID, version GUID and save count was written to `from-revit`.
- On a copy of the Autodesk sample "Snowdon Towers Sample HVAC" with a text instance project parameter `CF_Airflow` on
  Mechanical Equipment and one unit's Mark set to `AHU-01`: the snapshot read 37 elements, AHU-01 was linked by Mark,
  and the approved change `CF_Airflow` = "5000 L/s" was committed, read back and reported Completed (add-in log:
  "Committed and verified 1 change(s)"), with the value visible in Revit's Properties palette.
- The add-in answers when Revit is idle. If Revit is busy or in the background it can take a few seconds longer; press
  Receive from Revit again if it says nothing new arrived.

### HVAC builder (2026-12-17, Revit 2026.0, test copy of the Snowdon Towers HVAC sample)
- The catalog request answered with 11 levels, 8 equipment and air terminal types, 4 duct types and 3 duct systems.
- From `samples/drawings/hvac-level1-plan.dwg` with seven rules (AHU, HRU, FCU → the loaded HeatRecoveryUnit type;
  supply diffusers → "Supply Diffuser - Square - Hosted" (work-plane based) at 2700 mm; return grilles → "Return
  Grille - Perforated…" (level based) at 2700 mm; supply and return duct layers → round "Tees" ducts Ø300 / Ø250 on
  Supply Air / Return Air) a plan of 29 items was approved and sent. Revit reported Completed: 29 of 29 created on
  "L1 - Block 43", 5 duct junctions joined with fittings, 11 open duct ends, one warning (duplicate Mark
  AHU-01, which the model already had). A show-elements request with the 29 UniqueIds selected and zoomed to them.
- With terminal connections and the supply ducts at 3400 mm: Completed, 29 of 29, and "Connected 9 of 11 air
  terminal(s) to ducts; 2 had no open duct end of the same system above them" (the drawing's return duct does not end
  over those grilles). The drops and elbows were visible in the 3D view.
- On a new, unsaved project from Revit's "Metric Multi-discipline" template, which already holds Autodesk's default
  MEP families (M_Air Handling Unit - Split System - Vertical, M_VAV Unit - Parallel Fan Powered, M_Supply Diffuser,
  M_Return Diffuser and others) and rectangular duct types: rules AHU/HRU → the AHU family, FCU → a VAV unit as a
  stand-in, diffusers and grilles → M_Supply/M_Return Diffuser at 2700 mm, ducts → rectangular "Radius Elbows / Tees"
  400x300 at 3400 mm and 300x250 at 3500 mm. Completed, 29 of 29 on L1, 5 junctions joined with fittings, 9 of 11
  terminals connected, no Revit warnings.
- With equipment routing (2026-12-18), same template and drawing: Completed, 29 of 29, 9 of 11 terminals connected,
  0 equipment connections. AHU-01's two routes were refused and rolled back on their own ("a piece of the route is
  shorter than 600 mm, too short for its elbows" and Revit's "the duct/pipe has been modified to be in the opposite
  direction"), and the rest of the build stayed. Two earlier tries found bugs that rolled the whole build back
  (model unchanged); both are fixed, and an add-in exception now always returns a Failed result instead of none.
- After the router change (straight angled last leg when a jog is too short), same template and drawing: Completed,
  29 of 29, 9 of 11 terminals, and both AHU-01 connectors connected (supply riser from the top into the supply main,
  return stub, riser and angled leg into the return duct), no warnings. The HRU has no duct drawn to it and stays
  unconnected.
- Every element connected (2026-12-18, same template): the sample drawing now also has ducts to both FCUs and the
  HRU and one more diffuser and grille. Completed, 36 of 36 on L1, 6 junctions joined with fittings, 13 of 13 air
  terminals connected (two return grilles under the return run by tees), 6 equipment connections (AHU-01 and HRU-01
  supply and return, FCU-01 and FCU-02 inlets), no warnings. This run also found that units rotated in the plan
  (the FCUs at 90 degrees) had been placed about 30 m away, rotated about a stale location; they are now rotated
  about the requested insertion point. Earlier builds that reported the FCUs as built had them in the wrong place.

### HVAC design from the building (2026-12-18, Revit 2026.0, new Metric Multi-discipline project)
- Linked the Snowdon Towers architectural working copy through the app: 54 rooms on 9 levels read.
- Designed and sent all 9 level plans at once. First run: 596 of 596 elements built and 8 levels created, but only
  about 1 in 3 terminals connected (ducts too low for the drop elbows) and many units not (no room between unit and
  trunk). After raising the ducts and keeping the unit end of each room free, in a fresh project: Completed on all
  9 levels, 537 of 537 elements, 215 of 217 terminals connected (2 refused by Revit: "modified to be in the opposite
  direction"), 54 unit duct connections, no failed routes.
- Against the Snowdon Towers HVAC model: it has 37 heat recovery units; the design placed 37 units (per level
  L1 blocks 2/2/2 vs 1/5/1, L2 6 vs 4, L3 8 vs 10, L4 10 vs 8, L5 5 vs 6; Snowdon also has 2 on M1, where the
  architectural model has no rooms). Since then supplied rooms under 12 m² get no unit (not rebuilt yet).
- Terminals and ducts against the same model (snapshot of the test copy): Snowdon has 509 air terminals, of which
  74 are roof caps (an outdoor-air intake and exhaust cap per heat recovery unit) and 435 are grilles and diffusers,
  mostly sidewall supply grilles, about 15 per unit; the design has 217 ceiling terminals at 180 L/s each. Snowdon
  has 1,053 duct segments against 283. The gap comes mostly from the input: the architectural model has one room
  per apartment or office ("Live/Work Unit"), while the real design serves each space inside it. Snowdon's units
  are ventilation (heat recovery) units with roof caps; the design does not yet add outdoor-air or exhaust caps.

## Manual test in Revit

1. Close Revit, run the install script, start Revit and load the add-in when asked.
2. Open a test model with at least one Mechanical Equipment instance whose Mark equals a confirmed entity tag
   (for the demo data: `AHU-01`) and a text project/shared parameter on it (for example `CF_Airflow`).
3. *Corefinity > Model identity* shows the creation GUID.
4. In the desktop app, Revit Model page: *Request snapshot from Revit*. Within a second or two Revit should answer;
   press *Receive from Revit*. The model and its elements appear.
5. *Link all suggested*. AHU-01 is linked.
6. Model Operations page, *Parameter mappings*: map `airflow` to `CF_Airflow`.
7. *Prepare operations*, select the AHU-01 operation, *Approve…*, then *Send approved to Revit*. In Revit the
   parameter changes (one undoable transaction named "Corefinity: apply approved parameter changes"). *Receive from Revit*: the
   operation is Completed with the read-back value.
8. Stale check: prepare and approve again after editing the value by hand in Revit, without a new snapshot; sending
   and receiving must show Stale and Revit must be unchanged.
9. Check the add-in log for errors.
