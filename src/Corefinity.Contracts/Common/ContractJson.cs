using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Corefinity.Contracts.Common;

/// <summary>
/// The single System.Text.Json configuration used for every Corefinity contract.
/// </summary>
/// <remarks>
/// Deserialization is intentionally strict: unknown members, missing required constructor parameters
/// and nulls in non-nullable members are errors. A contract that cannot be read exactly is rejected,
/// never partially accepted (master specification §9, "AI output handling").
/// The net8.0 build exists only for the Revit 2026.0 add-in. .NET 8 lacks the nullable and
/// required-constructor checks, so contract validation stays in the net10.0 desktop app.
/// </remarks>
public static class ContractJson
{
    /// <summary>Shared, read-only options instance. Do not mutate.</summary>
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.Default,
            DefaultIgnoreCondition = JsonIgnoreCondition.Never,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
#if NET9_0_OR_GREATER
            RespectNullableAnnotations = true,
            RespectRequiredConstructorParameters = true,
#endif
            AllowTrailingCommas = false,
            ReadCommentHandling = JsonCommentHandling.Disallow,
            NumberHandling = JsonNumberHandling.Strict,
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.KebabCaseLower, allowIntegerValues: false));
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}
