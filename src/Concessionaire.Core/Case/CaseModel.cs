using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Concessionaire.Core.Case;

[JsonConverter(typeof(JsonStringEnumConverter<PuzzleType>))]
public enum PuzzleType
{
    Document,
    Sequence,
    Match,
    Contradiction,
}

public sealed record TopicIdea(
    string Id,
    string Title,
    string Explanation,
    string Rubric,
    IReadOnlyList<string> Misconceptions,
    int Difficulty);

/// <summary>Puzzle text. <see cref="Items"/> holds the entries for Sequence and Match puzzles, and is empty otherwise.</summary>
public sealed record PuzzleContent(string PropText, string Question, string ReferenceAnswer, IReadOnlyList<string> Items);

public sealed record SlotContent(string SlotId, string IdeaId, PuzzleContent Original, PuzzleContent Remedial);

public sealed record NpcTopicLine(string NpcId, string IdeaId, string Question, string Answer);

public sealed record GeneratedCase(
    int Version,
    string Topic,
    string Locale,
    string KillerId,
    string InvestigatorName,
    IReadOnlyList<TopicIdea> Ideas,
    IReadOnlyList<SlotContent> Slots,
    IReadOnlyList<NpcTopicLine> NpcLines,
    DateTimeOffset CreatedAt);
