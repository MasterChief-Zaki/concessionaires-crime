using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;

namespace Concessionaire.Core.Investigation;

/// <summary>
/// What the report sheet shows beyond <see cref="DebriefData"/>. It is kept with a closed case, so it holds ids, numbers
/// and what the player, the judge or a model wrote, never text the game can look up in the player's language.
/// <see cref="ReportContent.Of"/> makes the sheet's lines from it.
/// </summary>
/// <param name="Explanation">The player's explanation of the case, as it was put to the judge.</param>
/// <param name="Slots">Every slot, in the case's order.</param>
/// <param name="Found">The ids of the evidence found, in a puzzle or at the scene.</param>
public sealed record LearningReport(string Explanation, IReadOnlyList<LearningSlot> Slots, IReadOnlyList<string> Found)
{
    /// <summary>
    /// The report with what <paramref name="judge"/> said of the first answers in <paramref name="locale"/>, as far as those
    /// are its authored words. What a model or the player wrote stays as it is.
    /// </summary>
    public LearningReport Worded(GeneratedCase c, ILearningJudge judge, string locale)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(judge);
        ArgumentException.ThrowIfNullOrWhiteSpace(locale);
        return this with { Slots = [.. Slots.Select(s => s.First is { } first && Told(s, first) is { } told ? s with { First = first with { Told = told } } : s)] };

        // The first answer was about the hand's turn wherever there was a hand to play: only an accepted one takes it away.
        string? Told(LearningSlot slot, FirstAnswer first) => c.Slots.FirstOrDefault(s => s.SlotId == slot.SlotId) is { } content
            ? judge.Feedback(slot.IdeaId, HandChecks.Playable(content.On(first.Version), first.Version == PuzzleVersion.Remedial) is not null, first.Kind, locale)
            : null;
    }
}

/// <summary>How one slot went. The properties are those of <see cref="SlotProgress"/>.</summary>
public sealed record LearningSlot(string SlotId, string IdeaId, PuzzleVersion Version, bool Solved, int Attempts)
{
    public string? Answer { get; init; }

    public FirstAnswer? First { get; init; }

    public int HandTries { get; init; }

    /// <summary>What the slot asks, in a case written by a model; null for an offline case, which is read again.</summary>
    public SlotQuestions? Questions { get; init; }
}

/// <summary>The question on each of a slot's two pages: the turn where a hand is in play, else the paper's.</summary>
public sealed record SlotQuestions(string Original, string Remedial)
{
    public static SlotQuestions Of(SlotContent slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        return new(Asked(slot.Original, easier: false), Asked(slot.Remedial, easier: true));

        static string Asked(PuzzleContent puzzle, bool easier) => HandChecks.Playable(puzzle, easier)?.Turn ?? puzzle.Question;
    }

    public string On(PuzzleVersion version) => version == PuzzleVersion.Original ? Original : Remedial;
}
