using System;
using System.Collections.Generic;
using System.IO;
using Concessionaire.Core.Case;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Save;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Prologue;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Core;

/// <summary>
/// The closing steps, from the accusation to the menu (<see cref="ClosingOrder"/>). The case is kept beside its save at
/// each step, so a player who leaves comes back to it (<see cref="ResumeClosing"/>); once the closing is seen through,
/// both go. Each scene shows the step of <see cref="Closing"/> and asks for <see cref="NextClosing"/>. Every way back to
/// the menu is <see cref="NextClosing"/> or <see cref="LeaveClosing"/>, and from anywhere else in a run
/// <see cref="ToMenu"/>.
/// </summary>
public static partial class GameFlow
{
    public const string ChapterScene = "res://scenes/chapter.tscn";
    public const string AnnexScenePath = "res://levels/annex/annex.tscn";

    /// <summary>The scenes of this closing that could not be read. The last screen takes their place.</summary>
    private static readonly HashSet<string> Unreadable = [];

    private static ClosedCase? _closing;

    /// <summary>The language <see cref="_closing"/> is worded in.</summary>
    private static string? _closingLocale;

    /// <summary>
    /// The case being closed, in the player's language and at its step; null when none is. It follows a change of
    /// language, so ask for it again after one rather than keep it.
    /// </summary>
    public static ClosedCase? Closing
    {
        get
        {
            var locale = SettingsService.Instance.CurrentLocale.Code;
            if (_closing is { } closed && _closingLocale != locale)
            {
                _closingLocale = locale;
                try
                {
                    _closing = Word(closed, locale);
                }
                catch (Exception exception) when (IsWordless(exception))
                {
                    GD.PushError($"[flow] the closed case stays in its old words: {exception.Message}");
                }
            }

            return _closing;
        }
    }

    /// <summary>The accusation is made: the case is kept beside its save, and its first step comes.</summary>
    public static void CaseClosed(ClosedCase closed)
    {
        ArgumentNullException.ThrowIfNull(closed);
        Unreadable.Clear();
        _closingLocale = null;
        _closing = closed with { Step = ClosingOrder.First(closed.NameIsRight) };
        SaveService.Instance.WriteClosed(_closing);
        GD.Print($"[flow] the {closed.Mode} case is closed; first the {_closing.Step}");
        Lead(SceneOf(_closing));
    }

    /// <summary>
    /// On to the next step. A step that the same scene shows (the report after the verdict, or inside the chapter) changes
    /// only <see cref="Closing"/>, and the scene shows it. False, with nothing changed, while the screen is changing or
    /// when no case is being closed.
    /// </summary>
    public static bool NextClosing()
    {
        if (_closing is not { } closed || SceneFader.Instance.IsBusy)
        {
            return false;
        }

        var from = SceneOf(closed);
        Reach(closed with { Step = ClosingOrder.Next(closed.Step, closed.NameIsRight) });
        if (_closing is null)
        {
            ToMenu();
        }
        else if (SceneOf(_closing) is var to && to != from)
        {
            Lead(to);
        }

        return true;
    }

    /// <summary>
    /// Back to the menu from any step. The case is kept to go on with, unless only the menu was still to come: then the
    /// closing is seen through.
    /// </summary>
    public static void LeaveClosing()
    {
        if (_closing is { } closed && ClosingOrder.Next(closed.Step, closed.NameIsRight) == ClosingStep.Menu)
        {
            Reach(closed with { Step = ClosingStep.Menu });
        }

        ToMenu();
    }

    /// <summary>
    /// Takes up a closing that was left, at its step. False, with nothing changed, when there is none beside this save or
    /// the screen is changing. It needs no model, so ask before the model is checked.
    /// </summary>
    public static bool ResumeClosing(SaveMode mode, string? offlineCaseId = null)
    {
        if (SceneFader.Instance.IsBusy || SaveService.Instance.ReadClosed(mode, offlineCaseId) is not { } closed)
        {
            return false;
        }

        try
        {
            var locale = SettingsService.Instance.CurrentLocale.Code;
            _closing = Word(closed, locale);
            _closingLocale = locale;
            Unreadable.Clear();
        }
        catch (Exception exception) when (IsWordless(exception))
        {
            GD.PushError($"[flow] the closed case cannot be worded again: {exception.Message}");
            return false;
        }

        GD.Print($"[flow] the closing of the {mode} case goes on with the {closed.Step}");
        Lead(SceneOf(_closing));
        return true;
    }

    /// <summary>Comes to a step: the record follows, or goes with the save once the closing is seen through.</summary>
    private static void Reach(ClosedCase closed)
    {
        if (!ClosingOrder.IsReached(closed.Step, closed.NameIsRight))
        {
            SaveService.Instance.WriteClosed(closed);
        }
        else if (!ClosingOrder.IsReached(_closing!.Step, closed.NameIsRight))
        {
            SaveService.Instance.Delete(closed.Mode, closed.OfflineCaseId);
        }

        GD.Print($"[flow] the closing comes to the {closed.Step}");
        _closing = closed.Step == ClosingStep.Menu ? null : closed;
    }

    /// <summary>
    /// The one way from a run to the menu, whichever screen it is taken from: nothing of the run is left behind but its
    /// save, and its case is no longer written or played.
    /// </summary>
    public static void ToMenu()
    {
        _closing = null;
        CaseGenerationService.Instance.Cancel();
        Lead(PauseCard.MenuScene);
    }

    /// <summary>
    /// What to show when <paramref name="scene"/> cannot be read, or null when nothing takes its place. A closing step
    /// goes on with the last screen, which can show any of them.
    /// </summary>
    public static string? StandInFor(string scene)
    {
        if (_closing is not { } closed || scene is not (ChapterScene or AnnexScenePath))
        {
            return null;
        }

        Unreadable.Add(scene);
        return SceneOf(closed);
    }

    /// <summary>The scene that shows a step. Without its own to open, the last screen takes its place.</summary>
    private static string SceneOf(ClosedCase closed) => closed.Step switch
    {
        ClosingStep.Chapter or ClosingStep.Report when closed.NameIsRight && Opens(ChapterScene) => ChapterScene,
        ClosingStep.Annex when Opens(AnnexScenePath) => AnnexScenePath,
        ClosingStep.Menu => PauseCard.MenuScene,
        _ => DebriefScreen.ScenePath,
    };

    private static bool Opens(string scene) => ResourceLoader.Exists(scene) && !Unreadable.Contains(scene);

    /// <summary>Changes to <paramref name="scene"/>, also when a change is under way: a request is never dropped.</summary>
    private static void Lead(string scene)
    {
        var fader = SceneFader.Instance;
        if (fader.IsBusy && fader.Target == scene)
        {
            return;
        }

        fader.GetViewport().GuiReleaseFocus();
        if (!fader.Redirect(scene))
        {
            fader.ChangeScene(scene);
        }
    }

    /// <summary>The case with every text the game can look up in <paramref name="locale"/>.</summary>
    private static ClosedCase Word(ClosedCase closed, string locale) => closed.Mode == SaveMode.Tutorial
        ? closed.Worded(TutorialCaseLoader.Load(closed.OfflineCaseId!, closed.Debrief.KillerId, locale))
        : closed.Worded(InvestigationScene.LoadContent().Template, new GodotLineText(), locale);

    private static bool IsWordless(Exception exception) =>
        exception is ArgumentException or InvalidOperationException or FormatException or IOException or CaseGenerationException;
}
