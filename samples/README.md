# Samples

Controlled, synthetic sample inputs for tests and demonstrations (schedules, specifications,
AI responses, operation packages). Samples are added with the milestone that needs them (Milestone 3 onward).

**Never commit customer data** here or anywhere in this repository: no customer documents, models,
standards or extracts, even anonymised, without written permission (master specification §13).

## Contents

| File | Purpose |
|---|---|
| `schedules/equipment-schedule.csv` | Synthetic HVAC equipment schedule (CSV). |
| `schedules/equipment-schedule.xlsx` | The same schedule as a workbook with a second "Notes" sheet. |
| `specifications/mechanical-specification.docx` | Synthetic specification with headings, paragraphs and a fan coil table. |
| `drawings/hvac-level1-plan.dwg` | Synthetic 30 x 20 m HVAC plan in millimetres for the HVAC builder: blocks AHU (TAG AHU-01), HRU (TAG HRU-01), two FCUs tagged by nearby texts, eight "SUPPLY DIFFUSER 600x600", three "RETURN GRILLE 600x300", supply duct lines (a main and eight branches) on `M-DUCT-SUPPLY`, a return duct polyline on `M-DUCT-RETURN`, walls on `A-WALL`. Regenerate with `dotnet run --project tools/Corefinity.SampleGenerator -- drawing samples/drawings/hvac-level1-plan.dwg`. |
| `ai-responses/demo-observation-package.template.json` | Hand-written answer to an extraction request for the two files above (not AI output). Bind it to your request with the `answer` command below. |

The data is invented and deliberately contains: one disagreement (AHU-01 airflow is 5000 L/s in the schedule but
5500 L/s in the specification), one agreement (AHU-02 at 3500 L/s in both) and one gap (FCU-03 has no cooling
capacity). The app shows the first as a conflict and the third as missing information.

Regenerate with:

```powershell
dotnet run --project tools/Corefinity.SampleGenerator -- .
```

Regenerating changes the DOCX/XLSX bytes and therefore their hashes; update the template's `contentSha256` values if
you do (the demonstration tests fail until you do).

Bind the demonstration answer to an extraction request exported from the app (see docs/DEMONSTRATION.md):

```powershell
dotnet run --project tools/Corefinity.SampleGenerator -- answer request.json answer.json
```
