using Corefinity.SampleGenerator;

// Usage:
//   dotnet run --project tools/Corefinity.SampleGenerator -- [repo-root]
//       Writes the synthetic samples into <repo>/samples.
//   dotnet run --project tools/Corefinity.SampleGenerator -- answer <extraction-request.json> <answer.json> [repo-root]
//       Writes the demonstration observation package for that request (stands in for the AI step; see samples/README.md).
//   dotnet run --project tools/Corefinity.SampleGenerator -- drawing <out.dwg>
//       Writes the synthetic HVAC plan for the HVAC builder (D-030).
if (args.Length >= 2 && args[0] == "drawing")
{
    HvacDrawing.Write(args[1]);
    Console.WriteLine($"HVAC plan written to {args[1]}.");
    return;
}

if (args.Length >= 3 && args[0] == "answer")
{
    var repository = args.Length > 3 ? args[3] : Directory.GetCurrentDirectory();
    var template = File.ReadAllText(Path.Combine(repository, "samples", "ai-responses", "demo-observation-package.template.json"));
    File.WriteAllText(args[2], DemoAnswer.Bind(File.ReadAllText(args[1]), template, DateTimeOffset.UtcNow));
    Console.WriteLine($"Demonstration answer written to {args[2]}. Import it on the Engineering Data page.");
    return;
}

var root = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
var samples = Path.Combine(root, "samples");
Directory.CreateDirectory(Path.Combine(samples, "schedules"));
Directory.CreateDirectory(Path.Combine(samples, "specifications"));

File.WriteAllText(Path.Combine(samples, "schedules", "equipment-schedule.csv"), DemoDataset.ScheduleCsv());
File.WriteAllBytes(Path.Combine(samples, "schedules", "equipment-schedule.xlsx"), DemoDataset.ScheduleXlsx());
File.WriteAllBytes(Path.Combine(samples, "specifications", "mechanical-specification.docx"), DemoDataset.SpecificationDocx());

Console.WriteLine($"Samples written to {samples}");
