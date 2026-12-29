using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Save;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Prologue;
using Godot;
using FileAccess = Godot.FileAccess;

namespace Concessionaire.Game.Core;

/// <summary>
/// Autoload <c>Saves</c>: the case as it is played, kept in <c>user://saves/</c> through <see cref="SaveStore"/>, one
/// file for the Campaign and one per offline case of the Tutorial (<c>caseId</c> below: the Game Development case when
/// omitted), so Continue works per case. The investigation saves on evidence found, a judged verdict, a
/// conversation or the board put down, Save and return to menu, and the window closing; and every
/// <see cref="AutosaveTimer.IntervalSeconds"/> of play with no panel up and no model call in flight, or sooner after a
/// save that failed (<see cref="AutosaveTimer"/>). Nothing is saved before the investigation (the prologue), while an
/// accusation is up or being judged, or after it.
/// <para>
/// <see cref="Continue"/> makes a loaded save the case to play and leaves it <see cref="Pending"/> for the
/// investigation to resume from.
/// </para>
/// <para>
/// Beside the saves it keeps whether this player has finished the prologue once (<see cref="PrologueProgress"/>), which
/// is what lets them skip it. A save left by an earlier version of the game is proof enough.
/// </para>
/// <para>
/// Debug builds started for a test (<c>--test-drive</c>, <c>--case=</c> or <c>--tutorial</c>) save to
/// <c>user://saves-debug/</c> instead, so a test never touches the player's own save; <c>--save-dir=</c> picks another.
/// </para>
/// </summary>
public partial class SaveService : Node
{
    public const string SaveDirectory = "user://saves/";
    public const string DebugSaveDirectory = "user://saves-debug/";

    private static SaveService? _instance;
    private readonly AutosaveTimer _timer = new();
    private string _directory = SaveDirectory;
    private PrologueProgress _progress = null!;

    public static SaveService Instance =>
        _instance ?? throw new InvalidOperationException("The Saves autoload is not ready yet.");

    /// <summary>The save folder, as a Godot path.</summary>
    public string Directory => _directory;

    /// <summary>Whether this player has played the prologue to its end once, in either mode, now or in an earlier session.</summary>
    public bool PrologueFinished { get; private set; }

    /// <summary>A save was written.</summary>
    public event Action? Saved;

    /// <summary>
    /// The case could not be saved, with why the save was asked for. Raised once per run of failures: not again until a
    /// save has been written in between.
    /// </summary>
    public event Action<string>? NotSaved;

    /// <summary>Why the last save was written (evidence, verdict, conversation, board, timer, menu, quit, start).</summary>
    public string? LastReason { get; private set; }

    /// <summary>TEST TOOL (debug builds): every save fails as if the disk refused it.</summary>
    public static bool DebugFailWrites { get; set; }

    /// <summary>TEST TOOL: how many saves <see cref="DebugFailWrites"/> has refused.</summary>
    public static int DebugRefusedWrites { get; private set; }

    /// <summary>The save <see cref="Continue"/> set up, until the investigation takes it.</summary>
    public PendingResume? Pending { get; private set; }

    public override void _EnterTree()
    {
        _instance = this;
        _directory = ChooseDirectory();
        _progress = new PrologueProgress(ProjectSettings.GlobalizePath(_directory));
        ReportMarker(_progress.AdoptSaves());
        PrologueFinished = _progress.Finished;
    }

    public override void _ExitTree()
    {
        if (_instance == this)
        {
            _instance = null;
        }
    }

    public override void _Ready() =>
        GD.Print($"[saves] saving to {_directory}; the prologue has {(PrologueFinished ? string.Empty : "not ")}been finished before");

    public override void _Process(double delta)
    {
        if (InvestigationScene.Current is not { } scene)
        {
            // Each case counts from its own start.
            _timer.Restart();
            return;
        }

        if (scene.CanAutosave && _timer.Tick(delta))
        {
            SaveNow("timer");
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest && InvestigationScene.Current is not null)
        {
            SaveNow("quit");
        }
    }

    /// <summary>The prologue was played to its end: from the next new game on, it can be skipped.</summary>
    public void MarkPrologueFinished()
    {
        if (!PrologueFinished)
        {
            PrologueFinished = true;
            ReportMarker(_progress.MarkFinished());
        }
    }

    /// <summary>The save file of <paramref name="mode"/> (and offline case), as an OS path.</summary>
    public string FilePath(SaveMode mode, string? caseId = null) => Path.Combine(
        ProjectSettings.GlobalizePath(_directory), SaveStore.FileNameFor(mode, CaseOf(mode, caseId)));

