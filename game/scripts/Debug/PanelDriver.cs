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
/// </list>
/// Pair with <c>--model-delay=SECONDS</c> on a <c>--case=</c> run to catch the waiting states, or
/// <c>--model-fail</c> to have every puzzle verdict fail.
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
        if (parts.Length != 2)
        {
            GD.PushError($"[panel-driver] --open={open}: expected puzzle:SLOT or talk:NPC.");
            return;
        }

        GD.Print($"[panel-driver] {open}");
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
        _scene.OpenPuzzle(slotId);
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
                _scene.OpenPuzzle(slotId);
                GD.Print($"[panel-driver] picked {slotId} up again");
            }
            else if (!last)
            {
                await Until(() => !desk.IsJudging(slotId));
            }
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
