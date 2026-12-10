using System.Collections.Generic;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Case;

namespace Concessionaire.Core.Save;

/// <summary>One slot's saved <see cref="SlotProgress"/>.</summary>
public sealed record SlotSave(string SlotId, PuzzleVersion Version, int HintLevel, bool Solved, int Attempts);

/// <summary>
/// The state of an investigation in play, captured by <see cref="Investigation.InvestigationSession.Capture"/> and
/// loaded by <c>Resume</c>. <see cref="SolvedOrder"/> lists slot ids and <see cref="EvidenceFound"/> evidence ids, both
/// in the order they happened. <see cref="AgentMemory"/> is empty for an offline case.
/// </summary>
public sealed record InvestigationProgress(
    IReadOnlyList<SlotSave> Slots,
    IReadOnlyList<string> SolvedOrder,
    IReadOnlyList<string> EvidenceFound,
    WorldSnapshot World,
    IReadOnlyDictionary<string, AgentMemorySnapshot> AgentMemory,
    IReadOnlyList<string> UnlockedSecrets);
