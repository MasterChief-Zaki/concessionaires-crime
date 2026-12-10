using System;
using System.Text.Json;

namespace Concessionaire.Core.Case;

public static class CaseJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
    };

    public static string Serialize(GeneratedCase c)
    {
        ArgumentNullException.ThrowIfNull(c);
        return JsonSerializer.Serialize(c, Options);
    }

    public static GeneratedCase DeserializeCase(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        return JsonSerializer.Deserialize<GeneratedCase>(json, Options)
            ?? throw new FormatException("The case is empty.");
    }

    /// <summary>Parses the template. Unknown root properties such as <c>placeholder</c> are ignored.</summary>
    public static CaseTemplate DeserializeTemplate(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        var template = JsonSerializer.Deserialize<CaseTemplate>(json, Options)
            ?? throw new FormatException("The case template is empty.");
        if (template.Agents is null || template.StaticNpcs is null || template.Slots is null
            || template.Evidence is null || template.KillerSecretKeys is null || template.NpcVoices is null)
        {
            throw new FormatException("The case template is missing a section.");
        }

        return template;
    }
}
