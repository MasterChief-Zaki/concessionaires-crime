using System.Collections.Generic;
using System.Linq;

namespace Concessionaire.Core.Case;

/// <summary>A clue. <see cref="Implicates"/> is the id of the person it points at (an agent, or a static NPC for scene evidence); <see cref="Clears"/> is the id of the evidence it explains away.</summary>
public sealed record EvidencePiece(string Id, string TextKey, string? Implicates, string? Clears)
{
    /// <summary>Scene evidence only: the room it lies in, shown on its board card; null when the template does not say.</summary>
    public string? RoomId { get; init; }

    /// <summary>For a physical clue that also appears in a puzzle reward, the id of that reward.</summary>
    public string? Corroborates { get; init; }

    /// <summary>
    /// Scene evidence only: the killers in whose runs it lies at the scene, such as a clue object that differs by killer;
    /// null or empty for every run.
    /// </summary>
    public IReadOnlyList<string>? Killers { get; init; }

    /// <summary>Whether this scene piece lies at the scene when <paramref name="killerId"/> is the killer.</summary>
    public bool InRun(string killerId) => Killers is not { Count: > 0 } killers || killers.Contains(killerId);
}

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
    /// <summary>
    /// Found at the scene by examining an object rather than by solving a puzzle; none when the template lists none.
    /// Each lies in every run unless it names its <see cref="EvidencePiece.Killers"/>.
    /// </summary>
    public IReadOnlyList<EvidencePiece> SceneEvidence { get; init; } = [];

    /// <summary>The scene evidence lying at the scene when <paramref name="killerId"/> is the killer, in template order.</summary>
    public IReadOnlyList<EvidencePiece> SceneEvidenceFor(string killerId) =>
        (SceneEvidence ?? []).Where(p => p is not null && p.InRun(killerId)).ToList().AsReadOnly();

    /// <summary>
    /// Maps an agent id to short phrases of their confession, by locale (<see cref="Localization.Locales.All"/>). The leak guard blocks
    /// every one of them, in every locale, while the killer's secret is locked.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>> KillerSecretPhrases { get; init; } =
        new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>>();
}
