using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// TEST TOOL, not gameplay. Plays one whole case through the real investigation UI as a stand-in
/// player and exits 0 only if it got from the first prop to the debrief and back to the menu.
/// <para>
/// Only <see cref="ScreenshotRunner"/> creates it, and only in a debug build started with
/// <c>--test-drive --shots=DIR --scene=res://scenes/investigation/investigation.tscn</c> and either
/// <c>--case=FILE</c> (played on the offline <see cref="DebugChatModel"/>) or <c>--tutorial</c> (the offline
/// Tutorial, which must never make or ask for a network model).
/// </para>
/// <para>
/// Real input events, through <see cref="KeyPresses"/>: E to pick up each prop and to talk, typing the
/// answer and Ctrl+Enter to submit it, Esc to put a panel down, Tab for the board, Enter to press the
/// focused button, the arrow keys to move focus, and Enter on the debrief's Back button.
/// Not input: the investigator is stood in front of each prop and person (<c>PlaceAt</c>, the same call
/// the debug <c>--view=</c> uses) because walking the villa is the prologue drive's job, and the driver
/// never turns the camera except in that same placement. Everything else is read, not driven.
/// </para>
/// Any failed wait ends the run with one <c>[test-drive] FAILED:</c> line and a non-zero exit.
/// </summary>
public partial class InvestigationTestDriver : Node
{
    private const double Patience = 25;
    private const double WatchdogSeconds = 15 * 60;

    private static readonly Dictionary<string, string> Explanations = new(StringComparer.Ordinal)
    {
        ["en_GB"] = "Samir owed the moneylender, and the champagne on his cuff shows he lied when he claimed he never left the hall.",
        ["ar_EG"] = "سمير كان مديون للمرابي، والشمبانيا اللي على الكم بتقول إنه كدب لما ادعى إنه ماسابش الصالة.",
        ["fr"] = "Samir avait une dette envers l’usurier, et le champagne sur sa manchette prouve qu’il a menti en disant n’avoir jamais quitté le salon.",
    };

    private static readonly Dictionary<string, string> CaseExplanations = new(StringComparer.Ordinal)
    {
        ["en_GB"] = "The evidence on the board points to him: he had the means and the chance, and his story does not hold.",
        ["ar_EG"] = "الأدلة اللي على اللوحة بتشاور عليه: كان معاه الوسيلة والفرصة، وحكايته مش مظبوطة.",
        ["fr"] = "Les preuves du tableau mènent à lui : il avait le moyen et l’occasion, et son récit ne tient pas.",
    };

    private static readonly Dictionary<string, string> Lines = new(StringComparer.Ordinal)
    {
        ["en_GB"] = "Where were you when the glasses were filled?",
        ["ar_EG"] = "كنت فين لما الكاسات اتملت؟",
        ["fr"] = "Où étiez-vous quand on a rempli les coupes ?",
    };

    private readonly string _shots;
    private readonly List<string> _heard = [];
    private InvestigationScene _scene = null!;
    private string _locale = "en_GB";
    private int _shotNumber;

    public InvestigationTestDriver(string shots)
    {
        _shots = shots.TrimEnd('/', '\\');
    }

    public InvestigationTestDriver()
        : this(string.Empty)
    {
    }

    private sealed class DriveFailure(string message) : Exception(message);

    public override void _Ready()
    {
        Name = "InvestigationTestDriver";
        ProcessMode = ProcessModeEnum.Always;
        DirAccess.MakeDirRecursiveAbsolute(_shots);
        Callable.From(Start).CallDeferred();
    }

    private async void Start()
    {
        // Real time, whatever --timescale says: a run that hangs must still end.
        GetTree().CreateTimer(WatchdogSeconds, processAlways: true, processInPhysics: false, ignoreTimeScale: true).Timeout += () =>
        {
            GD.PushError("[test-drive] FAILED: watchdog");
            GD.Print("[test-drive] FAILED: watchdog");
            GetTree().Quit(1);
        };
        try
        {
            await Run();
            GD.Print("[test-drive] PASSED");
            GetTree().Quit(0);
        }
        catch (DriveFailure failure)
        {
            GD.PushError($"[test-drive] FAILED: {failure.Message}");
            GD.Print($"[test-drive] FAILED: {failure.Message}");
            GetTree().Quit(1);
        }
        catch (Exception exception)
        {
            GD.PushError($"[test-drive] FAILED: unexpected {exception.GetType().Name}: {exception.Message}");
            GD.Print($"[test-drive] FAILED: unexpected {exception}");
            GetTree().Quit(1);
        }
    }

