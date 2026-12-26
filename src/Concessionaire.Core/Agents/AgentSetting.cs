using System;
using System.Text.Json;

namespace Concessionaire.Core.Agents;

/// <summary>
/// What every agent in a chapter is told of where and when it is: the brief under Setting in its prompt, and the place
/// it stands in. Written in English under <c>game/content</c>, since only the agents read it. A setting with a blank or
/// placeholder text cannot be made, so neither can reach a model.
/// </summary>
public sealed record AgentSetting
{
    /// <summary>What unwritten content starts with.</summary>
    internal const string Placeholder = "[PLACEHOLDER";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <exception cref="FormatException">A text is blank or still a placeholder.</exception>
    public AgentSetting(string? brief, string? locationName, string? locationDescription)
    {
        Brief = Written(brief, "brief");
        LocationName = Written(locationName, "locationName");
        LocationDescription = Written(locationDescription, "locationDescription");
    }

    public string Brief { get; }

    public string LocationName { get; }

    public string LocationDescription { get; }

    /// <summary>Reads a setting file (camelCase keys, named as the properties are).</summary>
    /// <exception cref="FormatException">The file is not a setting, or a text in it is missing, blank or still a placeholder.</exception>
    public static AgentSetting FromJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        Fields? fields;
        try
        {
            fields = JsonSerializer.Deserialize<Fields>(json, JsonOptions);
        }
        catch (JsonException exception)
        {
            throw new FormatException($"The agents' setting is not valid JSON: {exception.Message}", exception);
        }

        return new AgentSetting(fields?.Brief, fields?.LocationName, fields?.LocationDescription);
    }

    private static string Written(string? text, string field) =>
        string.IsNullOrWhiteSpace(text) ? throw new FormatException($"The agents' setting has no '{field}'.")
        : text.Contains(Placeholder, StringComparison.OrdinalIgnoreCase)
            ? throw new FormatException($"The agents' setting has only placeholder text for '{field}': {text}")
        : text;

    private sealed record Fields(string? Brief, string? LocationName, string? LocationDescription);
}
