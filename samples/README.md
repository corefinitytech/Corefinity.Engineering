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

The data is invented and deliberately contains: one disagreement (AHU-01 airflow is 5000 L/s in the schedule but
5500 L/s in the specification), one agreement (AHU-02 at 3500 L/s in both) and one gap (FCU-03 has no cooling
capacity). Later milestones use these to show conflict detection and review.

Regenerate with:

```powershell
dotnet run --project tools/Corefinity.SampleGenerator -- samples
```
