using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Save;
using Concessionaire.Game.Characters;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Prologue;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// TEST TOOL, not gameplay (debug builds only). Plays the game at a human pace for the demo reel, one
/// segment per run, so each can be recorded on its own with Godot's movie writer:
/// <c>godot --path game --write-movie out.avi --fixed-fps 30 -- --demo=SEGMENT --size=1920x1080</c>.
/// <list type="bullet">
/// <item><c>menu_en</c>: the title and a slow pass down the menu and back.</item>
/// <item><c>menu_ar</c>: Options, the language switched to Egyptian Arabic, the Arabic menu, and back to English.</item>
/// <item><c>topic</c>: the topic screen, as it opens at the end of a Campaign's prologue, then a topic and a name typed
/// in. Begin is never pressed.</item>
/// <item><c>story</c>: Tutorial from the menu, the whole prologue as Nadia, the door, the stumble, the cards, the list
/// of offline cases and the hand-off into the Tutorial investigation. Started from the menu, with no <c>--tutorial</c>
/// and no saved case: it is a new player's path.</item>
/// <item><c>investigate</c> (with <c>--scene=res://scenes/investigation/investigation.tscn --tutorial</c>, and
/// <c>--killer=ID</c> to fix the killer): a walk to a clue, its puzzle answered by typing, a question put to a suspect,
/// Accuse refused as too early, the paper that clears the false lead, the killer's objects examined in the office until
/// the accusation opens, the evidence board, the accusation and the closing steps up to the report.</item>
/// <item><c>answer</c> (with <c>--scene=res://scenes/investigation/investigation.tscn --tutorial</c>, and
/// <c>--npc=ID</c>, default <c>samir</c>): a walk up to a suspect, then a close camera on their face beside the panel
/// while they answer the first question, and the conversation left. <c>--player-view</c> keeps the player's own camera.</item>
/// <item><c>group</c> (with <c>--scene=res://scenes/prologue/prologue.tscn</c>): Nadia walks to the prologue group with
/// the most of the party in it and listens until it is heard out (at most 40 s).</item>
/// <item><c>cast</c> (with any scene that has actors, e.g. <c>--scene=res://scenes/prologue/discovery.tscn</c>): a still
/// camera on each character in turn, two seconds on their face, for checking them in that scene. No input.</item>
/// </list>
/// Everything is real input: walking and looking hold the <c>move_*</c> and <c>look_*</c> actions with eased stick
/// values (no teleports), and keys and typed characters go through <see cref="Input.ParseInputEvent"/>, a character at
/// a time. Real mouse, keyboard and pad input is kept out of the run. Settings are never written to disk.
/// </summary>
public partial class DemoReelDriver : Node
{

    private readonly string _segment;

    /// <summary>The driver's own input events, so that real input can be told apart and dropped.</summary>
    private readonly HashSet<ulong> _own = [];
    private readonly Random _random = new(1947);
    private readonly InputWalker _walker;
    private Func<FirstPersonWalkerView> _view = () => throw new InvalidOperationException("No walker yet.");

    public DemoReelDriver(string segment)
    {
        _segment = segment;
        _walker = new InputWalker(this, () => (_view().Body, _view().Camera), "demo");
    }

    public DemoReelDriver()
        : this(string.Empty)
    {
    }

    private sealed class DemoFailure(string message) : Exception(message);

    /// <summary>The walker being driven, and its camera.</summary>
    private readonly record struct FirstPersonWalkerView(CharacterBody3D Body, Camera3D Camera);

    public override void _Ready()
    {
        Name = "DemoReelDriver";
        ProcessMode = ProcessModeEnum.Always;
        Callable.From(Start).CallDeferred();
    }

    /// <summary>Drops every real input event; only the driver's own events reach the game.</summary>
    public override void _Input(InputEvent @event)
    {
        if (!_own.Contains(@event.GetInstanceId()))
        {
            GetViewport().SetInputAsHandled();
        }
    }

    private void Send(InputEvent @event)
    {
        _own.Add(@event.GetInstanceId());
        Input.ParseInputEvent(@event);
    }

    public override void _ExitTree() => ReleaseAll();

    private static void ReleaseAll() => InputWalker.ReleaseAll();

    private async void Start()
    {
        try
        {
            GD.Print($"[demo] segment {_segment}");
            switch (_segment)
            {
                case "menu_en":
                    await MenuEnglish();
                    break;
                case "menu_ar":
                    await MenuArabic();
                    break;
                case "topic":
                    await Topic();
                    break;
                case "story":
                    await Story();
                    break;
                case "investigate":
                    await Investigate();
                    break;
                case "answer":
                    await Answer();
                    break;
                case "group":
                    await Group();
                    break;
                case "cast":
                    await Cast();
                    break;
                default:
                    throw new DemoFailure($"unknown segment '{_segment}'");
            }

            GD.Print($"[demo] DONE {_segment}");
            await Seconds(0.5);
            GetTree().Quit(0);
        }
        catch (Exception exception)
        {
            GD.PushError($"[demo] FAILED: {exception}");
            GD.Print($"[demo] FAILED: {exception.Message}");
            GetTree().Quit(1);
        }
    }

