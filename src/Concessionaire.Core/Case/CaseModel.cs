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
    int Difficulty)
{
    /// <summary>The hand puzzles (<see cref="HandMechanic.Id"/>) the model found the idea fit for, best first; null when it named none.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Mechanics { get; init; }
}

/// <summary>
/// Puzzle text. <see cref="Items"/> is empty for Document and Contradiction puzzles. For Sequence it holds the steps, shuffled;
/// for Match the first half is one side in order and the second half the other side, scrambled.
/// </summary>
public sealed record PuzzleContent(string PropText, string Question, string ReferenceAnswer, IReadOnlyList<string> Items)
{
    /// <summary>The cards to work on the back of the paper, or null for paper alone, as in every case from before them.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PuzzleHand? Hand { get; init; }
}

public sealed record SlotContent(string SlotId, string IdeaId, PuzzleContent Original, PuzzleContent Remedial)
{
    public PuzzleContent On(PuzzleVersion version) => version == PuzzleVersion.Original ? Original : Remedial;
}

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
    DateTimeOffset CreatedAt)
{
    /// <summary>
    /// The topic's field, one of <see cref="TopicField.All"/>, or null when nobody named it; it only decides the rooms
    /// (<see cref="RoomMix.FieldOf"/>).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Field { get; init; }
}
