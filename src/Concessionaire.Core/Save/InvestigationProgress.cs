using System.Collections.Generic;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Case;

namespace Concessionaire.Core.Save;

/// <summary>One slot's saved <see cref="SlotProgress"/>.</summary>
public sealed record SlotSave(string SlotId, PuzzleVersion Version, int HintLevel, bool Solved, int Attempts)
{
    /// <summary>The player's sentence that solved the slot; null while it is open, and for one solved before version 6.</summary>
    public string? Answer { get; init; }

    /// <summary>The slot's first answer, when it was not accepted. Save version 8 on.</summary>
    public FirstAnswer? First { get; init; }

    /// <summary>The arrangement of the cards that settled before the slot was solved, or 0. Save version 8 on.</summary>
    public int HandTries { get; init; }
}

/// <summary>
/// One hand as the player left it. Cards are named by their ids and a clue read by its card's, so it can be continued in
/// another language. What no longer fits the hand is dropped when it is laid out again.
/// </summary>
public sealed record HandSave(string SlotId, PuzzleVersion Version, IReadOnlyDictionary<string, string> Places)
{
    public string? Peg { get; init; }

    /// <summary>The card last changed.</summary>
    public string? Changed { get; init; }

    /// <summary>The card whose clue the last miss turned up.</summary>
    public string? ClueOf { get; init; }

    public bool Settled { get; init; }

    /// <summary>The different arrangements that failed (<see cref="HandArrangement.Signature"/>).</summary>
    public IReadOnlyList<string> Failures { get; init; } = [];

    /// <summary>The cards whose clue has been read.</summary>
    public IReadOnlyList<string> Read { get; init; } = [];

    /// <summary>The player's own lines on cards of ideas still open.</summary>
    public IReadOnlyDictionary<string, string> Lines { get; init; } = new Dictionary<string, string>();

    /// <summary>The different runs of a machine.</summary>
    public IReadOnlyList<string> Runs { get; init; } = [];

    /// <summary>Whether the knight has been sent on his errand.</summary>
    public bool Errand { get; init; }

    /// <summary>Whether the knight's tag hangs.</summary>
    public bool Tag { get; init; }
}

/// <summary>
/// The state of an investigation in play, captured by <see cref="Investigation.InvestigationSession.Capture"/> and
/// loaded by <c>Resume</c>. <see cref="SolvedOrder"/> lists slot ids and <see cref="EvidenceFound"/> evidence ids, both
/// in the order they happened. <see cref="AgentMemory"/> is empty for an offline case. <see cref="PrologueMemory"/> is
/// exactly the prologue lines the agents were given as things they know (empty offline); a resume gives them the same.
/// <see cref="EvidenceFound"/> holds scene evidence too, found by examining the house, in the same order as the rest.
/// Check it against a case with <see cref="ProgressValidator"/>.
/// </summary>
public sealed record InvestigationProgress(
    IReadOnlyList<SlotSave> Slots,
    IReadOnlyList<string> SolvedOrder,
    IReadOnlyList<string> EvidenceFound,
    WorldSnapshot World,
    IReadOnlyDictionary<string, AgentMemorySnapshot> AgentMemory,
    IReadOnlyList<string> UnlockedSecrets,
    IReadOnlyList<string> PrologueMemory)
{
    /// <summary>
    /// The inspection details the player has found, as <c>object.detail</c> ids (such as <c>earring.thread</c>), in
    /// the order found: an object with several details remembers the ones already turned up. Save version 3 on.
    /// </summary>
    public IReadOnlyList<string> DetailsFound { get; init; } = [];

    /// <summary>The hands of the open slots that the player has touched. Save version 7 on.</summary>
    public IReadOnlyList<HandSave> Hands { get; init; } = [];
}