    private async Task Run()
    {
        var cases = CaseGenerationService.Instance;
        var tutorial = cases.Tutorial is not null;
        await WaitFor(() => InvestigationScene.Current is { Session: not null, Desk: not null } s && s.IsNodeReady(), 40, "the investigation did not open");
        _scene = InvestigationScene.Current!;
        var session = _scene.Session!;
        _locale = SettingsService.Instance.CurrentLocale.Code;
        var killer = cases.ActiveCase!.KillerId;
        session.PlayerHeard += m => _heard.Add(m.Command.SenderId);
        GD.Print($"[test-drive] {(tutorial ? "tutorial" : "case")} drive, locale {_locale}, killer {killer}");
        Require(AgentModels.NetworkModelsCreated == 0 && (!tutorial || AgentModels.NetworkRequests == 0), "a network model was made before the drive began");

        await Seconds(2.0);
        await Shot("start");
        await PauseAndResume();

        var first = true;
        foreach (var slotId in _scene.Props.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            await SolveSlot(slotId, first);
            first = false;
        }

        foreach (var npcId in _scene.Npcs.Keys.OrderByDescending(k => session.Agents.ContainsKey(k) || cases.Tutorial?.Template.Agents.Contains(k) == true).ThenBy(k => k, StringComparer.Ordinal))
        {
            await TalkTo(npcId);
        }

        await Accuse(killer, tutorial);
        await Debrief();

        // The offline Tutorial never made or asked for a network model; a debug case used the debug model.
        Require(AgentModels.NetworkModelsCreated == 0, $"{AgentModels.NetworkModelsCreated} HTTP model(s) were created");
        if (tutorial)
        {
            Require(AgentModels.NetworkRequests == 0, $"a network model was asked for {AgentModels.NetworkRequests} time(s) in the offline Tutorial");
        }

        GD.Print($"[test-drive] no HTTP model was created ({AgentModels.NetworkRequests} requests)");
    }

    private async Task SolveSlot(string slotId, bool first)
    {
        var session = _scene.Session!;
        var prop = _scene.Props[slotId];
        await Stand(prop, $"the prop of {slotId}");
        if (first)
        {
            await Seconds(0.6);
            await Shot("prop_prompt");
        }

        await KeyPresses.Send(this, "e");
        await WaitFor(() => _scene.PuzzlePanel.OpenSlot == slotId, 5, $"E did not pick up {slotId}");
        await Seconds(0.8);
        Require(GetViewport().GuiGetFocusOwner() is TextEdit, $"{slotId}: the answer box does not have focus when the puzzle opens");
        await Shot($"{slotId}_open");

        var answer = session.CurrentPuzzle(slotId).ReferenceAnswer;
        await KeyPresses.Type(this, answer);
        await Shot($"{slotId}_typed");

        // The first answer goes in with Ctrl+Enter, the rest with the pad's Start button.
        await KeyPresses.Send(this, first ? "ctrl+enter" : "padstart");
        await Seconds(0.4);
        if (!session.Progress(slotId).Solved)
        {
            await Shot($"{slotId}_judging");
        }

        await WaitFor(() => session.Progress(slotId).Solved, Patience, $"{slotId} was not solved by its reference answer \"{answer}\"");
        await Seconds(0.7);
        await Shot($"{slotId}_solved");
        await KeyPresses.Send(this, "esc");
        await WaitFor(() => !_scene.PanelOpen, 5, $"Esc did not put {slotId} down");
        Require(_scene.Pause is null && !GetTree().Paused, $"the Esc that put {slotId} down also put the pause card up");
        GD.Print($"[test-drive] solved {slotId}");
    }

    /// <summary>Esc with no panel open puts the pause card up; Esc puts it down, and so does Enter on Resume.</summary>
    private async Task PauseAndResume()
    {
        await KeyPresses.Send(this, "esc");
        await WaitFor(() => _scene.Pause is not null && GetTree().Paused, 5, "Esc did not put the pause card up");
        Require(!_scene.Player.InputEnabled, "the investigator still walks under the pause card");
        Require(Input.MouseMode == Input.MouseModeEnum.Visible, "the mouse is not free under the pause card");
        await Seconds(0.8);
        Require(FocusName() == "ResumeButton", $"Resume does not have focus on the pause card (focus: {FocusName()})");
        await Shot("pause");
        await KeyPresses.Send(this, "esc");
        await WaitFor(() => _scene.Pause is null && !GetTree().Paused, 5, "Esc did not put the pause card down");
        Require(_scene.Player.InputEnabled, "the investigator cannot walk after the pause card");
        Require(Input.MouseMode == Input.MouseModeEnum.Captured, "the mouse was not taken back after the pause card");

        await KeyPresses.Send(this, "esc");
        await WaitFor(() => _scene.Pause is not null, 5, "Esc did not put the pause card up again");
        await Seconds(0.5);
        await KeyPresses.Send(this, "enter");
        await WaitFor(() => _scene.Pause is null && !GetTree().Paused, 5, "Enter on Resume did not put the pause card down");
        GD.Print("[test-drive] the pause card went up and down");
    }