    // ---------------------------------------------------------------- segments

    private async Task MenuEnglish()
    {
        await WaitFor(() => MainMenu.Current is { } m && m.IsNodeReady(), 20, "the menu did not open");
        await Seconds(4.6);
        for (var i = 0; i < 4; i++)
        {
            await Press(Godot.Key.Down);
            await Seconds(1.15);
        }

        for (var i = 0; i < 4; i++)
        {
            await Press(Godot.Key.Up);
            await Seconds(0.55);
        }

        await Seconds(1.2);
    }

    private async Task MenuArabic()
    {
        var settings = SettingsService.Instance;
        await WaitFor(() => MainMenu.Current is { } m && m.IsNodeReady(), 20, "the menu did not open");
        await Seconds(2.6);
        await Press(Godot.Key.Down);
        await Seconds(0.45);
        await Press(Godot.Key.Down);
        await Seconds(0.6);
        await Press(Godot.Key.Enter);
        await Seconds(1.0);
        await StepLanguageTo("ar_EG");
        await Seconds(1.0);
        await Press(Godot.Key.Escape);
        await Seconds(3.6);
        Require(settings.CurrentLocale.Code == "ar_EG", "the language is not Arabic after the switch");
        await Press(Godot.Key.Enter);
        await Seconds(0.9);
        await StepLanguageTo("en_GB");
        await Seconds(0.8);
        await Press(Godot.Key.Escape);
        await Seconds(1.6);
    }

    /// <summary>Steps the focused language row the shorter way round until it shows <paramref name="code"/>; the row mirrors while Arabic is shown.</summary>
    private async Task StepLanguageTo(string code)
    {
        var settings = SettingsService.Instance;
        var codes = Locales.All.Select(l => l.Code).ToList();
        for (var i = 0; i < codes.Count && settings.CurrentLocale.Code != code; i++)
        {
            var before = settings.CurrentLocale.Code;
            var ahead = (codes.IndexOf(code) - codes.IndexOf(before) + codes.Count) % codes.Count;
            var forward = ahead * 2 <= codes.Count;
            await Press(forward == settings.CurrentLocale.IsRightToLeft ? Godot.Key.Left : Godot.Key.Right);
            await Seconds(0.7);
            if (settings.CurrentLocale.Code == before)
            {
                GD.Print($"[demo] the language row did not move (focus {FocusName()})");
            }
        }

        Require(settings.CurrentLocale.Code == code, $"the language did not reach {code}");
    }

    private async Task Topic()
    {
        await WaitFor(() => MainMenu.Current is { } m && m.IsNodeReady(), 20, "the menu did not open");
        await Seconds(2.4);

        // Not from the menu's entry, which plays the prologue first.
        CaseGenerationService.Instance.BeginRun(SaveMode.Campaign);
        SceneFader.Instance.ChangeScene(MainMenu.TopicScene);
        await WaitFor(() => TopicScreen.Current is { } t && t.IsNodeReady(), 10, "the topic screen did not open");
        await Seconds(1.6);
        Require(GetViewport().GuiGetFocusOwner() is LineEdit, $"the topic line does not have focus ({FocusName()})");
        await Type("How vaccines work");
        await Seconds(0.7);
        await Press(Godot.Key.Enter);
        await Seconds(0.6);
        Require(GetViewport().GuiGetFocusOwner() is LineEdit, $"the name line does not have focus ({FocusName()})");
        await Type("Hana");
        await Seconds(2.2);
    }

