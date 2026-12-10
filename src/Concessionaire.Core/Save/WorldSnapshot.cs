using System.Collections.Generic;

namespace Concessionaire.Core.Save;

/// <summary>One logged question in a <see cref="WorldSnapshot"/>.</summary>
public sealed record AskSnapshot(string Asker, string Npc, string QuestionId, long Time);

/// <summary>
/// Everything a <see cref="World.WorldState"/> holds, as plain values. <see cref="Flags"/> lists only the flags that
/// are set; an unset flag reads as false. Sets are written in ordinal order; <see cref="Asks"/> keeps the log order.
/// </summary>
public sealed record WorldSnapshot(
    long Clock,
    IReadOnlyList<string> Flags,
    IReadOnlyList<string> GlobalClues,
    IReadOnlyDictionary<string, IReadOnlyList<string>> CluesByActor,
    IReadOnlyDictionary<string, string> Positions,
    IReadOnlyDictionary<string, string> ItemHolders,
    IReadOnlyList<string> Codex,
    IReadOnlyList<AskSnapshot> Asks);
