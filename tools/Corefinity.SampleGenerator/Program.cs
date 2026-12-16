using Corefinity.SampleGenerator;

// Writes the synthetic samples into <repo>/samples. Pass the repository root, or run from it.
var root = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
var samples = Path.Combine(root, "samples");
Directory.CreateDirectory(Path.Combine(samples, "schedules"));
Directory.CreateDirectory(Path.Combine(samples, "specifications"));

File.WriteAllText(Path.Combine(samples, "schedules", "equipment-schedule.csv"), DemoDataset.ScheduleCsv());
File.WriteAllBytes(Path.Combine(samples, "schedules", "equipment-schedule.xlsx"), DemoDataset.ScheduleXlsx());
File.WriteAllBytes(Path.Combine(samples, "specifications", "mechanical-specification.docx"), DemoDataset.SpecificationDocx());

Console.WriteLine($"Samples written to {samples}");
