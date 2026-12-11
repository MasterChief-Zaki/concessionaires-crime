using System;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Game.Investigation;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// TEST TOOL, not gameplay (debug builds only). Opens a panel in the investigation and works it
/// as the player would, for captures with <see cref="ScreenshotRunner"/>:
/// <list type="bullet">
/// <item><c>--open=puzzle:slot1</c> picks up a puzzle; <c>--answers="first|second"</c> submits
/// each answer in turn, waiting for each verdict but the last; <c>--reopen</c> puts the puzzle down
/// straight after the last answer and picks it up again once its verdict is in; <c>--hold</c>
/// keeps "Solved" up.</item>
/// <item><c>--open=talk:nawal</c> starts a conversation; <c>--ask=0,1</c> asks the menu's
/// questions by position; <c>--say="first|second"</c> says each line, waiting for each reply
/// but the last; <c>--reopen</c> leaves the conversation straight after and comes back.</item>
/// <item><c>--open=board</c> puts the evidence board up; <c>--open=accuse:samir</c> goes on from
/// the board to the accusation, chooses the suspect and writes <c>--explain="…"</c>;
/// <c>--step=confirm</c> stops at the confirm step, <c>--step=make</c> makes the accusation.
/// Either may first solve puzzles with <c>--solve=slot1,slot4</c> (on a <c>--case=</c> run every
/// answer is judged correct). <c>--board-keys=up,left,down</c> then presses those keys (see
/// <see cref="KeyPresses"/>).</item>
/// <item><c>--open=tabtest</c> presses Tab (and Esc, and the pad's Back) as real input events: on
/// the walk, then over the puzzle, the conversation and the accusation, logging what is open.</item>
/// </list>
/// Pair with <c>--model-delay=SECONDS</c> on a <c>--case=</c> run to catch the waiting states,
/// <c>--model-fail</c> to have every puzzle verdict fail, or <c>--accuse-fail</c> every accusation's.
/// </summary>
public partial class PanelDriver : Node
{
    private const double MaxWait = 20;

    private readonly InvestigationScene _scene;

    public PanelDriver(InvestigationScene scene)
    {
        _scene = scene;
        Name = "PanelDriver";
    }

    public PanelDriver()
        : this(null!)
    {
    }

    public override async void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        string? Arg(string name)
        {
            var prefix = "--" + name + "=";
            return args.FirstOrDefault(a => a.StartsWith(prefix, StringComparison.Ordinal))?[prefix.Length..];
        }

        bool Flag(string name) => args.Contains("--" + name);

        await Wait(1.5);
        var open = Arg("open") ?? string.Empty;
        var parts = open.Split(':', 2);

        GD.Print($"[panel-driver] {open}");
        if (open == "tabtest")
        {
            await TabTest();
            return;
        }

        if (open == "board" || parts[0] == "accuse")
        {
            await DriveBoard(Split(Arg("solve")?.Replace(',', '|')), parts.Length == 2 ? parts[1] : null, Arg("explain") ?? string.Empty, Arg("step"));
            if (Arg("board-keys") is { Length: > 0 } keys)
            {
                await Wait(0.8);
                await KeyPresses.Send(this, keys, BoardState);
            }

            return;
        }

        if (parts.Length != 2)
        {
            GD.PushError($"[panel-driver] --open={open}: expected puzzle:SLOT, talk:NPC, board or accuse:SUSPECT.");
            return;
        }