    private async Task TalkTo(string npcId)
    {
        var heardBefore = _heard.Count(h => h == npcId);
        await Stand(_scene.Npcs[npcId], $"{npcId}");
        await KeyPresses.Send(this, "e");
        await WaitFor(() => _scene.ConversationPanel.OpenNpc == npcId, 5, $"E did not start talking to {npcId}");
        await Seconds(0.8);
        await Shot($"talk_{npcId}_open");

        var panel = _scene.ConversationPanel;
        if (panel.FindChild("Menu", recursive: true, owned: false) is not null)
        {
            Require(GetViewport().GuiGetFocusOwner() is QuestionButton, $"{npcId}: the first question does not have focus");
            await KeyPresses.Send(this, "enter");
            await WaitFor(() => _heard.Count(h => h == npcId) > heardBefore, Patience, $"{npcId} did not answer the menu question");
            GD.Print($"[test-drive] {npcId} answered a menu question");
        }
        else
        {
            Require(GetViewport().GuiGetFocusOwner() is LineEdit, $"{npcId}: the field does not have focus");
            await KeyPresses.Type(this, Lines[_locale]);
            await Shot($"talk_{npcId}_typed");
            await KeyPresses.Send(this, "enter");
            await WaitFor(() => _heard.Count(h => h == npcId) > heardBefore, 60, $"{npcId} did not reply to the typed line");
            GD.Print($"[test-drive] {npcId} replied to a typed line");
        }

        await Seconds(1.0);
        await Shot($"talk_{npcId}_answered");
        await KeyPresses.Send(this, "esc");
        await WaitFor(() => !_scene.PanelOpen, 5, $"Esc did not leave {npcId}");
        Require(_scene.Pause is null && !GetTree().Paused, $"the Esc that left {npcId} also put the pause card up");
    }

    private async Task Accuse(string killer, bool tutorial)
    {
        var session = _scene.Session!;
        var board = _scene.Board;
        await KeyPresses.Send(this, "tab");
        await WaitFor(() => board.IsOpen, 5, "Tab did not open the evidence board");
        await Seconds(1.0);
        await Shot("board");
        Require(GetViewport().GuiGetFocusOwner()?.Name == "ui_board_accuse", $"the board's Accuse button does not have focus (focus: {GetViewport().GuiGetFocusOwner()?.Name})");

        var panel = _scene.AccusationPanel;
        await KeyPresses.Send(this, "enter");
        await WaitFor(() => panel.IsOpen && !board.IsOpen, 5, "Enter on Accuse did not open the accusation");
        await Seconds(1.0);
        await Shot("accuse_choose");

        // The first suspect has focus; move along the row (leftwards in Arabic) to the killer and choose them.
        var row = panel.FindChild("Suspects", recursive: true, owned: false) ?? throw new DriveFailure("the accusation has no row of suspects");
        var advance = SettingsService.Instance.CurrentLocale.IsRightToLeft ? "left" : "right";
        var want = session.Suspects.ToList().IndexOf(killer);
        await FocusUntil(() => row.GetChildren().IndexOf(GetViewport().GuiGetFocusOwner()) == want, $"focus did not reach the portrait of {killer}", advance);
        await KeyPresses.Send(this, "enter");
        await Seconds(0.3);

        await FocusUntil(() => GetViewport().GuiGetFocusOwner() is TextEdit, "focus did not reach the explanation box", advance, advance);
        await KeyPresses.Type(this, (tutorial ? Explanations : CaseExplanations)[_locale]);
        await Shot("accuse_typed");

        // Tab and the arrows stay in the box: the pad's Start goes on (Ctrl+Enter does the same on a keyboard).
        await KeyPresses.Send(this, "padstart");
        await WaitFor(() => FocusName() is "ui_accuse_back" or "ui_accuse_confirm", 5, "Accuse did not go on to the confirm step");
        await Seconds(0.8);
        await Shot("accuse_confirm");

        await FocusUntil(() => GetViewport().GuiGetFocusOwner()?.Name == "ui_accuse_confirm", "focus did not reach the confirm button", "right", "left", "down");
        await KeyPresses.Send(this, "enter");
        await Seconds(0.5);
        if (panel.IsJudging)
        {
            await Shot("accuse_judging");
        }

        await WaitFor(() => session.AccusationMade, Patience, "the accusation was not judged");
        GD.Print("[test-drive] accusation made");
    }