    private async Task Story()
    {
        await WaitFor(() => MainMenu.Current is { } m && m.IsNodeReady(), 20, "the menu did not open");
        await Seconds(2.6);
        await Press(Godot.Key.Down);
        await Seconds(1.0);
        await Press(Godot.Key.Enter);
        await WaitFor(() => PrologueScene.Current is { } p && p.IsNodeReady(), 40, "Tutorial did not open the prologue");
        var cases = CaseGenerationService.Instance;
        Require(cases.Mode == SaveMode.Tutorial && cases.ActiveCase is null, "the prologue is not the Tutorial's, or a case is active already");
        GD.Print("[demo] STEP menu -> prologue");
        await Hall(PrologueScene.Current!);
        await WaitFor(() => DiscoveryScene.Current is { } d && d.IsNodeReady(), 20, "the discovery scene did not open");
        GD.Print("[demo] STEP prologue -> discovery");
        await Discovery(DiscoveryScene.Current!);

        // The offline cases; the first, Game Development, has focus. Show the other, then come back to it.
        await WaitFor(() => TopicScreen.Current is { Picker: { } p } && p.IsVisibleInTree() && !SceneFader.Instance.IsBusy, 20, "the prologue did not end on the list of offline cases");
        GD.Print("[demo] STEP discovery -> what to learn");
        await Seconds(2.4);
        await Press(Godot.Key.Down);
        await Seconds(1.8);
        await Press(Godot.Key.Up);
        await Seconds(1.4);
        Require(GetViewport().GuiGetFocusOwner() == TopicScreen.Current!.Picker!.CaseButtons[0], $"focus is not back on the first case ({FocusName()})");
        await Press(Godot.Key.Enter);
        await WaitFor(() => InvestigationScene.Current is { Session: not null } s && s.IsNodeReady(), 40, "the hand-off did not open the investigation");
        Require(CaseGenerationService.Instance.Tutorial is not null, "the investigation is not playing the Tutorial");
        Require(cases.PrologueLines.Count > 0, "the investigation does not remember the prologue");
        GD.Print("[demo] STEP what to learn -> investigation (tutorial)");
        await Seconds(4.0);
    }

    /// <summary>
    /// An accusation for each killer of the offline Game Development case, naming only what this segment finds: the
    /// killer's two pieces of physical evidence in the office.
    /// </summary>
    private static readonly Dictionary<string, string> Explanations = new(StringComparer.Ordinal)
    {
        ["gamal"] = "In the blotter's mirror I read Gamal's notes about the Alexandrian, and the Tura report shows his father died in Metwally's quarry, paid off with twenty pounds.",
        ["samir"] = "A thread of Samir's green velvet was caught on the cabinet hinge, and the ledger shows Metwally paid him for silence until tonight.",
    };

