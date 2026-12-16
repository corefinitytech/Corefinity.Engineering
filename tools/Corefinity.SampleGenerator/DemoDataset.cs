namespace Corefinity.SampleGenerator;

/// <summary>
/// The controlled demonstration dataset (master specification §15 and Milestone 8). Entirely synthetic: tags,
/// values and wording are invented for testing and belong to no customer or project.
/// Designed discrepancies:
///   AHU-01 airflow: schedule 5000 L/s, specification 5500 L/s  → conflict to review.
///   AHU-02 airflow: schedule 3500 L/s, specification 3500 L/s  → agreement.
///   FCU-03 cooling capacity: missing in the schedule            → missing information.
/// </summary>
public static class DemoDataset
{
    public static readonly object?[][] ScheduleRows =
    [
        ["Tag", "Type", "Description", "Airflow (L/s)", "Cooling Capacity (kW)", "Manufacturer"],
        ["AHU-01", "Air Handling Unit", "Level 1 supply", 5000d, 120d, "Example Air Co"],
        ["AHU-02", "Air Handling Unit", "Level 2 supply", 3500d, 85d, "Example Air Co"],
        ["FCU-01", "Fan Coil Unit", "Office 1.01", 250d, 4.5d, "Sample Systems"],
        ["FCU-02", "Fan Coil Unit", "Office 1.02", 250d, 4.5d, "Sample Systems"],
        ["FCU-03", "Fan Coil Unit", "Meeting 1.03", 300d, null, "Sample Systems"],
    ];

    public static string ScheduleCsv() =>
        string.Join("\r\n", ScheduleRows.Select(row => string.Join(',', row.Select(Csv)))) + "\r\n";

    public static byte[] ScheduleXlsx() => OpenXmlWriters.Xlsx(
    [
        new SheetSpec("Equipment", ScheduleRows),
        new SheetSpec("Notes", [["Synthetic demonstration schedule. Not a real project."]]),
    ]);

    public static byte[] SpecificationDocx() => OpenXmlWriters.Docx(
    [
        new Heading(1, "1 General"),
        new Para("This specification is synthetic demonstration content for Corefinity testing."),
        new Heading(1, "3 Equipment"),
        new Heading(2, "3.1 Air Handling Units"),
        new Para("AHU-01 shall deliver a supply airflow of 5500 L/s at the design external static pressure."),
        new Para("AHU-02 shall deliver a supply airflow of 3500 L/s."),
        new Heading(2, "3.2 Fan Coil Units"),
        new Para("Fan coil units shall be selected for the capacities scheduled below."),
        new TableSpec(
        [
            ["Tag", "Cooling Capacity (kW)", "Airflow (L/s)"],
            ["FCU-01", "4.5", "250"],
            ["FCU-02", "4.5", "250"],
        ]),
    ]);

    private static string Csv(object? value) => value switch
    {
        null => string.Empty,
        double d => d.ToString(System.Globalization.CultureInfo.InvariantCulture),
        string s when s.IndexOfAny([',', '"', '\n', '\r']) >= 0 => "\"" + s.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"",
        _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
    };
}