        if (parts[0] == "puzzle")
        {
            PuzzlePanel.DebugHoldSolved = Flag("hold");
            await DrivePuzzle(parts[1], Split(Arg("answers")), Flag("reopen"));
        }
        else if (parts[0] == "talk")
        {
            await DriveTalk(parts[1], Arg("ask"), Split(Arg("say")), Flag("reopen"));
        }
    }

    private static string[] Split(string? list) =>
        list?.Split('|', StringSplitOptions.RemoveEmptyEntries) ?? [];

    private async Task DrivePuzzle(string slotId, string[] answers, bool reopen)
    {
        _scene.OpenPuzzle(slotId, propAlone: false);
        var panel = _scene.PuzzlePanel;
        var desk = _scene.Desk!;
        for (var i = 0; i < answers.Length; i++)
        {
            await Wait(0.6);
            panel.DebugAnswer(answers[i]);
            GD.Print($"[panel-driver] answered {slotId}: \"{answers[i]}\"");
            var last = i == answers.Length - 1;
            if (last && reopen)
            {
                panel.Close();
                GD.Print($"[panel-driver] put {slotId} down while judging: {desk.IsJudging(slotId)}");
                await Until(() => !desk.IsJudging(slotId));
                await Wait(0.4);
                _scene.OpenPuzzle(slotId, propAlone: false);
                GD.Print($"[panel-driver] picked {slotId} up again");
            }
            else if (!last)
            {
                await Until(() => !desk.IsJudging(slotId));
            }
        }
    }

    private string BoardState()
    {
        var scrolls = _scene.Board.FindChildren("Scroll_*", "ScrollContainer", recursive: true, owned: false)
            .OfType<ScrollContainer>()
            .Select(s => $"{s.Name}={s.ScrollVertical}/{(int)s.GetVScrollBar().MaxValue}");
        return $"board {_scene.Board.IsOpen}, accusation {_scene.AccusationPanel.IsOpen}; {string.Join(", ", scrolls)}";
    }

    private string OpenState() =>
        $"board {_scene.Board.IsOpen}, puzzle {_scene.PuzzlePanel.OpenSlot ?? "-"}, talk {_scene.ConversationPanel.OpenNpc ?? "-"}, accusation {_scene.AccusationPanel.IsOpen}";

    /// <summary>Tab as the player presses it, in every situation the board must or must not open in.</summary>
    private async Task TabTest()
    {
        GD.Print($"[tabtest] walking: {OpenState()}");
        await KeyPresses.Send(this, "tab", OpenState);
        await KeyPresses.Send(this, "tab", OpenState);
        await KeyPresses.Send(this, "tab,padback", OpenState);

        _scene.OpenPuzzle("slot1", propAlone: false);
        await Wait(0.5);
        GD.Print($"[tabtest] puzzle open: {OpenState()}");
        await KeyPresses.Send(this, "tab,esc", OpenState);

        _scene.OpenConversation("nawal");
        await Wait(0.5);
        GD.Print($"[tabtest] conversation open: {OpenState()}");
        await KeyPresses.Send(this, "tab,esc", OpenState);

        await KeyPresses.Send(this, "tab", OpenState);
        _scene.Board.EmitAccuse();
        await Wait(0.5);
        GD.Print($"[tabtest] accusation open: {OpenState()}");
        await KeyPresses.Send(this, "tab,esc,padback", OpenState);
        GD.Print($"[tabtest] done: {OpenState()}");
    }

    private async Task DriveBoard(string[] solve, string? suspect, string explanation, string? step)
    {
        var desk = _scene.Desk!;
        foreach (var slotId in solve)
        {
            var result = await desk.SubmitAsync(slotId, "[debug] solved by the panel driver");
            GD.Print($"[panel-driver] solved {slotId}: {result?.Status} {result?.Verdict?.Kind}");
        }

        _scene.OpenBoard();
        GD.Print($"[panel-driver] board up: {_scene.Board.IsOpen}");
        if (suspect is null)
        {
            return;
        }

        await Wait(0.8);
        _scene.Board.EmitAccuse();
        var panel = _scene.AccusationPanel;
        await Wait(0.6);
        panel.DebugChoose(suspect, explanation);
        GD.Print($"[panel-driver] chose {suspect}");
        if (step is "confirm" or "make")
        {
            await Wait(0.6);
            panel.DebugConfirm(make: step == "make");
            GD.Print($"[panel-driver] {(step == "make" ? "made the accusation" : "at the confirm step")}");
        }
    }

    private async Task DriveTalk(string npcId, string? asks, string[] lines, bool reopen)
    {
        _scene.OpenConversation(npcId);
        var panel = _scene.ConversationPanel;
        foreach (var index in (asks ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            await Wait(0.6);
            panel.DebugAsk(int.Parse(index, System.Globalization.CultureInfo.InvariantCulture));
            GD.Print($"[panel-driver] asked {npcId} question {index}");
        }

        for (var i = 0; i < lines.Length; i++)
        {
            await Wait(0.6);
            panel.DebugSay(lines[i]);
            GD.Print($"[panel-driver] said to {npcId}: \"{lines[i]}\"");
            if (i < lines.Length - 1)
            {
                await Until(() => !panel.DebugAwaiting);
            }
        }

        if (reopen)
        {
            await Wait(0.6);
            GD.Print($"[panel-driver] left {npcId} while awaited: {panel.DebugAwaiting}");
            panel.Close();
            await Wait(0.6);
            _scene.OpenConversation(npcId);
            GD.Print($"[panel-driver] came back to {npcId}");
        }
    }

    private async Task Wait(double seconds) =>
        await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    private async Task Until(Func<bool> done)
    {
        var waited = 0.0;
        while (!done() && waited < MaxWait)
        {
            await Wait(0.1);
            waited += 0.1;
        }
    }
}