    /// <summary>What the Campaign card shows about the save of <paramref name="mode"/>, or null when there is none to read.</summary>
    public SaveSummary? Peek(SaveMode mode = SaveMode.Campaign, string? caseId = null)
    {
        try
        {
            return Store(mode, caseId).Peek();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"[saves] cannot read the {mode} save: {exception.Message}");
            return null;
        }
    }

    /// <summary>The save of <paramref name="mode"/>, checked against its case file. Never throws.</summary>
    public SaveLoad Load(SaveMode mode = SaveMode.Campaign, string? caseId = null)
    {
        try
        {
            var load = Store(mode, caseId).Read(ReadText);
            if (load.Status is not (SaveLoadStatus.Ok or SaveLoadStatus.Missing))
            {
                GD.PushWarning($"[saves] the {mode} save is {load.Status}: {load.Problem}");
            }

            return load;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new SaveLoad(SaveLoadStatus.Corrupt, null, exception.Message);
        }
    }

    /// <summary>Saves the investigation as it stands now. False, with nothing written, when it cannot be saved now.</summary>
    public bool SaveNow(string reason)
    {
        if (InvestigationScene.Current is not { } scene)
        {
            return false;
        }

        if (!scene.TryBuildSave(out var game, out var why))
        {
            // The timer only asks when nothing stands in the way of a save, so there a refusal is a failure. So is any
            // for a case that can never be saved: the player hears of it at the start, not two minutes in.
            if (reason == "timer" || scene.CannotBeSaved)
            {
                Fail(reason, why);
            }
            else
            {
                GD.Print($"[saves] not saved ({reason}): {why}");
            }

            return false;
        }

        try
        {
            if (DebugFailWrites && OS.IsDebugBuild())
            {
                DebugRefusedWrites++;
                throw new IOException("Test drive: the save was refused.");
            }

            Store(game!.Mode, game.OfflineCaseId).Write(game);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Fail(reason, exception.Message);
            return false;
        }

        _timer.Restart();
        LastReason = reason;
        GD.Print($"[saves] saved ({reason}): {game.Mode}, {game.Progress.SolvedOrder.Count} of {game.Progress.Slots.Count} solved, in {game.Player.RoomId}");
        Saved?.Invoke();
        return true;
    }

    private static void ReportMarker(string? problem)
    {
        if (problem is not null)
        {
            GD.PushWarning($"[saves] that the prologue was finished could not be written, and holds for this session only: {problem}");
        }
    }

    private void Fail(string reason, string problem)
    {
        var first = !_timer.Failing;
        if (_timer.Fail())
        {
            GD.PushError($"[saves] the save could not be written ({reason}): {problem}");
        }

        if (first)
        {
            NotSaved?.Invoke(reason);
        }
    }

    /// <summary>Removes the save of <paramref name="mode"/> and its backup: the case is over.</summary>
    public void Delete(SaveMode mode, string? caseId = null)
    {
        try
        {
            Store(mode, caseId).Delete();
            GD.Print($"[saves] the {mode} save is deleted");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"[saves] the {mode} save could not be deleted: {exception.Message}");
        }
    }

    /// <summary>
    /// Keeps a closed case beside its save, which stays, until the closing steps are seen through. False when it cannot
    /// be written: then it holds until the game is closed.
    /// </summary>
    public bool WriteClosed(ClosedCase closed)
    {
        ArgumentNullException.ThrowIfNull(closed);
        try
        {
            if (DebugFailWrites && OS.IsDebugBuild())
            {
                throw new IOException("Test drive: the record was refused.");
            }

            Store(closed.Mode, closed.OfflineCaseId).WriteClosed(closed);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"[saves] the closed {closed.Mode} case could not be written, and holds for this session only: {exception.Message}");
            return false;
        }
    }

    /// <summary>The closed case beside the save of <paramref name="mode"/>, still without its looked-up texts, or null. Never throws.</summary>
    public ClosedCase? ReadClosed(SaveMode mode, string? caseId = null)
    {
        try
        {
            return Store(mode, caseId).ReadClosed();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"[saves] the closed {mode} case cannot be read: {exception.Message}");
            return null;
        }
    }

    /// <summary>
    /// Makes a loaded save the case to play: the Tutorial offline and in the player's language, whichever it was begun in,
    /// a Campaign case from its file. The investigation resumes it from <see cref="Pending"/>. Returns null on success,
    /// else the key of the message to show.
    /// </summary>
    public string? Continue(SaveLoad load)
    {
        ArgumentNullException.ThrowIfNull(load);
        if (load is not { Status: SaveLoadStatus.Ok, Game: { } game, CaseJson: { } json })
        {
            return MessageKey(load.Status);
        }

        var cases = CaseGenerationService.Instance;
        try
        {
            if (game.Mode == SaveMode.Tutorial)
            {
                var tutorial = TutorialCaseLoader.Load(game.OfflineCaseId!, game.KillerId!, SettingsService.Instance.CurrentLocale.Code);
                cases.ResumeTutorial(tutorial, Beats(game.PrologueOverheard));
                Pending = new PendingResume(game, tutorial.Case);
            }
            else
            {
                var c = CaseJson.DeserializeCase(json);
                cases.Resume(c, game.CaseFile, Beats(game.PrologueOverheard));
                Pending = new PendingResume(game, c);
            }
        }
        catch (Exception exception) when (exception is System.Text.Json.JsonException or ArgumentException or InvalidOperationException
            or CaseGenerationException or IOException)
        {
            GD.PushError($"[saves] the save could not be continued: {exception.Message}");
            Pending = null;
            return "ui.save.corrupt";
        }

        GD.Print($"[saves] continuing the {game.Mode} case from {cases.CaseFile}");
        return null;
    }

    /// <summary>The pending save, if it continues <paramref name="c"/>; either way nothing is pending after.</summary>
    public SaveGame? TakePending(GeneratedCase c)
    {
        var pending = Pending;
        Pending = null;
        return pending is not null && ReferenceEquals(pending.Case, c) ? pending.Game : null;
    }

    /// <summary>The message the Campaign card shows for a save that cannot be continued.</summary>
    public static string MessageKey(SaveLoadStatus status) => status switch
    {
        SaveLoadStatus.TooNew => "ui.save.too_new",
        SaveLoadStatus.Mismatch => "ui.save.case_missing",
        _ => "ui.save.corrupt",
    };

    /// <summary>A Godot file's text, or null if it is not there: how the store reads a save's case file.</summary>
    public static string? ReadText(string path)
    {
        if (!FileAccess.FileExists(path))
        {
            return null;
        }

        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read)
            ?? throw new IOException($"Could not open {path}: {FileAccess.GetOpenError()}");
        return file.GetAsText();
    }

    /// <summary>The prologue's beats as the save keeps them, for the notebook: the line in the player's language.</summary>
    public static IReadOnlyList<OverheardLine> Lines(IReadOnlyList<OverheardBeat> beats, string locale)
    {
        var text = new GodotLineText();
        return beats
            .Select((b, i) => new OverheardLine(b.GroupId, b.SpeakerId, b.LineId, text.Resolve(b.LineId, locale), locale, true, 0, 0, i))
            .ToList()
            .AsReadOnly();
    }

    /// <summary>The saved prologue lines back as beats, with each speaker's name key from the prologue's content.</summary>
    private static List<OverheardBeat> Beats(IReadOnlyList<OverheardLine> lines)
    {
        IReadOnlyDictionary<string, string> names = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            names = PrologueScene.LoadContent(PrologueScene.ContentPath).SpeakerNames;
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or FormatException
            or System.Text.Json.JsonException)
        {
            GD.PushWarning($"[saves] the prologue's speaker names could not be read: {exception.Message}");
        }

        return lines
            .Where(l => l.IsBeat && l.GroupId is not null && l.LineId is not null)
            .Select(l => new OverheardBeat(l.GroupId!, l.SpeakerId, names.TryGetValue(l.SpeakerId, out var key) ? key : l.SpeakerId, l.LineId!))
            .ToList();
    }

    private static string ChooseDirectory()
    {
        if (!OS.IsDebugBuild())
        {
            return SaveDirectory;
        }

        var args = OS.GetCmdlineUserArgs();
        if (args.FirstOrDefault(a => a.StartsWith("--save-dir=", StringComparison.Ordinal)) is { } dir
            && SaveGame.IsGodotPath(dir["--save-dir=".Length..]))
        {
            return dir["--save-dir=".Length..].TrimEnd('/') + "/";
        }

        var test = args.Any(a => a is "--test-drive" or "--tutorial" || a.StartsWith("--flow-drive=", StringComparison.Ordinal)
            || a.StartsWith("--closing-drive=", StringComparison.Ordinal) || a.StartsWith("--case=", StringComparison.Ordinal)
            || a.StartsWith("--offline-case=", StringComparison.Ordinal));
        return test ? DebugSaveDirectory : SaveDirectory;
    }

    private static string? CaseOf(SaveMode mode, string? caseId) =>
        mode == SaveMode.Tutorial ? caseId ?? Concessionaire.Core.Tutorial.OfflineCaseIndex.DefaultId : null;

    private SaveStore Store(SaveMode mode, string? caseId) => new(ProjectSettings.GlobalizePath(_directory), mode, CaseOf(mode, caseId));

    /// <summary>A save set up by <see cref="Continue"/>, and the case object it continues.</summary>
    public sealed record PendingResume(SaveGame Game, GeneratedCase Case);
}
