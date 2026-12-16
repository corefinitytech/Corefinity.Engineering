using System.Text.Json;
using System.Text.Json.Nodes;

namespace Corefinity.SampleGenerator;

/// <summary>
/// Binds the hand-written demonstration answer (samples/ai-responses) to an extraction request exported from the
/// desktop app: sets the request's project, a new package id and the time, and renames document aliases to the ones the
/// request used, matched by content hash. It stands in for the AI step in demonstrations; it reads nothing from the
/// documents and refuses a request that does not contain both sample documents.
/// </summary>
public static class DemoAnswer
{
    public static string Bind(string requestJson, string templateJson, DateTimeOffset now)
    {
        var request = JsonNode.Parse(requestJson) ?? throw new InvalidDataException("The request is empty.");
        var template = JsonNode.Parse(templateJson) ?? throw new InvalidDataException("The template is empty.");
        if ((string?)request["header"]?["contractType"] != "corefinity.extraction-request")
        {
            throw new InvalidDataException("This is not an extraction request exported by Corefinity.");
        }

        var aliasByHash = request["documents"]!.AsArray().ToDictionary(d => (string)d!["contentSha256"]!, d => (string)d!["alias"]!, StringComparer.Ordinal);
        var rename = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var document in template["documents"]!.AsArray())
        {
            var hash = (string)document!["contentSha256"]!;
            if (!aliasByHash.TryGetValue(hash, out var alias))
            {
                throw new InvalidDataException(
                    "The request does not contain the unchanged sample documents (equipment-schedule.csv and mechanical-specification.docx). " +
                    "Register and extract both, then export a request that includes both.");
            }

            rename[(string)document["alias"]!] = alias;
            document["alias"] = alias;
        }

        foreach (var source in template["observations"]!.AsArray().SelectMany(o => o!["sources"]!.AsArray()))
        {
            source!["document"] = rename[(string)source["document"]!];
        }

        var header = template["header"]!;
        header["projectId"] = (string)request["header"]!["projectId"]!;
        header["packageId"] = Guid.CreateVersion7(now).ToString();
        header["createdAtUtc"] = now.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);
        template["requestId"] = (string)request["header"]!["packageId"]!;
        return template.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }
}
