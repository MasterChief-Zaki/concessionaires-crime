using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Dialogue;
using Concessionaire.Core.Prologue;

namespace Concessionaire.Core.Voice;

/// <summary>
/// The fixed lines to pre-render: prologue beats, chatter, agent stand-in chatter and ambient lines, and static NPC
/// answers (<c>a.*</c>). Player questions (<c>q.*</c>), placeholder text and missing translations are never voiced.
/// </summary>
public static class StaticVoiceLines
{
    public const string PlaceholderPrefix = "[PLACEHOLDER";
    public const string QuestionPrefix = "q.";

    /// <param name="prologue">The prologue content.</param>
    /// <param name="prologueSpeakerToCast">Content speaker ID to cast speaker ID; a key ending in <c>*</c> matches by prefix.</param>
    /// <param name="npcs">Static NPCs; each answer is spoken by the NPC (mapped through the map when listed there).</param>
    /// <param name="strings">Rows of <c>strings.csv</c> as read by <c>CsvTable.Parse</c>, header first.</param>
    /// <param name="locales">Locales to collect, e.g. en_GB, ar_EG and fr.</param>
    /// <exception cref="InvalidOperationException">A prologue speaker has no cast mapping.</exception>
    public static IReadOnlyList<VoiceLine> Collect(
        PrologueContent prologue,
        IReadOnlyDictionary<string, string> prologueSpeakerToCast,
        IEnumerable<StaticNpcDef> npcs,
        IReadOnlyList<IReadOnlyList<string>> strings,
        IEnumerable<string> locales)
    {
        ArgumentNullException.ThrowIfNull(prologue);
        ArgumentNullException.ThrowIfNull(prologueSpeakerToCast);
        ArgumentNullException.ThrowIfNull(npcs);
        ArgumentNullException.ThrowIfNull(strings);
        ArgumentNullException.ThrowIfNull(locales);

        var spoken = new List<(string LineId, string CastSpeaker)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Add(string lineId, string speaker)
        {
            if (!lineId.StartsWith(QuestionPrefix, StringComparison.Ordinal) && seen.Add(lineId))
            {
                spoken.Add((lineId, speaker));
            }
        }

        foreach (var group in prologue.Groups)
        {
            foreach (var line in group.Beats.Concat(group.Chatter))
            {
                Add(line.LineId, MapRequired(prologueSpeakerToCast, line.SpeakerId));
            }
        }

        foreach (var (speaker, lineIds) in prologue.AgentChatter)
        {
            foreach (var lineId in lineIds)
            {
                Add(lineId, MapRequired(prologueSpeakerToCast, speaker));
            }
        }

        foreach (var line in prologue.Ambient)
        {
            Add(line.LineId, MapRequired(prologueSpeakerToCast, line.SpeakerId));
        }

        foreach (var npc in npcs)
        {
            var speaker = Map(prologueSpeakerToCast, npc.Npc.Value) ?? npc.Npc.Value;
            foreach (var answer in npc.Questions.SelectMany(q => q.Answers))
            {
                Add(answer.AnswerId, speaker);
            }
        }

        var table = Index(strings);
        var result = new List<VoiceLine>();
        foreach (var locale in locales)
        {
            if (!table.Columns.TryGetValue(locale, out var column))
            {
                continue;
            }

            foreach (var (lineId, speaker) in spoken)
            {
                if (table.Rows.TryGetValue(lineId, out var row) && column < row.Count
                    && row[column] is { } text && !string.IsNullOrWhiteSpace(text)
                    && !text.TrimStart().StartsWith(PlaceholderPrefix, StringComparison.Ordinal))
                {
                    result.Add(new VoiceLine(lineId, speaker, locale, text));
                }
            }
        }

        return result;
    }

    /// <summary>The cast speaker for a content speaker ID: an exact key first, then the longest matching <c>prefix*</c> key.</summary>
    public static string? Map(IReadOnlyDictionary<string, string> map, string speakerId)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(speakerId);
        if (map.TryGetValue(speakerId, out var exact))
        {
            return exact;
        }

        string? best = null;
        var bestLength = -1;
        foreach (var (key, value) in map)
        {
            if (key.EndsWith('*') && key.Length - 1 > bestLength && speakerId.StartsWith(key[..^1], StringComparison.Ordinal))
            {
                best = value;
                bestLength = key.Length - 1;
            }
        }

        return best;
    }

    private static string MapRequired(IReadOnlyDictionary<string, string> map, string speakerId) =>
        Map(map, speakerId) ?? throw new InvalidOperationException($"Prologue speaker '{speakerId}' has no voice mapping in the cast.");

    private static (Dictionary<string, int> Columns, Dictionary<string, IReadOnlyList<string>> Rows) Index(IReadOnlyList<IReadOnlyList<string>> strings)
    {
        var columns = new Dictionary<string, int>(StringComparer.Ordinal);
        var rows = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        if (strings.Count == 0)
        {
            return (columns, rows);
        }

        for (var i = 1; i < strings[0].Count; i++)
        {
            columns[strings[0][i]] = i;
        }

        foreach (var row in strings.Skip(1))
        {
            if (row.Count > 0)
            {
                rows[row[0]] = row;
            }
        }

        return (columns, rows);
    }
}
