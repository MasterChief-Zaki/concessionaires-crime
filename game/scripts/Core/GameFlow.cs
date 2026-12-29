using System;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Save;
using Concessionaire.Core.Settings;
using Concessionaire.Game.Arrival;
using Concessionaire.Game.Prologue;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Core;

/// <summary>
/// Follows <see cref="RunOrder"/> from scene to scene, so no scene decides for itself where the run goes: a new game
/// opens the prologue, its end the topic screen, and a chosen topic its case. The step is read from the scene on the
/// screen, or the one being loaded, so a scene opened directly by a test tool is at its own step too.
/// </summary>
public static partial class GameFlow
{
    /// <summary>The step of the scene on the screen, or of the one being changed to.</summary>
    public static RunStep Step => SceneFader.Instance is { IsBusy: true, Target: { } target } ? StepOf(target)
        : ArrivalScene.Current is { Skipped: true } ? RunStep.Case
        : StepOf((Engine.GetMainLoop() as SceneTree)?.CurrentScene?.SceneFilePath);

    /// <summary>What was written at the topic before the arrival, for a player who comes back to change it.</summary>
    private static (string Topic, string Name)? _written;

    /// <summary>Whether the house's front is there to walk up to. The simple view, for weak cards, has none.</summary>
    public static bool ShowsHouse => SettingsService.Instance.Current.WindowView == WindowView.Full && !DebugNoArrival;

    /// <summary>TEST TOOL: leaves the arrival out, to compare with it.</summary>
    public static bool DebugNoArrival { get; set; }

    /// <summary>
    /// Whether this player may skip what is on the screen: the arrival, or the prologue once they have finished it before.
    /// </summary>
    public static bool CanSkip => RunOrder.OffersSkip(Step, SaveService.Instance.PrologueFinished);

    /// <summary>
    /// A new game: the last run is forgotten and the prologue loads. A saved case is untouched until the new
    /// investigation writes its first save. False, with nothing changed, while the screen is changing already.
    /// </summary>
    public static bool NewGame(SaveMode mode)
    {
        var fader = SceneFader.Instance;
        if (fader.IsBusy)
        {
            return false;
        }

        CaseGenerationService.Instance.BeginRun(mode);
        _written = null;
        fader.SkipLine.Restart();

        // The button pressed for it stays behind the black: it must not answer a key held to skip.
        fader.GetViewport().GuiReleaseFocus();
        GD.Print($"[flow] a new {mode} game; the prologue can {(SaveService.Instance.PrologueFinished ? string.Empty : "not ")}be skipped");
        fader.ChangeScene(SceneOf(RunOrder.NewGame));
        return true;
    }

    /// <summary>The prologue is played to its end: from now on it can be skipped. On to what the player wants to learn.</summary>
    public static void PrologueEnded()
    {
        SaveService.Instance.MarkPrologueFinished();
        SceneFader.Instance.ChangeScene(SceneOf(RunOrder.Next(RunStep.Door)));
    }

    /// <summary>
    /// Skips the prologue, from its loading or anywhere in it. Nadia remembers all she would have overheard, since a
    /// prologue cannot end without it.
    /// </summary>
    public static void SkipPrologue()
    {
        if (!CanSkip || !RunOrder.IsPrologue(Step))
        {
            return;
        }

        var topic = SceneOf(RunOrder.Skip(Step));
        var memory = CaseGenerationService.Instance.Memory;
        memory.RecordAll(PrologueScene.LoadContent(PrologueScene.ContentPath));
        memory.RecordAll(PrologueScene.LoadContent(DiscoveryScene.DoorContentPath));
        PrologueScene.Current?.Leave();
        DiscoveryScene.Current?.Leave();
        DiscoveryScene.StillToSay = [];
        GD.Print($"[flow] the prologue is skipped; {memory.Beats.Count} lines remembered");
        if (!SceneFader.Instance.Redirect(topic))
        {
            SceneFader.Instance.ChangeScene(topic);
        }
    }

    /// <summary>Skips what is on the screen, if this player may: the arrival, or the prologue.</summary>
    public static void Skip()
    {
        if (Step == RunStep.Arrival)
        {
            ArrivalScene.Current?.Wait();
        }
        else
        {
            SkipPrologue();
        }
    }

    /// <summary>
    /// The topic is sent and its case under way (at once ready, in the Tutorial). The only place that says what comes
    /// between the topic and the investigation (<see cref="RunOrder.AfterTopic"/>): the arrival at the house, or the
    /// waiting card on the same screen, which goes on, waits or reports as the case stands.
    /// </summary>
    public static void CaseChosen(TopicScreen screen)
    {
        ArgumentNullException.ThrowIfNull(screen);
        if (RunOrder.AfterTopic(CaseGenerationService.Instance.ActiveCase is not null, ShowsHouse) != RunStep.Arrival)
        {
            screen.ShowCase();
            return;
        }

        _written = screen.Topic?.Lines;
        var fader = SceneFader.Instance;
        fader.SkipLine.Restart();
        fader.GetViewport().GuiReleaseFocus();
        fader.ChangeScene(SceneOf(RunStep.Arrival));
    }

    /// <summary>From the arrival back to the topic: the case is called off, and what was written is there again.</summary>
    public static void AskTopicAgain()
    {
        CaseGenerationService.Instance.Cancel();
        SceneFader.Instance.ChangeScene(SceneOf(RunStep.Topic));
    }

    /// <summary>What was written at the topic when it was last sent in this run, once.</summary>
    public static (string Topic, string Name)? TakeWritten()
    {
        var written = _written;
        _written = null;
        return written;
    }

    /// <summary>The case is ready and wanted: on to the investigation. Should that scene be missing, a card stands in for it.</summary>
    public static void OpenCase()
    {
        CaseGenerationService.Instance.MarkHandedOff();
        if (ResourceLoader.Exists(MainMenu.InvestigationScene))
        {
            SceneFader.Instance.ChangeScene(MainMenu.InvestigationScene);
            return;
        }

        GD.Print($"[cases] {MainMenu.InvestigationScene} is not built yet; showing the chapter placeholder.");
        ChapterPlaceholder.ChapterKey = "ui.case.investigation";
        SceneFader.Instance.ChangeScene(MainMenu.PlaceholderScene);
    }

    private static RunStep StepOf(string? scene) => scene switch
    {
        MainMenu.PrologueScene => RunStep.Prologue,
        DiscoveryScene.ScenePath => RunStep.Door,
        MainMenu.TopicScene => RunStep.Topic,
        ArrivalScene.ScenePath => RunStep.Arrival,
        MainMenu.InvestigationScene => RunStep.Investigation,
        _ => RunStep.Menu,
    };

    private static string SceneOf(RunStep step) => step switch
    {
        RunStep.Prologue => MainMenu.PrologueScene,
        RunStep.Door => DiscoveryScene.ScenePath,
        RunStep.Topic or RunStep.Case => MainMenu.TopicScene,
        RunStep.Arrival => ArrivalScene.ScenePath,
        RunStep.Investigation => MainMenu.InvestigationScene,
        _ => PauseCard.MenuScene,
    };
}
