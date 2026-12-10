using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Prologue;

namespace Concessionaire.Core.Save;

/// <summary>Where the player stood: a room id, a position in metres and the look angles in degrees.</summary>
public sealed record PlayerPlace(string RoomId, float X, float Y, float Z, float Yaw, float Pitch);

/// <summary>A piece of evidence pinned to the evidence board, at a position on the board.</summary>
public sealed record BoardPin(string EvidenceId, float X, float Y);

/// <summary>A prologue line the player overheard, kept so a resumed case can give it back to the agents and the notebook.</summary>
public sealed record OverheardBeat(string? GroupId, string SpeakerId, string? LineId, string Text, string Locale)
{
    public static OverheardBeat From(OverheardLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return new OverheardBeat(line.GroupId, line.SpeakerId, line.LineId, line.Text, line.Locale);
    }
}

/// <summary>
/// The one campaign save. <see cref="CaseFile"/> is the generated case's path and <see cref="CaseHash"/> the SHA-256 of
/// its text (<see cref="SaveJson.Sha256"/>), so an edited or missing case is caught on load.
/// </summary>
public sealed record SaveGame(
    int Version,
    string CaseFile,
    string CaseHash,
    string Topic,
    string InvestigatorName,
    string Locale,
    DateTimeOffset SavedAt,
    double PlaySeconds,
    InvestigationProgress Progress,
    IReadOnlyList<BoardPin> Pins,
    IReadOnlyList<OverheardBeat> PrologueOverheard,
    PlayerPlace Player);

public enum SaveLoadStatus
{
    Ok,
    Corrupt,
    TooNew,
    Mismatch,
    Missing,
}

/// <summary>The result of loading a save. <see cref="Game"/> is set only when the status is <see cref="SaveLoadStatus.Ok"/>.</summary>
public sealed record SaveLoad(SaveLoadStatus Status, SaveGame? Game, string? Problem, bool FromBackup = false);

/// <summary>What the Campaign card shows about the save.</summary>
public sealed record SaveSummary(string InvestigatorName, string Topic, int SlotsSolved, int SlotCount, DateTimeOffset SavedAt, string Locale)
{
    internal static SaveSummary Of(SaveGame s) => new(
        s.InvestigatorName, s.Topic, s.Progress.Slots.Count(slot => slot.Solved), s.Progress.Slots.Count, s.SavedAt, s.Locale);
}
