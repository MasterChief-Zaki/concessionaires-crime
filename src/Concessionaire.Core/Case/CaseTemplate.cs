using System.Collections.Generic;

namespace Concessionaire.Core.Case;

/// <summary>A clue. <see cref="Implicates"/> is the id of the person it points at (an agent, or a static NPC for scene evidence); <see cref="Clears"/> is the id of the evidence it explains away.</summary>
public sealed record EvidencePiece(string Id, string TextKey, string? Implicates, string? Clears);

/// <summary>A puzzle location. <see cref="RewardByKiller"/> maps a killer id to the evidence id the slot reveals in that run.</summary>
public sealed record SlotTemplate(
    string Id,
    string RoomId,
    string Marker,
    PuzzleType Type,
    IReadOnlyDictionary<string, string> RewardByKiller);

public sealed record StaticNpcTemplate(string NpcId, string TestimonyDialoguePath);

/// <summary>
/// The fixed skeleton of a case. <see cref="Evidence"/> maps a killer id to every piece revealed in that run;
/// <see cref="KillerSecretKeys"/> maps an agent id to the placeholder key of their confession secret;
/// <see cref="NpcVoices"/> maps a static NPC id to a short voice description;
/// <see cref="SceneEvidence"/> lists the pieces lying at the crime scene in every run, whoever the killer.
/// </summary>
public sealed record CaseTemplate(
    IReadOnlyList<string> Agents,
    IReadOnlyList<StaticNpcTemplate> StaticNpcs,
    IReadOnlyList<SlotTemplate> Slots,
    IReadOnlyDictionary<string, IReadOnlyList<EvidencePiece>> Evidence,
    IReadOnlyDictionary<string, string> KillerSecretKeys,
    IReadOnlyDictionary<string, string> NpcVoices)
{
    /// <summary>Found at the crime scene in every run, before any puzzle; none when the template lists none.</summary>
    public IReadOnlyList<EvidencePiece> SceneEvidence { get; init; } = [];

    /// <summary>
    /// Maps an agent id to short phrases of their confession, by locale (en_GB, ar_EG, fr). The leak guard blocks
    /// every one of them, in every locale, while the killer's secret is locked.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>> KillerSecretPhrases { get; init; } =
        new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>>();
}
