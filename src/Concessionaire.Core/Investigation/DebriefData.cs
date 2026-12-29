using System.Collections.Generic;
using System.Text.Json.Serialization;
using Concessionaire.Core.Case;

namespace Concessionaire.Core.Investigation;

/// <summary>
/// The end of a case. <see cref="Solved"/> needs the right killer and sound reasoning; otherwise the case is closed
/// wrongly. <see cref="KillerChain"/> is every piece implicating the real killer, found or not; the ideas are the solved
/// slots' ideas in the order solved, then the ids of the ideas whose slots stayed unsolved.
/// </summary>
public sealed record DebriefData(
    bool Solved,
    string KillerId,
    string AccusedId,
    string Feedback,
    IReadOnlyList<EvidenceEntry> KillerChain,
    IReadOnlyList<TopicIdea> IdeasInFoundOrder,
    IReadOnlyList<string> UnsolvedIdeaIds)
{
    /// <summary>
    /// The killer's confession, in the player's language: the secret the agent kept. Null when the suspects were scripted
    /// (an offline case), as they never held one.
    /// </summary>
    public string? Confession { get; init; }

    /// <summary>The ideas whose slots stayed unsolved, in the case's order (<see cref="UnsolvedIdeaIds"/>, in full).</summary>
    public IReadOnlyList<TopicIdea> UnsolvedIdeas { get; init; } = [];

    /// <summary>What the report needs beside this, handed over once: who keeps the closed case keeps it there by itself.</summary>
    [JsonIgnore]
    public LearningReport? Report { get; init; }
}

public enum AnswerStatus
{
    /// <summary>The answer was judged; see the verdict. It counts as an attempt.</summary>
    Judged,

    /// <summary>The answer is blank. Nothing was judged.</summary>
    Blank,

    /// <summary>The answer is longer than <see cref="LearningEvaluator.MaxAnswerLength"/>. Nothing was judged.</summary>
    TooLong,

    /// <summary>The slot is already solved.</summary>
    AlreadySolved,

    /// <summary>An earlier answer to the slot is still being judged.</summary>
    Busy,

    /// <summary>The examiner could not give a verdict. It does not count as an attempt; the player may try again.</summary>
    JudgeFailed,

    /// <summary>The case is over (accused or disposed). Nothing was judged.</summary>
    Closed,
}

/// <summary>The outcome of submitting an answer. <see cref="Verdict"/> is set only when judged; <see cref="Error"/> explains a failure.</summary>
public sealed record AnswerResult(AnswerStatus Status, Verdict? Verdict = null, string? Error = null);

public enum AccusationStatus
{
    /// <summary>The accusation was judged and the case is over; see the debrief.</summary>
    Judged,

    /// <summary>The explanation is blank. The accusation was not made.</summary>
    Blank,

    /// <summary>The explanation is too long. The accusation was not made.</summary>
    TooLong,

    /// <summary>The judge could not give a verdict. The accusation was not made; the player may try again.</summary>
    JudgeFailed,

    /// <summary>
    /// Too little evidence has been found to accuse anyone (see <see cref="InvestigationSession.CanAccuse"/>). The
    /// accusation was not made; nothing was judged.
    /// </summary>
    TooEarly,
}

/// <summary>The outcome of an accusation. <see cref="Debrief"/> is set only when judged; <see cref="Error"/> explains a failure.</summary>
public sealed record AccusationResult(AccusationStatus Status, DebriefData? Debrief = null, string? Error = null);
