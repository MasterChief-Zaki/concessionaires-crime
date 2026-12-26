using System;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Save;
using Concessionaire.Game.Prologue;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Core;

/// <summary>
/// Follows <see cref="RunOrder"/> from scene to scene, so no scene decides for itself where the run goes: a new game
/// opens the prologue, its end the topic screen, and a chosen topic its case. The step is read from the scene on the
/// screen, or the one being loaded, so a scene opened directly by a test tool is at its own step too.
/// </summary>
public static class GameFlow
{
    /// <summary>The step of the scene on the screen, or of the one being changed to.</summary>
    public static RunStep Step => StepOf(SceneFader.Instance is { IsBusy: true, Target: { } target }
        ? target
        : (Engine.GetMainLoop() as SceneTree)?.CurrentScene?.SceneFilePath);

    /// <summary>Whether this player may skip what is on the screen: the prologue, once they have finished it before.</summary>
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
        if (!CanSkip)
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

    /// <summary>
    /// The topic is sent and its case under way (at once ready, in the Tutorial). The only place that says what comes
    /// between the topic and the investigation: today the waiting card, on the same screen. A scene that covers the
    /// wait opens from here, and ends on that card, which goes on, waits or reports as the case stands.
    /// </summary>
    public static void CaseChosen(TopicScreen screen)
    {
        ArgumentNullException.ThrowIfNull(screen);
        screen.ShowCase();
    }

    private static RunStep StepOf(string? scene) => scene switch
    {
        MainMenu.PrologueScene => RunStep.Prologue,
        DiscoveryScene.ScenePath => RunStep.Door,
        MainMenu.TopicScene => RunStep.Topic,
        MainMenu.InvestigationScene => RunStep.Investigation,
        _ => RunStep.Menu,
    };

    private static string SceneOf(RunStep step) => step switch
    {
        RunStep.Prologue => MainMenu.PrologueScene,
        RunStep.Door => DiscoveryScene.ScenePath,
        RunStep.Topic or RunStep.Case => MainMenu.TopicScene,
        RunStep.Investigation => MainMenu.InvestigationScene,
        _ => PauseCard.MenuScene,
    };
}
