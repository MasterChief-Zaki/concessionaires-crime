using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Concessionaire.Core.Prologue;

/// <summary>
/// Reads <c>prologue.json</c> and checks it: unique IDs, valid speaker IDs, required beats
/// said only by agent, static or scripted speakers (never a filler), and a display name for every speaker.
/// Throws <see cref="FormatException"/> naming the first problem.
/// </summary>
public static class PrologueContentParser
{
    public static PrologueContent Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        }
        catch (JsonException exception)
        {
            throw new FormatException($"prologue.json is not valid JSON: {exception.Message}", exception);
        }

        using (document)
        {
            var root = document.RootElement;
            var content = new PrologueContent(
                root.TryGetProperty("placeholder", out var placeholder) && placeholder.ValueKind == JsonValueKind.True,
                ReadTiming(root),
                ReadMap(root, "speakers"),
                Array(root, "groups").Select(ReadGroup).ToArray(),
                ReadAgentChatter(root),
                Optional(root, "ambient").Select(ReadLine).ToArray());
            Validate(content);
            return content;
        }
    }

    private static PrologueTiming ReadTiming(JsonElement root)
    {
        var d = PrologueTiming.Default;
        if (!root.TryGetProperty("timing", out var timing))
        {
            return d;
        }

        return new PrologueTiming(
            timing.TryGetProperty("lineSeconds", out _) ? Positive(timing, "lineSeconds", 0) : d.LineSeconds,
            Positive(timing, "lineGap", d.LineGap),
            Positive(timing, "repeatDelay", d.RepeatDelay),
            Positive(timing, "ambientInterval", d.AmbientInterval));
    }

    private static ConversationGroupSpec ReadGroup(JsonElement group) => new(
        String(group, "id"),
        String(group, "zone"),
        Array(group, "beats").Select(ReadLine).ToArray(),
        Optional(group, "chatter").Select(ReadLine).ToArray(),
        ReadMap(group, "seats"),
        group.TryGetProperty("startOffset", out var offset) ? Number(offset, "startOffset") : 0);

    private static LineSpec ReadLine(JsonElement line) => new(
        String(line, "line"),
        String(line, "speaker"),
        line.TryGetProperty("seconds", out var seconds) ? Number(seconds, "seconds") : null,
        line.TryGetProperty("after", out _) ? String(line, "after") : null);

    private static Dictionary<string, IReadOnlyList<string>> ReadAgentChatter(JsonElement root)
    {
        var result = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        if (root.TryGetProperty("agentChatter", out var chatter))
        {
            foreach (var agent in chatter.EnumerateObject())
            {
                result[agent.Name] = agent.Value.EnumerateArray().Select(v => v.GetString() ?? string.Empty).ToArray();
            }
        }

        return result;
    }

    private static Dictionary<string, string> ReadMap(JsonElement element, string name)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (element.TryGetProperty(name, out var map))
        {
            foreach (var entry in map.EnumerateObject())
            {
                result[entry.Name] = entry.Value.GetString() ?? string.Empty;
            }
        }

        return result;
    }

    private static void Validate(PrologueContent content)
    {
        if (content.Groups.Count == 0)
        {
            Fail("List at least one conversation group.");
        }

        Unique(content.Groups.Select(g => g.Id), "group ID");
        Unique(content.Groups.Select(g => g.ZoneId), "zone");
        var lines = content.Groups.SelectMany(g => g.Beats.Concat(g.Chatter)).Concat(content.Ambient).ToList();
        lines.AddRange(content.AgentChatter.SelectMany(a => a.Value.Select(id => new LineSpec(id, a.Key))));
        Unique(lines.Select(l => l.LineId), "line ID");

        foreach (var group in content.Groups)
        {
            if (group.Beats.Count == 0)
            {
                Fail($"Group '{group.Id}' needs at least one required beat.");
            }

            foreach (var beat in group.Beats.Where(b => SpeakerIds.IsValid(b.SpeakerId) && SpeakerIds.IsFiller(b.SpeakerId)))
            {
                Fail($"Beat '{beat.LineId}' must be said by an agent, static or scripted speaker, not '{beat.SpeakerId}'.");
            }

            foreach (var line in group.Chatter.Where(c => c.After is not null && group.Beats.All(b => b.LineId != c.After)))
            {
                Fail($"Chatter '{line.LineId}' answers '{line.After}', which is not a beat of group '{group.Id}'.");
            }

            foreach (var line in group.Beats.Concat(content.Ambient).Where(l => l.After is not null))
            {
                Fail($"Only chatter may say which beat it answers; remove \"after\" from '{line.LineId}'.");
            }

            foreach (var seat in group.Seats.Where(s => string.IsNullOrWhiteSpace(s.Value)))
            {
                Fail($"Seat for '{seat.Key}' in group '{group.Id}' needs a marker name.");
            }
        }

        var speakers = content.Groups.SelectMany(g => g.Speakers).Concat(lines.Select(l => l.SpeakerId)).Distinct();
        foreach (var speaker in speakers)
        {
            if (!SpeakerIds.IsValid(speaker))
            {
                Fail($"'{speaker}' is not a speaker ID (agent:*, static:*, scripted:* or filler:*).");
            }

            if (!content.SpeakerNames.TryGetValue(speaker, out var name) || string.IsNullOrWhiteSpace(name))
            {
                Fail($"Give speaker '{speaker}' a display name key under \"speakers\".");
            }
        }

        foreach (var agent in content.AgentChatter.Keys.Where(k => !SpeakerIds.IsValid(k) || !SpeakerIds.IsAgent(k)))
        {
            Fail($"agentChatter key '{agent}' is not an agent speaker ID.");
        }
    }

    private static void Unique(IEnumerable<string> values, string what)
    {
        var duplicate = values.GroupBy(v => v, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            Fail($"Duplicate {what} '{duplicate.Key}'.");
        }
    }

    private static IEnumerable<JsonElement> Array(JsonElement element, string name) =>
        element.TryGetProperty(name, out var array) && array.ValueKind == JsonValueKind.Array
            ? array.EnumerateArray().ToArray()
            : throw new FormatException($"prologue.json: \"{name}\" must be an array.");

    private static IEnumerable<JsonElement> Optional(JsonElement element, string name) =>
        element.TryGetProperty(name, out _) ? Array(element, name) : [];

    private static string String(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!
            : throw new FormatException($"prologue.json: \"{name}\" must be a non-empty string.");

    private static double Number(JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Number && value.GetDouble() >= 0
            ? value.GetDouble()
            : throw new FormatException($"prologue.json: \"{name}\" must be a non-negative number.");

    private static double Positive(JsonElement element, string name, double fallback)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            return fallback;
        }

        var number = Number(value, name);
        return number > 0 ? number : throw new FormatException($"prologue.json: \"{name}\" must be above zero.");
    }

    private static void Fail(string message) => throw new FormatException($"prologue.json: {message}");
}
