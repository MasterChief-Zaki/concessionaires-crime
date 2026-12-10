using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Concessionaire.Core.Case;

namespace Concessionaire.Core.Tests.Case;

/// <summary>Shared test data: the shipped template, canned tool payloads and a valid case.</summary>
internal static class CaseSamples
{
    public static CaseTemplate Template() => CaseJson.DeserializeTemplate(
        File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", "investigation", "case_template.json")));

    public static string IdeasJson(int count) => JsonSerializer.Serialize(new
    {
        ideas = Enumerable.Range(1, count).Select(i => new
        {
            id = $"idea-{i}",
            title = $"Idea {i}",
            explanation = $"Explanation {i}",
            rubric = $"Correct understanding {i}",
            misconceptions = new[] { $"Wrong {i}" },
            difficulty = i,
        }),
    });

    public static bool NeedsItems(PuzzleType type) => type is PuzzleType.Sequence or PuzzleType.Match;

    public static string Answer(string slotId, string version) => $"Answer for {slotId} {version}";

    public static readonly string[] Steps = { "first", "second", "third", "fourth" };

    public static readonly string[] Lefts = { "L1", "L2", "L3", "L4" };

    public static readonly string[] Rights = { "R1", "R2", "R3", "R4" };

    private static object Puzzle(string slotId, PuzzleType type, string version) => new
    {
        propText = $"Prop for {slotId} {version}",
        question = $"Question for {slotId} {version}?",
        referenceAnswer = Answer(slotId, version),
        items = type == PuzzleType.Sequence ? Steps : Array.Empty<string>(),
        pairs = type == PuzzleType.Match ? Lefts.Zip(Rights, (l, r) => new { left = l, right = r }).ToArray() : Array.Empty<object>(),
    };

    /// <summary>A valid <c>submit_puzzles</c> payload; <paramref name="tweak"/> may replace one slot's entry.</summary>
    public static string PuzzlesJson(CaseTemplate template, Func<int, object?>? tweak = null) => JsonSerializer.Serialize(new
    {
        slots = template.Slots.Select((s, i) => tweak?.Invoke(i) ?? new
        {
            slotId = s.Id,
            original = Puzzle(s.Id, s.Type, "original"),
            remedial = Puzzle(s.Id, s.Type, "remedial"),
        }),
    });

    /// <summary>A valid <c>submit_npc_lines</c> payload; <paramref name="answer"/> may override one NPC's answer.</summary>
    public static string NpcLinesJson(CaseTemplate template, Func<string, string?>? answer = null) => JsonSerializer.Serialize(new
    {
        lines = template.StaticNpcs.Select(n => new
        {
            npcId = n.NpcId,
            question = $"What do you think, {n.NpcId}?",
            answer = answer?.Invoke(n.NpcId) ?? $"A thoughtful angle from {n.NpcId}.",
        }),
    });

    public static GeneratedCase ValidCase(CaseTemplate template)
    {
        var ideas = Enumerable.Range(1, template.Slots.Count)
            .Select(i => new TopicIdea($"idea-{i}", $"Idea {i}", $"Explanation {i}", $"Rubric {i}", new[] { $"Wrong {i}" }, i))
            .ToList();
        PuzzleContent Make(SlotTemplate s, string v) => new(
            $"Prop for {s.Id} {v}",
            $"Question for {s.Id} {v}?",
            Answer(s.Id, v),
            s.Type switch
            {
                PuzzleType.Sequence => new[] { "second", "first" },
                PuzzleType.Match => new[] { "L1", "L2", "R2", "R1" },
                _ => Array.Empty<string>(),
            });
        var slots = template.Slots
            .Select((s, i) => new SlotContent(s.Id, ideas[i].Id, Make(s, "original"), Make(s, "remedial")))
            .ToList();
        var lines = template.StaticNpcs
            .Select((n, i) => new NpcTopicLine(n.NpcId, ideas[i % ideas.Count].Id, "Question?", "An angle."))
            .ToList();
        return new GeneratedCase(1, "Tides", "en_GB", template.Agents[0], "Hana", ideas, slots, lines, DateTimeOffset.UnixEpoch);
    }
}

/// <summary>Records progress reports synchronously, unlike <see cref="Progress{T}"/>.</summary>
internal sealed class RecordingProgress<T> : IProgress<T>
{
    public List<T> Reports { get; } = new();

    public void Report(T value) => Reports.Add(value);
}