    private async Task Investigate()
    {
        await WaitFor(() => InvestigationScene.Current is { Session: not null, Desk: not null } s && s.IsNodeReady(), 40, "the investigation did not open");
        var scene = InvestigationScene.Current!;
        var session = scene.Session!;
        var killer = CaseGenerationService.Instance.ActiveCase!.KillerId;
        GD.Print($"[demo] killer {killer}");
        var heard = new List<string>();
        session.PlayerHeard += m => heard.Add(m.Command.SenderId);
        _view = () => new FirstPersonWalkerView(scene.Player, scene.Player.Camera);
        var map = await AddNavmesh(scene);
        await Seconds(2.0);

        // A clue: walk up to it, look at it, pick it up.
        const string slot = "slot1";
        var prop = scene.Props[slot];
        GD.Print("[demo] MARK walk_to_prop");
        await Approach(map, prop, $"the prop of {slot}", "DebugView_prop");
        await Seconds(0.9);
        await Press(Godot.Key.E);
        GD.Print("[demo] MARK prop_closeup");
        await WaitFor(() => scene.PuzzlePanel.OpenSlot == slot, 8, "E did not bring up the puzzle");
        GD.Print("[demo] MARK puzzle_open");
        await Seconds(5.0);
        Require(GetViewport().GuiGetFocusOwner() is TextEdit, "the answer box does not have focus");

        // A first answer that is only half there: the judge says what is missing.
        await Type("It feels which levers the players hold down and moves each horse forward.");
        await Seconds(0.6);
        await Press(Godot.Key.Enter, ctrl: true);
        GD.Print("[demo] MARK first_answer");
        await WaitFor(() => !scene.Desk!.IsJudging(slot), 30, "the first answer was not judged");
        await WaitFor(() => scene.PuzzlePanel.FindChild("Feedback", true, false) is not null || session.Progress(slot).Solved, 10, "no feedback for the first answer");
        GD.Print($"[demo] MARK first_verdict solved={session.Progress(slot).Solved}");
        await Seconds(5.5);

        if (!session.Progress(slot).Solved)
        {
            await FocusUntil(() => GetViewport().GuiGetFocusOwner() is TextEdit, "focus did not come back to the answer box", Godot.Key.Up, Godot.Key.Left);
            if (GetViewport().GuiGetFocusOwner() is TextEdit box)
            {
                box.SetCaretLine(box.GetLineCount() - 1);
                box.SetCaretColumn(box.GetLine(box.GetLineCount() - 1).Length);
            }

            await Type(" Then it works out their new places by its rules, the lamp shows them on the glass, and it repeats all the time so the game keeps answering the players.");
            await Seconds(0.6);
            await Press(Godot.Key.Enter, ctrl: true);
            GD.Print("[demo] MARK second_answer");
            await WaitFor(() => session.Progress(slot).Solved, 30, "the second answer did not solve the puzzle");
        }

        GD.Print("[demo] MARK solved");
        await WaitFor(() => scene.PuzzlePanel.OpenSlot is null, 15, "the solved puzzle did not put itself down");
        await Seconds(1.0);

        // A suspect, through the question menu.
        var npcId = "gamal";
        var npc = scene.Npcs[npcId];
        GD.Print("[demo] MARK walk_to_npc");
        await Approach(map, npc, npcId, "DebugView_npcs");
        await Seconds(0.7);
        await Press(Godot.Key.E);
        await WaitFor(() => scene.ConversationPanel.OpenNpc == npcId, 5, $"E did not start talking to {npcId}");
        GD.Print("[demo] MARK talk_open");
        await Seconds(2.0);
        Require(GetViewport().GuiGetFocusOwner() is QuestionButton, $"the first question does not have focus ({FocusName()})");
        var before = heard.Count(h => h == npcId);
        await Press(Godot.Key.Enter);
        await WaitFor(() => heard.Count(h => h == npcId) > before, 20, $"{npcId} did not answer");
        GD.Print("[demo] MARK talk_answer");
        await Seconds(7.0);
        await Press(Godot.Key.Escape);
        await WaitFor(() => !scene.PanelOpen, 5, "Esc did not end the conversation");
        await Seconds(1.0);

        // Too early: one puzzle is not a case, and the board says so without using the accusation up.
        await Press(Godot.Key.Tab);
        await WaitFor(() => scene.Board.IsOpen, 5, "Tab did not open the board");
        GD.Print("[demo] MARK board_early");
        await Seconds(2.5);
        await FocusUntil(() => FocusName() == "ui_board_accuse", "focus did not reach Accuse", Godot.Key.Down, Godot.Key.Right);
        await Press(Godot.Key.Enter);
        await WaitFor(() => scene.Board.Note is not null, 3, "Accuse too early did not say so");
        Require(!scene.AccusationPanel.IsOpen && !session.AccusationMade, "Accuse too early opened the accusation");
        GD.Print("[demo] MARK accuse_early");
        await Seconds(4.0);
        await Press(Godot.Key.Escape);
        await WaitFor(() => !scene.PanelOpen, 5, "Esc did not put the board down");
        await Seconds(0.6);

        // Upstairs: the paper that explains the false lead away, then the killer's physical evidence in the office.
        const string clears = "slot4";
        GD.Print($"[demo] MARK walk_to_{clears}");
        await Approach(map, scene.Props[clears], $"the prop of {clears}");
        await Seconds(0.7);
        await Press(Godot.Key.E);
        await WaitFor(() => scene.PuzzlePanel.OpenSlot == clears, 8, $"E did not bring up the puzzle of {clears}");
        GD.Print($"[demo] MARK {clears}_open");
        await Seconds(3.0);
        Require(GetViewport().GuiGetFocusOwner() is TextEdit, $"the answer box of {clears} does not have focus");
        await Type(session.CurrentHand(clears)?.TurnAnswer ?? session.CurrentPuzzle(clears).ReferenceAnswer);
        await Seconds(0.6);
        await Press(Godot.Key.Enter, ctrl: true);
        GD.Print($"[demo] MARK {clears}_answer");
        await WaitFor(() => session.Progress(clears).Solved, 30, $"the reference answer did not solve {clears}");
        GD.Print($"[demo] MARK {clears}_solved");
        await WaitFor(() => scene.PuzzlePanel.OpenSlot is null, 15, $"the solved puzzle of {clears} did not put itself down");
        await Seconds(0.8);

        var objects = scene.Inspectables.Values
            .Where(o => session.SceneEvidence.Any(e => e.Id == o.Definition.Evidence && e.Implicates == killer))
            .ToList();
        Require(objects.Count >= 2, $"only {objects.Count} objects point at {killer}");
        while (!session.CanAccuse)
        {
            var here = scene.Player.GlobalPosition;
            var next = objects.Where(o => !session.Evidence.Any(e => e.EvidenceId == o.Definition.Evidence))
                .OrderBy(o => PathLength(map, here, o.GlobalPosition)).FirstOrDefault()
                ?? throw new DemoFailure("every object was examined and the accusation is still closed");
            await Examine(map, scene, next);
        }

        // The evidence board, and the accusation from it.
        await Press(Godot.Key.Tab);
        await WaitFor(() => scene.Board.IsOpen, 5, "Tab did not open the board");
        GD.Print("[demo] MARK board");
        await Seconds(5.0);
        await FocusUntil(() => FocusName() == "ui_board_accuse", "focus did not reach Accuse", Godot.Key.Down, Godot.Key.Right);
        await Press(Godot.Key.Enter);
        var panel = scene.AccusationPanel;
        await WaitFor(() => panel.IsOpen && !scene.Board.IsOpen, 5, "Accuse did not open the accusation");
        GD.Print("[demo] MARK accuse_open");
        await Seconds(2.0);

        var row = panel.FindChild("Suspects", recursive: true, owned: false) ?? throw new DemoFailure("the accusation has no row of suspects");
        var want = session.Suspects.ToList().IndexOf(killer);
        await FocusUntil(() => row.GetChildren().IndexOf(GetViewport().GuiGetFocusOwner()) == want, $"focus did not reach {killer}", Godot.Key.Right);
        await Seconds(0.5);
        await Press(Godot.Key.Enter);
        await Seconds(0.6);
        // Along the row past the other portraits; the explanation box is the next stop to the right.
        await FocusUntil(() => GetViewport().GuiGetFocusOwner() is TextEdit, "focus did not reach the explanation", Godot.Key.Right);
        await Type(Explanations.TryGetValue(killer, out var why) ? why : throw new DemoFailure($"no explanation for {killer}"));
        await Seconds(0.8);
        await Press(Godot.Key.Enter, ctrl: true);
        await WaitFor(() => FocusName() is "ui_accuse_back" or "ui_accuse_confirm", 5, "Accuse did not go on to the confirm step");
        GD.Print("[demo] MARK accuse_confirm");
        await Seconds(2.0);
        await FocusUntil(() => FocusName() == "ui_accuse_confirm", "focus did not reach Confirm", Godot.Key.Right, Godot.Key.Left, Godot.Key.Down);
        await Press(Godot.Key.Enter);
        await WaitFor(() => session.AccusationMade, 30, "the accusation was not judged");
        GD.Print("[demo] MARK accused");

        await WaitFor(() => InvestigationScene.Current is null && GameFlow.Closing is not null && !SceneFader.Instance.IsBusy, 60, "the closing steps did not come");
        GD.Print("[demo] MARK debrief");
        await Seconds(8.0);
        await PressOnTo(ClosingStep.Report);
        GD.Print("[demo] MARK debrief_learned");
        await Seconds(6.0);
        await Press(Godot.Key.Up);
        for (var i = 0; i < 3; i++)
        {
            await Press(Godot.Key.Down);
            await Seconds(0.8);
        }

        await Seconds(4.0);
    }

