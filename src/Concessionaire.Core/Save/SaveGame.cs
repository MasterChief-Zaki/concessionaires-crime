using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Prologue;

namespace Concessionaire.Core.Save;

/// <summary>Where the player stood: a room id, a position in metres and the look angles in degrees.</summary>
public sealed record PlayerPlace(string RoomId, float X, float Y, float Z, float Yaw, float Pitch);

/// <summary>A piece of evidence pinned to the evidence board, at a position on the board.</summary>
public sealed record BoardPin(string EvidenceId, float X, float Y)
{
    /// <summary>The number on the card's tag; 0 in saves from before it was kept.</summary>
    public int Number { get; init; }
}

/// <summary>
/// Which game a save continues. The Campaign has one file; the Tutorial one per offline case, so no case overwrites
/// another or the Campaign.
/// </summary>
public enum SaveMode
{
    Campaign,
    Tutorial,
}

/// <summary>
/// A saved case. <see cref="CaseFile"/> is the case's Godot path (<c>user://</c> for a generated case, <c>res://</c>
/// for the tutorial; never an OS path) and <see cref="CaseHash"/> the SHA-256 of its text
/// (<see cref="SaveJson.Sha256"/>), so an edited or missing case is caught on load. <see cref="PrologueOverheard"/>
/// holds the prologue lines exactly as the prologue reported them, for the notebook, in either mode; what the agents know
/// is <see cref="InvestigationProgress.PrologueMemory"/>. A Tutorial save is offline: it holds no agent memory, and that
/// list is empty.
/// A Tutorial save also names its offline case (<see cref="OfflineCaseId"/>) and the killer drawn for the run
/// (<see cref="KillerId"/>), since the case file holds no killer of its own; both are null in a Campaign save, whose
/// case file holds its killer.
/// </summary>
public sealed record SaveGame(
    int Version,
    SaveMode Mode,
    string CaseFile,
    string CaseHash,
    string Topic,
    string InvestigatorName,
    string Locale,
    DateTimeOffset SavedAt,
    double PlaySeconds,
    InvestigationProgress Progress,
    IReadOnlyList<BoardPin> Pins,
    IReadOnlyList<OverheardLine> PrologueOverheard,
    PlayerPlace Player)
{
    public IReadOnlyList<BoardPin> ExtraPins { get; init; } = [];
    public IReadOnlyList<BoardLink> Links { get; init; } = [];

    /// <summary>The offline case a Tutorial save continues (an id in the offline case index); null for the Campaign.</summary>
    public string? OfflineCaseId { get; init; }

    /// <summary>The killer drawn when the Tutorial run began; null for the Campaign.</summary>
    public string? KillerId { get; init; }

    /// <summary>Where the case's puzzles lie; null in a save from before the rooms followed the topic.</summary>
    public IReadOnlyList<PuzzlePlace>? Places { get; init; }

    /// <summary>Whether <paramref name="path"/> is a Godot <c>user://</c> or <c>res://</c> path with no <c>..</c> segment.</summary>
    public static bool IsGodotPath(string? path) =>
        path is not null
        && (path.StartsWith("user://", StringComparison.Ordinal) || path.StartsWith("res://", StringComparison.Ordinal))
        && path.Length > path.IndexOf("://", StringComparison.Ordinal) + 3
        && !path.Split('/', '\\').Contains("..", StringComparer.Ordinal);
}

public enum SaveLoadStatus
{
    Ok,
    Corrupt,
    TooNew,
    Mismatch,
    Missing,
}

/// <summary>
/// The result of loading a save. <see cref="Game"/> is set only when the status is <see cref="SaveLoadStatus.Ok"/>; then
/// <see cref="CaseJson"/> is the case file's text that matched <see cref="SaveGame.CaseHash"/>, when the store checked it,
/// so the game need not read the file again.
/// </summary>
public sealed record SaveLoad(SaveLoadStatus Status, SaveGame? Game, string? Problem, bool FromBackup = false, string? CaseJson = null);

/// <summary>What the Campaign card shows about the save.</summary>
public sealed record SaveSummary(string InvestigatorName, string Topic, int SlotsSolved, int SlotCount, DateTimeOffset SavedAt, string Locale)
{
    internal static SaveSummary Of(SaveGame s) => new(
        s.InvestigatorName, s.Topic, s.Progress.Slots.Count(slot => slot.Solved), s.Progress.Slots.Count, s.SavedAt, s.Locale);
}