    private async Task Debrief()
    {
        await WaitFor(() => Screen() is { } d && d.IsNodeReady(), 20, "the debrief did not show");
        await Seconds(3.0);
        await Shot("debrief");
        var screen = Screen()!;
        Require(screen.Visible && screen.IsVisibleInTree(), "the debrief is not visible");
        await KeyPresses.Send(this, "right,right");
        await Seconds(0.5);
        await Shot("debrief_learned");
        await KeyPresses.Send(this, "down,down,down");
        await Seconds(0.5);
        await Shot("debrief_scrolled");

        await FocusUntil(() => GetViewport().GuiGetFocusOwner() is MenuItemButton, "focus did not reach the Back to menu button", "down", "right", "left");
        await KeyPresses.Send(this, "enter");
        await WaitFor(() => MainMenu.Current is not null, 20, "Back did not return to the main menu");
        await Seconds(2.0);
        await Shot("menu");
        GD.Print("[test-drive] back at the menu");
    }

    /// <summary>
    /// Stands the investigator in front of <paramref name="target"/>, looking at it, on a spot from which the
    /// interact ray reaches it (nothing is in the way). Placement is the one thing the driver does not do by input.
    /// </summary>
    private async Task Stand(Interactable target, string what)
    {
        var player = _scene.Player;
        var bounds = Interactable.Bounds(target);
        var aim = target.GlobalTransform * bounds.GetCenter();
        var noFloor = 0;
        var other = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var distance in new[] { 1.1f, 1.4f, 0.8f, 1.7f, 0.6f })
        {
            for (var i = 0; i < 16; i++)
            {
                var angle = Mathf.Tau * i / 16;
                var flat = target.GlobalPosition + (new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * distance);
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                var space = player.GetWorld3D().DirectSpaceState;
                var down = PhysicsRayQueryParameters3D.Create(new Vector3(flat.X, aim.Y + 0.5f, flat.Z), new Vector3(flat.X, aim.Y - 3f, flat.Z), Interactable.WorldLayer);
                var hit = space.IntersectRay(down);
                if (hit.Count == 0)
                {
                    noFloor++;
                    continue;
                }

                var feet = hit["position"].AsVector3() + (Vector3.Up * 0.02f);
                player.PlaceAt(feet, 0);
                var eye = player.Camera.GlobalPosition;
                var forward = (aim - eye).Normalized();
                player.PlaceAt(feet, Mathf.Atan2(-forward.X, -forward.Z), Mathf.Asin(Mathf.Clamp(forward.Y, -1f, 1f)));
                for (var frame = 0; frame < 3; frame++)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                }

                if (ReferenceEquals(player.Focus, target))
                {
                    return;
                }

                var seen = player.Focus is { } f ? f.Name.ToString() : "nothing";
                other[seen] = other.GetValueOrDefault(seen) + 1;
            }
        }

        throw new DriveFailure($"no spot in the house reaches {what} at {target.GlobalPosition} (no floor {noFloor}; saw {string.Join(", ", other.Select(o => $"{o.Key} x{o.Value}"))})");
    }

    /// <summary>Presses <paramref name="keys"/> in turn, trying each until <paramref name="reached"/>; gives up after a few rounds.</summary>
    private async Task FocusUntil(Func<bool> reached, string failure, params string[] keys)
    {
        for (var round = 0; round < 4 && !reached(); round++)
        {
            foreach (var key in keys)
            {
                if (reached())
                {
                    return;
                }

                await KeyPresses.Send(this, key);
            }
        }

        Require(reached(), $"{failure} (focus: {GetViewport().GuiGetFocusOwner()?.Name ?? "none"})");
    }

    private DebriefScreen? Screen() =>
        GetTree().CurrentScene?.FindChildren("*", "Control", recursive: true, owned: false).OfType<DebriefScreen>().FirstOrDefault();

    private string FocusName() => GetViewport().GuiGetFocusOwner()?.Name.ToString() ?? string.Empty;

    private static void Require(bool condition, string failure)
    {
        if (!condition)
        {
            throw new DriveFailure(failure);
        }
    }

    private async Task WaitFor(Func<bool> condition, double seconds, string failure)
    {
        var deadline = Time.GetTicksMsec() + (ulong)(seconds * 1000 / Engine.TimeScale);
        while (!condition())
        {
            if (Time.GetTicksMsec() > deadline)
            {
                throw new DriveFailure(failure);
            }

            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    private async Task Seconds(double seconds) => await ToSignal(GetTree().CreateTimer(seconds, processAlways: true), SceneTreeTimer.SignalName.Timeout);

    private async Task Shot(string name)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var image = GetViewport().GetTexture().GetImage();
        _shotNumber++;
        var path = $"{_shots}/{_shotNumber.ToString("00", CultureInfo.InvariantCulture)}_{name}.png";
        var error = image.SavePng(path);
        GD.Print(error == Error.Ok ? $"[test-drive] saved {image.GetWidth()}x{image.GetHeight()} {path}" : $"[test-drive] capture failed: {error}");
    }
}