    /// <summary>Enter, once a second, until the closing comes to <paramref name="step"/>.</summary>
    private async Task PressOnTo(ClosingStep step)
    {
        for (var i = 0; i < 60 && GameFlow.Closing is { } closed && closed.Step != step; i++)
        {
            await Press(Godot.Key.Enter);
            await Seconds(1.0);
        }

        if (GameFlow.Closing?.Step != step)
        {
            throw new DemoFailure($"Enter did not lead to the {step}");
        }
    }

    /// <summary>
    /// Walks up to an object lying in the house, picks it up with E, turns it a little with an arrow key, holds Reveal
    /// (Q) until its detail is found, reads the line and puts it down.
    /// </summary>
    private async Task Examine(Rid map, InvestigationScene scene, InspectableProp prop)
    {
        var id = prop.Definition.Evidence;
        GD.Print($"[demo] MARK walk_to_{id}");
        await _walker.Approach(map, prop, id, aimAt: InputWalker.ReachCentre(prop));
        await Seconds(0.8);
        await Press(Godot.Key.E);
        var view = scene.Inspection;
        await WaitFor(() => view.Started && scene.CloseUp.Arrived, 5, $"E did not pick up {id}");
        GD.Print($"[demo] MARK examine_{id}");
        await Seconds(1.6);
        await Hold(Godot.Key.Right, 0.7);
        await Seconds(0.6);
        Send(new InputEventKey { Keycode = Godot.Key.Q, PhysicalKeycode = Godot.Key.Q, Pressed = true });
        try
        {
            await WaitFor(() => view.Tracker is { Found: true }, 12, $"holding Reveal did not find the detail of {id}");
        }
        finally
        {
            Send(new InputEventKey { Keycode = Godot.Key.Q, PhysicalKeycode = Godot.Key.Q, Pressed = false });
        }

        GD.Print($"[demo] MARK found_{id}");
        await WaitFor(() => view.Pinned, 5, $"{id} was not pinned");
        await Seconds(5.5);
        await Press(Godot.Key.Escape);
        await WaitFor(() => !scene.PanelOpen, 5, $"Esc did not put {id} down");
        await Seconds(0.6);
    }

