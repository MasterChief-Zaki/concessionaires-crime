using System.Collections.Generic;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Case;

namespace Concessionaire.Core.Save;

/// <summary>One slot's saved <see cref="SlotProgress"/>.</summary>
public sealed record SlotSave(string SlotId, PuzzleVersion Version, int HintLevel, bool Solved, int Attempts)
{
    /// <summary>The player's sentence that solved the slot; null while it is open, and for one solved before version 5.</summary>
    public string? Answer { get; init; }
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
}
