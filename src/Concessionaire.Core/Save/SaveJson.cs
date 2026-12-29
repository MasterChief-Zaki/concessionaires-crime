using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Seam;

namespace Concessionaire.Core.Save;

/// <summary>
/// Reads and writes a <see cref="SaveGame"/> inside an envelope:
/// <c>{"format": "concessionaire-save", "version": n, "sha256": hex, "payload": {...}}</c>. The checksum is the SHA-256
/// of the payload written compactly. The payload is camelCase with string enums; numbers and dates are invariant.
/// Reading never throws: a broken file comes back as <see cref="SaveLoadStatus.Corrupt"/> with the problem, and a file
/// from a newer game as <see cref="SaveLoadStatus.TooNew"/>.
/// </summary>
public static class SaveJson
{
    public const int CurrentVersion = 8;
    public const string Format = "concessionaire-save";

    /// <summary>
    /// Every property of the save's own records is required, so a missing value field (a hint level, a solved flag, the
    /// clock) is Corrupt rather than silently zero. Nullable fields must be present too, written as null.
    /// </summary>
    internal static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { RequireEveryProperty } },
        Converters =
        {
            new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
            new MessageConverter(),
        },
    };

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static string Serialize(SaveGame s)
    {
        ArgumentNullException.ThrowIfNull(s);
        var payload = JsonSerializer.SerializeToNode(s with { Version = CurrentVersion }, Options)!.AsObject();
        var envelope = new JsonObject
        {
            ["format"] = Format,
            ["version"] = CurrentVersion,
            ["sha256"] = Sha256(payload.ToJsonString()),
            ["payload"] = payload,
        };
        return envelope.ToJsonString(Indented);
    }

    public static SaveLoad Deserialize(string json)
    {
        try
        {
            return Read(json);
        }
        catch (Exception exception) when (exception is JsonException or FormatException or InvalidOperationException
            or NotSupportedException or ArgumentException)
        {
            return Corrupt($"The save cannot be read: {exception.Message}");
        }
    }

    /// <summary>The lowercase hex SHA-256 of <paramref name="text"/> in UTF-8: the case file hash and the payload checksum.</summary>
    public static string Sha256(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }

    private static SaveLoad Read(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Corrupt("The save is empty.");
        }

        if (JsonNode.Parse(json) is not JsonObject envelope)
        {
            return Corrupt("The save is not a JSON object.");
        }

        if (envelope["format"]?.GetValue<string>() != Format)
        {
            return Corrupt("The file is not a Concessionaire save.");
        }

        if (envelope["version"]?.GetValue<int>() is not { } version)
        {
            return Corrupt("The save has no version.");
        }

        if (envelope["payload"] is not JsonObject payload)
        {
            return Corrupt("The save has no payload.");
        }

        // The checksum covers the payload, not the envelope: a damaged envelope version must not pass for a newer save.
        if (payload["version"]?.GetValue<int>() != version)
        {
            return Corrupt("The save's envelope and payload disagree on the version.");
        }

        if (version > CurrentVersion)
        {
            return new SaveLoad(SaveLoadStatus.TooNew, null, $"The save is version {version}; this game reads up to {CurrentVersion}.");
        }

        if (envelope["sha256"]?.GetValue<string>() is not { } checksum
            || !string.Equals(checksum, Sha256(payload.ToJsonString()), StringComparison.OrdinalIgnoreCase))
        {
            return Corrupt("The save's checksum does not match: it is damaged or was edited.");
        }

        payload = SaveMigrations.Migrate(payload, version);
        MendBoard(payload);
        var game = payload.Deserialize<SaveGame>(Options);
        var problem = game is null ? "no game" : Incomplete(game);
        if (problem is not null)
        {
            return Corrupt($"The save is incomplete: {problem}.");
        }

        return new SaveLoad(SaveLoadStatus.Ok, game!, null);
    }

    /// <summary>
    /// The board is only the player's own arrangement: a card or string that cannot be read is dropped, and never costs
    /// the player the rest of the save.
    /// </summary>
    private static void MendBoard(JsonObject payload)
    {
        Keep<BoardPin>("pins", p => p.EvidenceId is not null);
        Keep<BoardPin>("extraPins", p => p.EvidenceId is not null);
        Keep<BoardLink>("links", l => l.From is not null && l.To is not null);

        void Keep<T>(string name, Func<T, bool> whole)
            where T : class
        {
            var kept = new JsonArray();
            foreach (var item in payload[name] as JsonArray ?? [])
            {
                try
                {
                    if (item.Deserialize<T>(Options) is { } read && whole(read))
                    {
                        kept.Add(item!.DeepClone());
                    }
                }
                catch (JsonException)
                {
                    // Left out.
                }
            }

            payload[name] = kept;
        }
    }

    private static SaveLoad Corrupt(string problem) => new(SaveLoadStatus.Corrupt, null, problem);

    /// <summary>The first missing part of a deserialised save, or null. JSON nulls get past the nullable annotations.</summary>
    private static string? Incomplete(SaveGame g)
    {
        if (g.CaseFile is null || g.CaseHash is null || g.Topic is null || g.InvestigatorName is null || g.Locale is null)
        {
            return "case details";
        }

        if (g.Mode == SaveMode.Tutorial
            ? !Tutorial.OfflineCaseIndex.IsValidId(g.OfflineCaseId) || string.IsNullOrWhiteSpace(g.KillerId)
            : g.OfflineCaseId is not null || g.KillerId is not null)
        {
            return "offline case";
        }

        if (g.Player?.RoomId is null)
        {
            return "player";
        }

        if (g.PrologueOverheard is null || g.PrologueOverheard.Any(l => l?.SpeakerId is null || l.Text is null || l.Locale is null))
        {
            return "prologue";
        }

        var p = g.Progress;
        if (p?.Slots is null || p.Slots.Any(s => s?.SlotId is null) || NullIn(p.SolvedOrder) || NullIn(p.EvidenceFound)
            || NullIn(p.UnlockedSecrets) || NullIn(p.PrologueMemory) || NullIn(p.DetailsFound))
        {
            return "progress";
        }

        var w = p.World;
        if (w is null || NullIn(w.Flags) || NullIn(w.GlobalClues) || NullIn(w.Codex) || w.Positions is null || w.ItemHolders is null
            || w.CluesByActor is null || w.CluesByActor.Values.Any(NullIn) || w.Asks is null || w.Asks.Any(a => a is null))
        {
            return "world";
        }

        if (p.AgentMemory is null || p.AgentMemory.Values.Any(m => m?.Recent is null || m.Unsummarised is null || m.Beliefs is null
            || m.Attitudes is null || m.Recent.Concat(m.Unsummarised).Any(e => e?.Message is null)))
        {
            return "agent memory";
        }

        return null;
    }

    private static void RequireEveryProperty(JsonTypeInfo typeInfo)
    {
        if (typeInfo.Kind != JsonTypeInfoKind.Object || typeInfo.Type.Assembly != typeof(SaveGame).Assembly)
        {
            return;
        }

        foreach (var property in typeInfo.Properties)
        {
            property.IsRequired = true;
        }
    }

    private static bool NullIn(IReadOnlyList<string>? list) => list is null || list.Any(item => item is null);

    /// <summary>Messages inside agent memory go through <see cref="MessageJson"/>, since their payload is abstract.</summary>
    private sealed class MessageConverter : JsonConverter<ConversationMessage>
    {
        public override ConversationMessage Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            MessageJson.FromJson(JsonNode.Parse(ref reader) ?? throw new JsonException("A message is null."));

        public override void Write(Utf8JsonWriter writer, ConversationMessage value, JsonSerializerOptions options) =>
            MessageJson.ToJson(value).WriteTo(writer, options);
    }
}
