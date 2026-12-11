using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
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
/// <item><c>topic</c>: Campaign, then a topic and a name typed in. Begin is never pressed.</item>
/// <item><c>story</c>: Tutorial from the menu, the whole prologue as Nadia, the door, the stumble, the cards and the
/// hand-off into the Tutorial investigation. Started from the menu, with no <c>--tutorial</c>: it is the player's path.</item>
/// <item><c>investigate</c> (with <c>--scene=res://scenes/investigation/investigation.tscn --tutorial</c>): a walk to a
/// clue, its puzzle answered by typing, a question put to a suspect, the evidence board, the accusation and the debrief.</item>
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
    private const float StickRadiansPerSecond = 2.4f;
    private const float Deadzone = 0.2f;
    private static readonly string[] Actions = ["move_forward", "move_back", "move_left", "move_right", "look_left", "look_right", "look_up", "look_down"];

    private readonly string _segment;

    /// <summary>The driver's own input events, so that real input can be told apart and dropped.</summary>
    private readonly HashSet<ulong> _own = [];
    private readonly Random _random = new(1947);
    private Func<FirstPersonWalkerView> _view = () => throw new InvalidOperationException("No walker yet.");
    private float _turn;
    private float _tilt;

    public DemoReelDriver(string segment)
    {
        _segment = segment;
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

    private static Vector2 PlanOf(Vector3 world) => new(world.X, -world.Z);

    private static Vector3 WorldOf(Vector2 plan, float y = 0) => new(plan.X, y, -plan.Y);

    private static void ReleaseAll()
    {
        foreach (var action in Actions)
        {
            Input.ActionRelease(action);
        }
    }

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

    /// <summary>Steps the focused language row until it shows <paramref name="code"/>, finding the row's direction first.</summary>
    private async Task StepLanguageTo(string code)
    {
        var settings = SettingsService.Instance;
        var key = Godot.Key.Right;
        for (var i = 0; i < 4 && settings.CurrentLocale.Code != code; i++)
        {
            var before = settings.CurrentLocale.Code;
            await Press(key);
            await Seconds(0.7);
            if (settings.CurrentLocale.Code == before)
            {
                GD.Print($"[demo] the language row did not move (focus {FocusName()})");
            }
            else if (settings.CurrentLocale.Code != code)
            {
                key = key == Godot.Key.Right ? Godot.Key.Left : Godot.Key.Right;
            }
        }

        Require(settings.CurrentLocale.Code == code, $"the language did not reach {code}");
    }

    private async Task Topic()
    {
        await WaitFor(() => MainMenu.Current is { } m && m.IsNodeReady(), 20, "the menu did not open");
        await Seconds(2.4);
        await Press(Godot.Key.Enter);
        await WaitFor(() => TopicScreen.Current is { } t && t.IsNodeReady(), 10, "Campaign did not open the topic screen");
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
        await WaitFor(() => PrologueScene.Current is { } p && p.IsNodeReady(), 20, "Tutorial did not open the prologue");
        var cases = CaseGenerationService.Instance;
        Require(cases.Tutorial is not null && cases.ActiveCase is not null, "the Tutorial's case is not the active one");
        GD.Print("[demo] STEP menu -> prologue, with the tutorial case ready");
        await Hall(PrologueScene.Current!);
        await WaitFor(() => DiscoveryScene.Current is { } d && d.IsNodeReady(), 20, "the discovery scene did not open");
        GD.Print("[demo] STEP prologue -> discovery");
        await Discovery(DiscoveryScene.Current!);
        await WaitFor(() => InvestigationScene.Current is { Session: not null } s && s.IsNodeReady(), 40, "the hand-off did not open the investigation");
        Require(CaseGenerationService.Instance.Tutorial is not null, "the investigation is not playing the Tutorial");
        GD.Print("[demo] STEP discovery -> investigation (tutorial)");
        await Seconds(4.0);
    }

    private async Task Investigate()
    {
        await WaitFor(() => InvestigationScene.Current is { Session: not null, Desk: not null } s && s.IsNodeReady(), 40, "the investigation did not open");
        var scene = InvestigationScene.Current!;
        var session = scene.Session!;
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
        await WaitFor(() => scene.PuzzlePanel.OpenSlot == slot, 5, "E did not pick the prop up");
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

            await Type(" Then the lamp shows their new places on the glass, and it repeats all the time so the game keeps answering the players.");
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

        var killer = CaseGenerationService.Instance.ActiveCase!.KillerId;
        var row = panel.FindChild("Suspects", recursive: true, owned: false) ?? throw new DemoFailure("the accusation has no row of suspects");
        var want = session.Suspects.ToList().IndexOf(killer);
        await FocusUntil(() => row.GetChildren().IndexOf(GetViewport().GuiGetFocusOwner()) == want, $"focus did not reach {killer}", Godot.Key.Right);
        await Seconds(0.5);
        await Press(Godot.Key.Enter);
        await Seconds(0.6);
        await FocusUntil(() => GetViewport().GuiGetFocusOwner() is TextEdit, "focus did not reach the explanation", Godot.Key.Right, Godot.Key.Down);
        await Type("Samir owed the moneylender, and the champagne on his cuff shows he lied when he said he never left the hall.");
        await Seconds(0.8);
        await Press(Godot.Key.Enter, ctrl: true);
        await WaitFor(() => FocusName() is "ui_accuse_back" or "ui_accuse_confirm", 5, "Accuse did not go on to the confirm step");
        GD.Print("[demo] MARK accuse_confirm");
        await Seconds(2.0);
        await FocusUntil(() => FocusName() == "ui_accuse_confirm", "focus did not reach Confirm", Godot.Key.Right, Godot.Key.Left, Godot.Key.Down);
        await Press(Godot.Key.Enter);
        await WaitFor(() => session.AccusationMade, 30, "the accusation was not judged");
        GD.Print("[demo] MARK accused");

        await WaitFor(() => Debrief() is { } d && d.IsNodeReady(), 30, "the debrief did not show");
        GD.Print("[demo] MARK debrief");
        await Seconds(8.0);
        await Press(Godot.Key.Right);
        await Seconds(0.5);
        await Press(Godot.Key.Right);
        GD.Print("[demo] MARK debrief_learned");
        await Seconds(6.0);
        await Press(Godot.Key.Down);
        await Seconds(0.8);
        await Press(Godot.Key.Down);
        await Seconds(0.8);
        await Press(Godot.Key.Down);
        await Seconds(4.0);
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
        await WaitFor(() => scene.WaitCard is not null || InvestigationScene.Current is not null, 20, "the wait card did not show");
        GD.Print("[demo] MARK wait_card");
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

    /// <summary>Adds the villa's baked navmesh to the scene for routing, and waits until the map has it.</summary>
    private async Task<Rid> AddNavmesh(Node scene)
    {
        scene.AddChild(new NavigationRegion3D { Name = "DemoNavmesh", NavigationMesh = GD.Load<NavigationMesh>(PrologueTestDriver.NavmeshPath) });
        var map = _view().Body.GetWorld3D().NavigationMap;
        while (NavigationServer3D.MapGetIterationId(map) == 0 || NavigationServer3D.MapGetClosestPoint(map, _view().Body.GlobalPosition) == Vector3.Zero)
        {
            await PhysicsFrame();
        }

        return map;
    }

    private static float PathLength(Rid map, Vector3 from, Vector3 to)
    {
        var path = NavigationServer3D.MapGetPath(map, from, NavigationServer3D.MapGetClosestPoint(map, to), optimize: true);
        var length = 0f;
        for (var i = 1; i < path.Length; i++)
        {
            length += path[i].DistanceTo(path[i - 1]);
        }

        return path.Length == 0 ? float.MaxValue : length;
    }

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

    /// <summary>
    /// Walks up to <paramref name="target"/> on the navmesh, to the nearest spot from which the interact ray reaches
    /// it, and looks at it. Only input: no placement.
    /// </summary>
    private async Task Approach(Rid map, Interactable target, string what, string? standMarker = null)
    {
        var reasons = new Dictionary<string, int>(StringComparer.Ordinal);
        void Reject(string why) => reasons[why] = reasons.GetValueOrDefault(why) + 1;
        var body = _view().Body;
        var bounds = Interactable.Bounds(target);
        var aim = target.GlobalTransform * bounds.GetCenter();
        var space = body.GetWorld3D().DirectSpaceState;
        var best = (Spot: Vector3.Zero, Cost: float.MaxValue);
        foreach (var distance in new[] { 1.25f, 1.5f, 1.0f, 1.75f })
        {
            for (var i = 0; i < 24; i++)
            {
                var angle = Mathf.Tau * i / 24;
                var flat = new Vector3(target.GlobalPosition.X, body.GlobalPosition.Y, target.GlobalPosition.Z) + (new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * distance);
                var onMesh = NavigationServer3D.MapGetClosestPoint(map, flat);
                if (new Vector2(onMesh.X - flat.X, onMesh.Z - flat.Z).Length() > 0.15f)
                {
                    Reject("off mesh");
                    continue;
                }

                var eye = onMesh + (Vector3.Up * 1.58f);
                if (eye.DistanceTo(aim) > Interactable.Reach - 0.2f)
                {
                    Reject("out of reach");
                    continue;
                }

                var query = PhysicsRayQueryParameters3D.Create(eye, aim, Interactable.WorldLayer | Interactable.ReachLayer);
                query.Exclude = [body.GetRid()];
                var hit = space.IntersectRay(query);
                if (hit.Count == 0 || !Owns(target, hit["collider"].AsGodotObject() as Node))
                {
                    Reject(hit.Count == 0 ? "ray hit nothing" : $"ray hit {(hit["collider"].AsGodotObject() as Node)?.Name}");
                    continue;
                }

                var cost = PathLength(map, body.GlobalPosition, onMesh);
                if (cost < best.Cost)
                {
                    best = (onMesh, cost);
                }
            }
        }

        GD.Print($"[demo] stand search for {what}: {string.Join(", ", reasons.Select(r => $"{r.Key} x{r.Value}"))}");
        if (best.Cost == float.MaxValue && standMarker is not null && InvestigationScene.Current?.FindChild(standMarker, true, false) is Node3D marker)
        {
            GD.Print($"[demo] standing at the authored {standMarker} instead");
            best = (marker.GlobalPosition, 0);
        }

        Require(best.Cost < float.MaxValue, $"no spot on the navmesh reaches {what}");
        await Walk(map, best.Spot);
        await LookAt(aim);
        var player = (InvestigatorController)body;
        for (var i = 0; i < 6 && !ReferenceEquals(player.Focus, target); i++)
        {
            // The ray met something else first (an edge of the reach volume): settle the view a little lower.
            await LookAt(aim + (Vector3.Down * 0.08f * (i + 1)));
        }

        Require(ReferenceEquals(player.Focus, target), $"looking at {what} does not focus it (focus {player.Focus?.Name})");
    }

    private static bool Owns(Interactable target, Node? node)
    {
        for (var n = node; n is not null; n = n.GetParent())
        {
            if (ReferenceEquals(n, target))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The camera's pitch, radians, positive up.</summary>
    private float Pitch()
    {
        var forward = -_view().Camera.GlobalBasis.Z;
        return Mathf.Asin(Mathf.Clamp(forward.Y, -1f, 1f));
    }

    /// <summary>The signed yaw (radians) from the body's facing to a plan point; positive is to the left.</summary>
    private float YawTo(Vector2 plan)
    {
        var body = _view().Body;
        var forward = -body.GlobalBasis.Z;
        var to = WorldOf(plan) - body.GlobalPosition;
        return new Vector2(forward.X, forward.Z).AngleTo(new Vector2(to.X, to.Z)) * -1f;
    }

    /// <summary>
    /// Holds the look and move sticks so the walker turns at <paramref name="yawRate"/> and <paramref name="pitchRate"/>
    /// radians a second and walks at <paramref name="forward"/> of full speed: the stick values are chosen through the
    /// actions' radial deadzone, so the rates come out as asked.
    /// </summary>
    private static void Hold(float yawRate, float pitchRate, float forward)
    {
        var sensitivity = Mathf.Max(SettingsService.Instance.Current.MouseSensitivity, 0.05f);
        var look = new Vector2(-yawRate, -pitchRate) / (StickRadiansPerSecond * sensitivity);
        Stick(look, "look_left", "look_right", "look_up", "look_down");
        Stick(new Vector2(0, -forward), "move_left", "move_right", "move_forward", "move_back");
    }

    private static void Stick(Vector2 output, string negX, string posX, string negY, string posY)
    {
        foreach (var action in new[] { negX, posX, negY, posY })
        {
            Input.ActionRelease(action);
        }

        var length = Mathf.Min(output.Length(), 1f);
        if (length < 0.002f)
        {
            return;
        }

        var raw = output.Normalized() * (Deadzone + ((1f - Deadzone) * length));
        if (raw.X != 0)
        {
            Input.ActionPress(raw.X < 0 ? negX : posX, Mathf.Abs(raw.X));
        }

        if (raw.Y != 0)
        {
            Input.ActionPress(raw.Y < 0 ? negY : posY, Mathf.Abs(raw.Y));
        }
    }

    /// <summary>
    /// Walks the navmesh path to <paramref name="goal"/> as a person would: steering smoothly toward a point a little
    /// way along the path, easing in and out of the walk, slowing for sharp turns. False once the walker has gone
    /// (the scene changed under it, as at the top of the stair).
    /// </summary>
    private async Task<bool> Walk(Rid map, Vector3 goal, float pace = 0.78f)
    {
        var body = _view().Body;
        var raw = NavigationServer3D.MapGetPath(map, body.GlobalPosition, goal, optimize: true);
        var path = raw.Select(PlanOf).ToList();
        if (path.Count == 0)
        {
            GD.PushWarning($"[demo] no path to {goal}");
            return true;
        }

        path[0] = PlanOf(body.GlobalPosition);
        var segment = 0;
        var forward = 0f;
        var stuck = (Distance: float.MaxValue, At: 0.0);
        var clock = 0.0;
        while (true)
        {
            if (!IsInstanceValid(body) || !body.IsInsideTree())
            {
                ReleaseAll();
                return false;
            }

            var dt = (float)GetPhysicsProcessDeltaTime();
            clock += dt;
            var pos = PlanOf(body.GlobalPosition);
            segment = Advance(path, segment, pos);
            var remaining = Remaining(path, segment, pos);
            if (remaining < 0.18f)
            {
                break;
            }

            if (remaining < stuck.Distance - 0.05f)
            {
                stuck = (remaining, clock);
            }
            else if (clock - stuck.At > 4)
            {
                GD.PushWarning($"[demo] stuck {remaining:0.00} m short of {goal}; going on.");
                break;
            }

            var ahead = Ahead(path, segment, pos, Mathf.Min(1.5f, remaining));
            var yaw = YawTo(ahead);
            var wantTurn = Mathf.Clamp(yaw * 1.8f, -0.95f, 0.95f);
            _turn = Mathf.Lerp(_turn, wantTurn, 1f - Mathf.Exp(-7f * dt));
            var wantTilt = Mathf.Clamp((-0.06f - Pitch()) * 2f, -0.5f, 0.5f);
            _tilt = Mathf.Lerp(_tilt, wantTilt, 1f - Mathf.Exp(-6f * dt));
            var wantForward = pace * Mathf.Clamp(remaining / 1.1f, 0.22f, 1f) * Mathf.Clamp(1f - (Mathf.Abs(yaw) / 1.1f), 0f, 1f);
            forward = Mathf.MoveToward(forward, wantForward, dt * (wantForward > forward ? 0.9f : 1.6f));
            Hold(_turn, _tilt, forward);
            await PhysicsFrame();
        }

        // Ease to a stop rather than halting dead.
        for (var t = 0f; t < 0.25f; t += (float)GetPhysicsProcessDeltaTime())
        {
            if (!IsInstanceValid(body) || !body.IsInsideTree())
            {
                break;
            }

            _turn *= 0.85f;
            _tilt *= 0.85f;
            forward *= 0.8f;
            Hold(_turn, _tilt, forward);
            await PhysicsFrame();
        }

        _turn = _tilt = 0;
        ReleaseAll();
        return true;
    }

    /// <summary>Turns the view, yaw and pitch, smoothly onto <paramref name="point"/>.</summary>
    private async Task LookAt(Vector3 point)
    {
        var clock = 0.0;
        while (clock < 7)
        {
            var dt = (float)GetPhysicsProcessDeltaTime();
            clock += dt;
            var eye = _view().Camera.GlobalPosition;
            var to = point - eye;
            var yaw = YawTo(PlanOf(point));
            var pitch = Mathf.Atan2(to.Y, new Vector2(to.X, to.Z).Length()) - Pitch();
            if (Mathf.Abs(yaw) < 0.012f && Mathf.Abs(pitch) < 0.012f && Mathf.Abs(_turn) < 0.05f && Mathf.Abs(_tilt) < 0.05f)
            {
                break;
            }

            _turn = Mathf.Lerp(_turn, Mathf.Clamp(yaw * 2.4f, -0.9f, 0.9f), 1f - Mathf.Exp(-7f * dt));
            _tilt = Mathf.Lerp(_tilt, Mathf.Clamp(pitch * 2.4f, -0.6f, 0.6f), 1f - Mathf.Exp(-7f * dt));
            Hold(_turn, _tilt, 0);
            await PhysicsFrame();
        }

        _turn = _tilt = 0;
        ReleaseAll();
        await PhysicsFrame();
    }

    private static int Advance(List<Vector2> path, int segment, Vector2 pos)
    {
        // Move on to a later segment once the walker is nearer it than the current one.
        while (segment < path.Count - 2 && DistanceToSegment(path[segment + 1], path[segment + 2], pos) <= DistanceToSegment(path[segment], path[segment + 1], pos) + 0.05f)
        {
            segment++;
        }

        return segment;
    }

    private static float DistanceToSegment(Vector2 a, Vector2 b, Vector2 p) => p.DistanceTo(Closest(a, b, p));

    private static Vector2 Closest(Vector2 a, Vector2 b, Vector2 p)
    {
        var ab = b - a;
        var t = ab.LengthSquared() < 1e-6f ? 0f : Mathf.Clamp((p - a).Dot(ab) / ab.LengthSquared(), 0f, 1f);
        return a + (ab * t);
    }

    private static float Remaining(List<Vector2> path, int segment, Vector2 pos)
    {
        if (path.Count == 1)
        {
            return pos.DistanceTo(path[0]);
        }

        var on = Closest(path[segment], path[segment + 1], pos);
        var length = on.DistanceTo(path[segment + 1]) + pos.DistanceTo(on);
        for (var i = segment + 1; i < path.Count - 1; i++)
        {
            length += path[i].DistanceTo(path[i + 1]);
        }

        return length;
    }

    private static Vector2 Ahead(List<Vector2> path, int segment, Vector2 pos, float distance)
    {
        if (path.Count == 1)
        {
            return path[0];
        }

        var at = Closest(path[segment], path[segment + 1], pos);
        for (var i = segment; i < path.Count - 1; i++)
        {
            var leg = at.DistanceTo(path[i + 1]);
            if (leg >= distance)
            {
                return at + ((path[i + 1] - at).Normalized() * distance);
            }

            distance -= leg;
            at = path[i + 1];
        }

        return path[^1];
    }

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

    private DebriefScreen? Debrief() =>
        GetTree().CurrentScene?.FindChildren("*", "Control", recursive: true, owned: false).OfType<DebriefScreen>().FirstOrDefault();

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
