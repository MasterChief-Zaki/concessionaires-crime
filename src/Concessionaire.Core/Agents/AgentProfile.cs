using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Concessionaire.Core.Agents;

[JsonConverter(typeof(JsonStringEnumConverter<SecretPolicy>))]
public enum SecretPolicy
{
    /// <summary>Never reveal or hint at it.</summary>
    Guard,

    /// <summary>Evade the topic with vague answers.</summary>
    Deflect,

    /// <summary>Deny it or tell the cover story.</summary>
    Lie,

    /// <summary>Hidden until the game unlocks it, then shareable through reveal.</summary>
    RevealWhenUnlocked,
}

/// <summary>
/// A hidden truth. <see cref="FactId"/> links it to a revealable clue; <see cref="KeyPhrases"/>
/// feed the leak guard and may be in any locale.
/// </summary>
public sealed record AgentSecret(
    string Id,
    string Text,
    SecretPolicy Policy,
    string? FactId = null,
    string? Cover = null,
    IReadOnlyList<string>? KeyPhrases = null);

public sealed record AgentProfile(
    string Id,
    string Name,
    string Persona,
    string Background,
    IReadOnlyList<AgentSecret> Secrets,
    IReadOnlyList<string> Goals,
    IReadOnlyList<string> Knows,
    IReadOnlyDictionary<string, string> VoiceNotes)
{
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Parses and validates a profile from JSON (camelCase keys, string enums).</summary>
    public static AgentProfile FromJson(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        var profile = JsonSerializer.Deserialize<AgentProfile>(json, _jsonOptions)
            ?? throw new FormatException("The agent profile is empty.");
        profile.Validate();
        return profile;
    }

    private void Validate()
    {
        if (string.IsNullOrWhiteSpace(Id) || string.IsNullOrWhiteSpace(Name) || string.IsNullOrWhiteSpace(Persona))
        {
            throw new FormatException("An agent profile needs an id, a name and a persona.");
        }

        if (Secrets is null || Goals is null || Knows is null || VoiceNotes is null)
        {
            throw new FormatException($"Agent profile '{Id}' needs secrets, goals, knows and voiceNotes.");
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var secret in Secrets)
        {
            if (string.IsNullOrWhiteSpace(secret.Id) || string.IsNullOrWhiteSpace(secret.Text) || !ids.Add(secret.Id))
            {
                throw new FormatException($"Agent profile '{Id}' has a secret without a unique id or text.");
            }
        }
    }
}