    /// <summary>Holds one key down for <paramref name="seconds"/>, then lets it go.</summary>
    private async Task Hold(Key key, double seconds)
    {
        Send(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true });
        await Seconds(seconds);
        Send(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false });
        await ProcessFrame();
    }

    /// <summary>A suspect answering, filmed close beside the panel so the face can be seen.</summary>
    private async Task Answer()
    {
        await WaitFor(() => InvestigationScene.Current is { Session: not null, Desk: not null } s && s.IsNodeReady(), 40, "the investigation did not open");
        var scene = InvestigationScene.Current!;
        var heard = new List<string>();
        scene.Session!.PlayerHeard += m => heard.Add(m.Command.SenderId);
        _view = () => new FirstPersonWalkerView(scene.Player, scene.Player.Camera);
        var npcId = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--npc=", StringComparison.Ordinal))?["--npc=".Length..] ?? "samir";
        var npc = scene.Npcs[npcId];
        var actor = npc.Actor ?? throw new DemoFailure($"{npcId} has no face to film");
        var map = await AddNavmesh(scene);
        await Seconds(1.0);
        await Approach(map, npc, npcId, "DebugView_npcs");
        await Seconds(0.5);
        await Press(Godot.Key.E);
        await WaitFor(() => scene.ConversationPanel.OpenNpc == npcId, 5, $"E did not start talking to {npcId}");

        // Close on the face, on the side of the screen the panel leaves free (or as the player sees it).
        var playerView = OS.GetCmdlineUserArgs().Contains("--player-view");
        var eye = actor.EyePoint;
        var toward = scene.Player.Camera.GlobalPosition - eye;
        toward.Y = 0;
        toward = toward.Normalized();
        var close = new Camera3D { Name = "DemoClose", Fov = 30 };
        scene.AddChild(close);
        close.GlobalPosition = eye + (toward * 1.15f) + (Vector3.Down * 0.05f);
        var right = toward.Cross(Vector3.Up).Normalized();
        var side = SettingsService.Instance.CurrentLocale.IsRightToLeft ? -1f : 1f;
        close.LookAt(eye + (right * 0.3f * side), Vector3.Up);
        if (!playerView)
        {
            close.MakeCurrent();
            actor.LookAt(close);
        }

        var cam = GetViewport().GetCamera3D();
        GD.Print($"[demo] face at {cam.UnprojectPosition(actor.EyePoint)} of {GetViewport().GetVisibleRect().Size}, card {scene.ConversationPanel.CardRect}");
        GD.Print("[demo] MARK talk_open");
        await Seconds(2.0);
        var before = heard.Count(h => h == npcId);
        await Press(Godot.Key.Enter);
        await WaitFor(() => heard.Count(h => h == npcId) > before, 20, $"{npcId} did not answer");
        GD.Print("[demo] MARK talk_answer");
        await WaitFor(() => actor.IsSpeaking, 2, $"{npcId} did not start speaking");
        await WaitFor(() => !actor.IsSpeaking, 30, $"{npcId} did not finish speaking");
        GD.Print("[demo] MARK talk_done");
        await Seconds(1.5);
        await Press(Godot.Key.Escape);
        await WaitFor(() => !scene.PanelOpen, 5, "Esc did not end the conversation");
        await Seconds(2.0);
    }

    // ---------------------------------------------------------------- the prologue

    /// <summary>Each character in the scene in turn, face on, from 1.6 m.</summary>
    private async Task Cast()
    {
        await Seconds(4.0);
        var actors = GetTree().Root.FindChildren("*", recursive: true, owned: false).OfType<CharacterActor>().Where(a => a.Loaded).ToList();
        if (actors.Count == 0)
        {
            throw new DemoFailure("no characters in the scene");
        }

        var camera = new Camera3D { Name = "DemoCast", Fov = 40 };
        GetTree().CurrentScene.AddChild(camera);
        camera.MakeCurrent();
        foreach (var actor in actors)
        {
            var eye = actor.EyePoint;
            var facing = -actor.GlobalBasis.Z with { Y = 0 };
            camera.GlobalPosition = eye + (facing.Normalized() * 1.6f) + (Vector3.Down * 0.1f);
            camera.LookAt(eye + (Vector3.Down * 0.25f), Vector3.Up);
            GD.Print($"[demo] MARK cast {actor.CharacterId} seated={actor.Seated} at {actor.GlobalPosition}");
            await Seconds(2.0);
        }
    }

    /// <summary>One prologue group talking, the party among them acting their lines.</summary>
    private async Task Group()
    {
        await WaitFor(() => PrologueScene.Current is { } p && p.IsNodeReady(), 30, "the prologue did not open");
        var scene = PrologueScene.Current!;
        await WaitFor(() => scene.Film is null or { Playing: true }, 30, "the opening film did not start");
        scene.Film?.Skip();
        await WaitFor(() => scene.Player.InputEnabled, 10, "the opening film did not go");
        var director = scene.Director;
        _view = () => new FirstPersonWalkerView(scene.Player, scene.Player.Camera);
        var map = await AddNavmesh(scene);
        await Seconds(1.5);
        var group = director.Content.Groups.OrderByDescending(g => g.Seats.Keys.Count(id => scene.Acting.Actor(id) is not null)).First();
        var (centre, radius) = scene.Zone(group.Id);
        var others = director.Content.Groups.Where(g => g.Id != group.Id).Select(g => scene.Zone(g.Id)).ToArray();
        GD.Print($"[demo] MARK walk_to_group {group.Id}");
        await Walk(map, StandPoint(map, centre, radius, others));
        await LookAt(centre + (Vector3.Up * 1.2f));
        GD.Print($"[demo] MARK listen {group.Id} at {scene.Now:0.0}s");
        var started = scene.Now;
        await WaitFor(() => director.Progress.First(p => p.GroupId == group.Id).IsComplete || scene.Now - started > 40, 60, $"the group {group.Id} was not heard");
        await Seconds(1.5);
    }

    private async Task Hall(PrologueScene scene)
    {
        GD.Print("[demo] MARK film");
        await WaitFor(() => scene.Player.InputEnabled, 60, "the opening film did not end");
        var director = scene.Director;
        _view = () => new FirstPersonWalkerView(scene.Player, scene.Player.Camera);
        director.BeatHeard += e => GD.Print($"[demo] heard {e.GroupId}/{e.Beat.LineId} at {scene.Now:0.0}s");
        director.GroupComplete += g => GD.Print($"[demo] MARK group_complete {g} at {scene.Now:0.0}s");
        var map = await AddNavmesh(scene);
        await Seconds(2.5);
        GD.Print("[demo] MARK hall_start");

        var left = director.Content.Groups.Select(g => g.Id).ToList();
        while (left.Count > 0)
        {
            var here = scene.Player.GlobalPosition;
            var id = left.OrderBy(g => PathLength(map, here, scene.Zone(g).Centre)).First();
            left.Remove(id);
            var (centre, radius) = scene.Zone(id);
            var others = director.Content.Groups.Where(g => g.Id != id).Select(g => scene.Zone(g.Id)).ToArray();
            GD.Print($"[demo] MARK walk_to_group {id} at {scene.Now:0.0}s");
            await Walk(map, StandPoint(map, centre, radius, others));
            await LookAt(centre + (Vector3.Up * 1.45f));
            GD.Print($"[demo] MARK listen {id} at {scene.Now:0.0}s");
            await WaitFor(() => director.Progress.First(p => p.GroupId == id).IsComplete, 300, $"the group {id} was not heard");
            await Seconds(1.2);
        }

        await WaitFor(() => director.IsStairOpen, 10, "the stair did not open");
        GD.Print($"[demo] MARK stair_open at {scene.Now:0.0}s");
        await Seconds(1.0);
        await Walk(map, Marker(scene, "NpcSpot_hall_stair_foot"));
        GD.Print($"[demo] MARK climb at {scene.Now:0.0}s");
        await Walk(map, Marker(scene, "Entry_hall_stair_head_west"));
    }

    private async Task Discovery(DiscoveryScene scene)
    {
        _view = () => new FirstPersonWalkerView(scene.Player, scene.Player.Camera);
        var beats = new HashSet<string>(StringComparer.Ordinal);
        scene.Beat += b =>
        {
            beats.Add(b);
            GD.Print($"[demo] MARK beat_{b} at {scene.Now:0.0}s");
        };
        var map = await AddNavmesh(scene);
        await Seconds(1.2);
        GD.Print("[demo] MARK upstairs");
        var (centre, _) = scene.Zone;
        await Walk(map, centre + new Vector3(0.1f, 0, 0.5f));
        await LookAt(centre + new Vector3(0, 1.5f, -1f));
        GD.Print($"[demo] MARK at_door at {scene.Now:0.0}s");
        await WaitFor(() => beats.Contains("stumble"), 240, "the door conversation did not end in the stumble");
        await WaitFor(() => beats.Contains("falling"), 15, "the tray did not fall");
        await PressCard(scene, "discovery_card");
        await PressCard(scene, "sealed_card");
    }

    /// <summary>Waits for the scene's next card, gives it time to be read, then presses its button with Enter.</summary>
    private async Task PressCard(DiscoveryScene scene, string name)
    {
        await WaitFor(() => scene.Card is { } c && c.IsNodeReady(), 30, $"no {name}");
        var card = scene.Card!;
        GD.Print($"[demo] MARK {name}");
        await Seconds(6.0);
        if (GetViewport().GuiGetFocusOwner() != card.Button)
        {
            GD.Print($"[demo] the card's button does not have focus ({FocusName()}); pressing Down to reach it");
            await Press(Godot.Key.Down);
            await Seconds(0.4);
        }

        await Press(Godot.Key.Enter);
        await WaitFor(() => scene.Card != card, 5, $"Enter did not press the {name}");
    }

    // ---------------------------------------------------------------- walking and looking

    /// <summary>The ground one can walk on in the scene as it stands (<see cref="InputWalker.AddNavmesh"/>).</summary>
    private Task<Rid> AddNavmesh(Node scene) => _walker.AddNavmesh(scene, "DemoNavmesh", tight: scene is InvestigationScene);

    private static float PathLength(Rid map, Vector3 from, Vector3 to) => InputWalker.PathLength(map, from, to);

    /// <summary>A spot inside the group's zone (about four fifths out) and as far as it can be from every other zone, on the navmesh.</summary>
    private static Vector3 StandPoint(Rid map, Vector3 centre, float radius, (Vector3 Centre, float Radius)[] others)
    {
        var best = centre;
        var bestMargin = float.MinValue;
        for (var i = 0; i < 16; i++)
        {
            var angle = Mathf.Tau * i / 16;
            var candidate = centre + (new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius * 0.72f);
            var onMesh = NavigationServer3D.MapGetClosestPoint(map, candidate);
            if (new Vector2(onMesh.X - candidate.X, onMesh.Z - candidate.Z).Length() > 0.2f)
            {
                continue;
            }

            var margin = others.Length == 0 ? 0 : others.Min(o => new Vector2(onMesh.X - o.Centre.X, onMesh.Z - o.Centre.Z).Length() - o.Radius);
            if (margin > bestMargin)
            {
                bestMargin = margin;
                best = onMesh;
            }
        }

        return best;
    }

    private static Vector3 Marker(Node scene, string name) =>
        scene.FindChild(name, recursive: true, owned: false) is Node3D marker
            ? marker.GlobalPosition
            : throw new DemoFailure($"The level has no {name} marker.");

    /// <summary>Walks up to <paramref name="target"/> and looks at it, by input only (<see cref="InputWalker.Approach"/>).</summary>
    private Task Approach(Rid map, Interactable target, string what, string? standMarker = null) =>
        _walker.Approach(map, target, what, standMarker, aimAt: target is CaseNpc ? null : InputWalker.ReachCentre(target));

    /// <summary>Walks the navmesh path to <paramref name="goal"/> as a person would (<see cref="InputWalker.Walk"/>).</summary>
    private Task<WalkOutcome> Walk(Rid map, Vector3 goal) => _walker.Walk(map, goal);

    /// <summary>Turns the view, yaw and pitch, smoothly onto <paramref name="point"/>.</summary>
    private Task LookAt(Vector3 point) => _walker.LookAt(point);


    // ---------------------------------------------------------------- keys and typing

    /// <summary>Presses and releases one key, as a keyboard would, carrying the driver's device tag.</summary>
    private async Task Press(Key key, bool ctrl = false)
    {
        Send(new InputEventKey { Keycode = key, PhysicalKeycode = key, CtrlPressed = ctrl, Pressed = true });
        await ProcessFrame();
        Send(new InputEventKey { Keycode = key, PhysicalKeycode = key, CtrlPressed = ctrl, Pressed = false });
        await ProcessFrame();
        GD.Print($"[demo] key {(ctrl ? "ctrl+" : string.Empty)}{key}: focus {FocusName()}");
    }

    /// <summary>Types <paramref name="text"/> into whatever has focus a character at a time, at a steady typist's pace.</summary>
    private async Task Type(string text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            var key = rune.Value == ' ' ? Godot.Key.Space : Godot.Key.None;
            Send(new InputEventKey { Keycode = key, Unicode = rune.Value, Pressed = true });
            Send(new InputEventKey { Keycode = key, Unicode = rune.Value, Pressed = false });
            var pause = 0.055 + (_random.NextDouble() * 0.05);
            if (rune.Value is ' ')
            {
                pause += 0.03;
            }
            else if (rune.Value is ',' or '.')
            {
                pause += 0.16;
            }

            await Seconds(pause);
        }
    }

    // ---------------------------------------------------------------- helpers

    private string FocusName() => GetViewport().GuiGetFocusOwner()?.Name.ToString() ?? "none";

    private async Task FocusUntil(Func<bool> reached, string failure, params Key[] keys)
    {
        for (var round = 0; round < 6 && !reached(); round++)
        {
            foreach (var key in keys)
            {
                if (reached())
                {
                    return;
                }

                await Press(key);
                await Seconds(0.35);
            }
        }

        Require(reached(), $"{failure} (focus {FocusName()})");
    }

    private static void Require(bool condition, string failure)
    {
        if (!condition)
        {
            throw new DemoFailure(failure);
        }
    }

    /// <summary>Waits, in game time (so a recorded run waits the same), until <paramref name="condition"/> holds.</summary>
    private async Task WaitFor(Func<bool> condition, double seconds, string failure)
    {
        var waited = 0.0;
        while (!condition())
        {
            if (waited > seconds)
            {
                throw new DemoFailure(failure);
            }

            await ProcessFrame();
            waited += GetProcessDeltaTime();
        }
    }

    private async Task ProcessFrame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

    private async Task PhysicsFrame() => await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);

    private async Task Seconds(double seconds) => await ToSignal(GetTree().CreateTimer(seconds, processAlways: true), SceneTreeTimer.SignalName.Timeout);
}
