using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Core.Case;
using Concessionaire.Game.Characters;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Levels.Villa;
using Concessionaire.Game.Prologue;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// TEST TOOL, not gameplay. Verifies the prologue end to end for the debug capture: it plays
/// as a stand-in player by pressing the same input actions a player would (<c>move_*</c>,
/// <c>look_*</c>, as a gamepad does), walking Nadia to each conversation group in the grand
/// hall, waiting until it is heard, pushing her into the open library arch and the shut doors (she must stay on the
/// floor), then up the stair. It never moves or turns her directly.
/// Its routes come from the villa's baked navmesh, added to the scene for the run only.
/// <para>
/// Only <see cref="ScreenshotRunner"/> creates it, and only in a debug build started with
/// <c>--test-drive --shots=DIR --scene=res://scenes/prologue/prologue.tscn</c>. It lives on the
/// tree's root, so it follows the run from the hall into the discovery scene: it climbs to the
/// office door, waits in its hearing zone through the conversation, watches the stumble, and
/// continues through the cards to the topic screen. In the Tutorial it chooses the case it was started with from the
/// list. In the Campaign it is first refused by a model that does not answer, then, for the waiting card, holds the case
/// Running (<see cref="CaseGenerationService.DebugHold"/>), goes back to the topic and on again, and releases it: into
/// the <c>--case=</c> case when one was loaded (the hand-off), else into a failure (the error card), where it
/// presses Try again, sees the waiting card return, fails it once more and changes the topic. It saves
/// captures along the way (file names carry the locale), then quits: exit 0 only if the run got
/// through.
/// </para>
/// </summary>
public partial class PrologueTestDriver : Node
{
    public const string NavmeshPath = "res://levels/villa/villa_navmesh.tres";

    private const double GroupTimeout = 240;
    private static readonly string[] Actions = ["move_forward", "move_back", "move_left", "move_right", "look_left", "look_right", "look_up", "look_down"];

    private readonly string _shots;
    private string _locale = "en_GB";
    private Func<CharacterBody3D> _player = () => throw new InvalidOperationException("No player yet.");
    private Func<double> _now = () => 0;

    public PrologueTestDriver(string shots)
    {
        _shots = shots.TrimEnd('/', '\\');
    }

    public PrologueTestDriver()
        : this(string.Empty)
    {
    }

    public override void _Ready()
    {
        Name = "PrologueTestDriver";
        ProcessMode = ProcessModeEnum.Always;
        DirAccess.MakeDirRecursiveAbsolute(_shots);
        Callable.From(Start).CallDeferred();
    }

    /// <summary>Keeps the real mouse, keyboard and pad out of the run, so it plays the same each time.</summary>
    public override void _Input(InputEvent @event)
    {
        Input.MouseMode = Input.MouseModeEnum.Visible;
        GetViewport().SetInputAsHandled();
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
            var ok = await Run();
            GetTree().Quit(ok ? 0 : 1);
        }
        catch (Exception exception)
        {
            GD.PushError($"[test-drive] failed: {exception}");
            GetTree().Quit(1);
        }
    }

    private async Task<bool> Run()
    {
        if (PrologueScene.Current is { } prologue)
        {
            if (!await DriveHall(prologue))
            {
                return false;
            }
        }

        if (!await WaitFor(() => DiscoveryScene.Current is { } d && d.IsNodeReady(), 15, "the discovery scene did not open"))
        {
            return false;
        }

        return await DriveDiscovery(DiscoveryScene.Current!);
    }

    private async Task<bool> DriveDiscovery(DiscoveryScene scene)
    {
        _locale = scene.Director.Locale;
        _player = () => scene.Player;
        _now = () => scene.Now;
        var beats = new HashSet<string>(StringComparer.Ordinal);
        scene.Beat += b =>
        {
            beats.Add(b);
            GD.Print($"[test-drive] cut-scene: {b}");
        };
        scene.Director.BeatHeard += e => GD.Print($"[test-drive] heard {e.GroupId}/{e.Beat.LineId} ({e.HeardInGroup}/{e.RequiredInGroup}) at {scene.Now:0.0}s");
        // --stumble-fault: the cut-scene throws after the cut to black; the cards must still come.
        var fault = OS.GetCmdlineUserArgs().Contains("--stumble-fault");
        DiscoveryScene.DebugFaultStumble = fault;
        if (fault)
        {
            GD.Print("[test-drive] a fault will be injected into the cut-scene.");
        }

        var map = await AddNavmesh(scene);
        await Seconds(1.5);
        await Shot("05_upstairs");

        var (centre, _) = scene.Zone;
        await WalkPath(map, centre + new Vector3(0.1f, 0, 0.5f));
        await TurnTo(PlanOf(centre + new Vector3(0, 0, -1f)));
        if (!await WaitFor(SubtitleShowing, 60, "no line was overheard at the door"))
        {
            return false;
        }

        await Shot("06_door");
        LogSubtitles("06_door");
        if (!await WaitFor(() => beats.Contains("stumble"), 120, "the door conversation did not end in the stumble"))
        {
            return false;
        }

        await Seconds(0.28);
        await Shot("07_stumble");
        if (!await WaitFor(() => beats.Contains("falling"), 10, "the tray did not fall"))
        {
            return false;
        }

        await Shot("08_falling");
        if (fault)
        {
            GD.Print("[test-drive] the cut-scene faulted; the cards should follow on black.");
        }
        else
        {
            if (!await WaitFor(() => beats.Contains("voice"), 10, "there was no voice over black"))
            {
                return false;
            }

            await Seconds(1.0);
            await Shot("09_voice");
        }

        if (!await PressCard(scene, "10_discovery_card") || !await PressCard(scene, "11_sealed_card"))
        {
            return false;
        }

        return await DriveTopic();
    }

    /// <summary>What to learn, asked once the prologue is over, and the case waited for on the same screen.</summary>
    private async Task<bool> DriveTopic()
    {
        if (!await WaitFor(() => TopicScreen.Current is { } t && t.IsNodeReady() && !SceneFader.Instance.IsBusy, 30, "the topic screen did not follow the prologue"))
        {
            return false;
        }

        if (!SaveService.Instance.PrologueFinished)
        {
            GD.PushError("[test-drive] FAIL: the prologue is over but is not remembered as finished");
            return false;
        }

        var cases = CaseGenerationService.Instance;
        GD.Print($"[test-drive] prologue memory: {string.Join(" | ", cases.PrologueLines)}");
        await Seconds(1.4);
        await Shot("12_topic");
        var screen = TopicScreen.Current!;
        if (screen.Picker is { } picker)
        {
            var id = cases.Tutorial?.Info.Id ?? picker.CaseIds[0];
            GD.Print($"[test-drive] the list holds {string.Join(", ", picker.CaseIds)}; choosing {id}");
            picker.CaseButtons[picker.CaseIds.IndexOf(id)].EmitSignal(BaseButton.SignalName.Pressed);
            return await HandedOn();
        }

        // A model that does not answer: refused here with its reason, and what was written stays.
        const string topic = "Tides";
        screen.DebugFill(topic, "Hana");
        CampaignGate.DebugUnreachable = true;
        screen.Topic!.DebugBegin();
        if (!await WaitFor(() => screen.Topic.Status == "ui.topic.model_unreachable", 5, "the topic screen did not say that the model is unreachable"))
        {
            return false;
        }

        CampaignGate.DebugUnreachable = false;
        await Seconds(0.4);
        await Shot("12_topic_refused");

        // Held Running, the case is waited for; Back asks for the topic again, with the lines kept.
        var ready = cases.Job is { State: JobState.Ready };
        cases.DebugHold(GenerationStage.WritingTestimony);
        GD.Print($"[test-drive] the case is held Running; it will be released into {(ready ? "the hand-off" : "the error card")}.");
        var heard = cases.PrologueLines.Count;
        GameFlow.CaseChosen(screen);
        if (!await Waiting(screen, "12_waiting"))
        {
            return false;
        }

        screen.WaitCard!.BackButton!.EmitSignal(BaseButton.SignalName.Pressed);
        await Seconds(0.6);
        if (screen.WaitCard is not null || !screen.Topic.IsVisibleInTree() || screen.Topic.Lines != (topic, "Hana"))
        {
            GD.PushError($"[test-drive] FAIL: Back from the waiting card did not bring the topic back as it was: {screen.Topic.Lines}");
            return false;
        }

        if (!ready)
        {
            cases.DebugHold(GenerationStage.WritingPuzzles);
        }

        GameFlow.CaseChosen(screen);
        if (!await Waiting(screen, "12_waiting_again"))
        {
            return false;
        }

        cases.DebugRelease();
        if (ready)
        {
            return await HandedOn();
        }

        if (!await WaitFor(() => screen.WaitCard is { ShowsFailure: true, BackButton: not null, RetryButton: not null, TopicButton: not null }, 10, "the error card did not show, with Try again and Change the topic"))
        {
            return false;
        }

        await Seconds(1.4);
        await Shot("13_error");
        var card = screen.WaitCard!;
        if (GetViewport().GuiGetFocusOwner() != card.RetryButton)
        {
            GD.PushError("[test-drive] FAIL: Try again does not have the focus on the error card");
            return false;
        }

        // Try again: the waiting card comes back up, and the run still remembers the prologue.
        card.RetryButton!.EmitSignal(BaseButton.SignalName.Pressed);
        if (!await WaitFor(() => screen.WaitCard is { ShowsFailure: false, BackButton: not null } && cases.Job is { State: JobState.Running }, 10, "Try again did not bring the waiting card back"))
        {
            return false;
        }

        if (cases.PrologueLines.Count != heard)
        {
            GD.PushError($"[test-drive] FAIL: Try again lost the prologue memory ({heard} lines before, {cases.PrologueLines.Count} after)");
            return false;
        }

        await Seconds(1.6);
        await Shot("14_retry_waiting");
        GD.Print("[test-drive] Try again brought the waiting card back");
        cases.DebugRelease();
        if (!await WaitFor(() => screen.WaitCard is { ShowsFailure: true, BackButton: not null, RetryButton: not null }, 10, "the retried case did not end on the error card"))
        {
            return false;
        }

        await Seconds(1.4);
        await Shot("15_error_again");
        screen.WaitCard!.TopicButton!.EmitSignal(BaseButton.SignalName.Pressed);
        await Seconds(0.6);
        if (screen.WaitCard is not null || screen.Topic.Lines != (topic, "Hana") || cases.PrologueLines.Count != heard)
        {
            GD.PushError($"[test-drive] FAIL: Change the topic did not bring the topic back as it was: {screen.Topic.Lines}, {cases.PrologueLines.Count} of {heard} lines remembered");
            return false;
        }

        GD.Print("[test-drive] the failed case ended on the error card, and the topic can be changed");
        return true;
    }

    /// <summary>The waiting card is up, says how it is going, and its clock runs.</summary>
    private async Task<bool> Waiting(TopicScreen screen, string shot)
    {
        if (!await WaitFor(() => screen.WaitCard is { ShowsFailure: false, WaitTime: { Length: > 0 }, WaitNote: "ui.case.wait_note" }, 10, "the waiting card did not show"))
        {
            return false;
        }

        var from = screen.WaitCard!.WaitTime;
        await Seconds(1.6);
        await Shot(shot);
        return await WaitFor(() => screen.WaitCard?.WaitTime != from, 3, "the waiting card's clock does not run");
    }

    private async Task<bool> HandedOn()
    {
        if (!await WaitFor(() => InvestigationScene.Current is { Session: not null }, 40, "the hand-off did not open the investigation"))
        {
            return false;
        }

        await Seconds(2.0);
        await Shot("13_handoff");
        GD.Print("[test-drive] handed on to the investigation");
        return true;
    }

    /// <summary>Waits for the scene's next card, captures it and presses its button.</summary>
    private async Task<bool> PressCard(DiscoveryScene scene, string shot)
    {
        if (!await WaitFor(() => scene.Card is { } c && c.IsNodeReady(), 20, $"no card for {shot}"))
        {
            return false;
        }

        var card = scene.Card!;

        // The black lifts off the held shot and the words follow: let both settle.
        await Seconds(4.0);
        await Shot(shot);
        card.Button.EmitSignal(BaseButton.SignalName.Pressed);
        return await WaitFor(() => scene.Card != card, 5, "the card did not go");
    }

    private async Task<bool> DriveHall(PrologueScene scene)
    {
        var director = scene.Director;
        _locale = director.Locale;
        _player = () => scene.Player;
        _now = () => scene.Now;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        director.BeatHeard += e => GD.Print($"[test-drive] heard {e.GroupId}/{e.Beat.LineId} ({e.HeardInGroup}/{e.RequiredInGroup}) at {scene.Now:0.0}s");
        director.GroupComplete += g => GD.Print($"[test-drive] group {g} complete at {scene.Now:0.0}s");
        director.AllComplete += () => GD.Print($"[test-drive] all heard, stair open at {scene.Now:0.0}s");

        // Every line from someone with a face moves their mouth within half a second.
        var actorLines = 0;
        var mouthsMoved = 0;
        var mouthsMissed = 0;
        var pending = new List<(CharacterActor Actor, double Deadline, bool Moved)>();
        director.LineSpoken += line =>
        {
            if (scene.Acting.Actor(line.SpeakerId) is { } actor && line.EndsAt - line.StartedAt > 0.6)
            {
                actorLines++;
                pending.Add((actor, scene.Now + 0.5, false));
            }
        };
        void CheckMouths()
        {
            for (var i = pending.Count - 1; i >= 0; i--)
            {
                var (actor, deadline, _) = pending[i];
                if (actor.IsSpeaking && actor.MouthOpen > 0.02f)
                {
                    mouthsMoved++;
                    pending.RemoveAt(i);
                }
                else if (scene.Now > deadline)
                {
                    GD.PushError($"[test-drive] {actor.CharacterId} did not move their mouth within 0.5 s of their line.");
                    mouthsMissed++;
                    pending.RemoveAt(i);
                }
            }
        }

        GetTree().ProcessFrame += CheckMouths;
        var map = await AddNavmesh(scene);

        await Seconds(2.0);
        await Shot("01_start");
        if (!await PauseAndResume(scene))
        {
            return false;
        }

        var overheardShot = false;
        var progressShot = false;
        foreach (var group in director.Content.Groups)
        {
            var (centre, radius) = scene.Zone(group.Id);
            var others = director.Content.Groups.Where(g => g.Id != group.Id).Select(g => scene.Zone(g.Id)).ToArray();
            await WalkPath(map, StandPoint(map, centre, radius, others));
            await TurnTo(PlanOf(centre));

            var started = scene.Now;
            while (!director.Progress.First(p => p.GroupId == group.Id).IsComplete && scene.Now - started < GroupTimeout)
            {
                // A table's line mid-way, its row fully up: the subtitle as the player reads it.
                if (!overheardShot && HallSubtitleAtFullLife(scene) is { } rows)
                {
                    overheardShot = true;
                    GD.Print($"[test-drive] hall subtitle at full life: {rows}");
                    await Shot("02_overhear");
                }

                await Frame();
            }

            if (!progressShot)
            {
                progressShot = true;
                await Seconds(0.5);
                await Shot("03_progress");
            }
        }

        GetTree().ProcessFrame -= CheckMouths;
        GD.Print($"[test-drive] {mouthsMoved} of {actorLines} lines from the party moved a mouth");
        if (actorLines == 0 || mouthsMissed > 0)
        {
            GD.PushError("[test-drive] the party's lines did not move their mouths.");
            return false;
        }

        if (!director.IsStairOpen)
        {
            GD.PushError("[test-drive] the stair did not open.");
            return false;
        }

        if (!await PushIntoOpenings(scene, map))
        {
            return false;
        }

        await WalkPath(map, Marker(scene, "NpcSpot_hall_stair_foot"));
        await TurnTo(PlanOf(Marker(scene, "NpcSpot_hall_landing")));
        await Seconds(0.6);
        await Shot("04_stair_open");

        await WalkPath(map, Marker(scene, "Entry_hall_stair_head_west"));
        return true;
    }

    /// <summary>
    /// The prologue loads only the hall, so there is no floor beyond its open library arch or its hinged doors. The
    /// doors must all be shut, and three seconds of the forward key into the arch and into each door on this floor
    /// must leave her standing in the hall.
    /// </summary>
    private async Task<bool> PushIntoOpenings(PrologueScene scene, Rid map)
    {
        var doors = scene.FindChildren("Swing_*", nameof(Node3D), recursive: true, owned: false).OfType<VillaDoor>().ToList();
        var loose = doors.Where(d => d.IsOpen || !d.IsBlocked).Select(d => d.Key).ToList();
        if (doors.Count == 0 || loose.Count > 0)
        {
            GD.PushError($"[test-drive] FAIL: the hall's hinged doors must be shut in the prologue; found {doors.Count}, open: {string.Join(", ", loose)}");
            return false;
        }

        if (!await PushInto(scene, map, PrologueScene.LibraryArchMarker, Marker(scene, "Entry_hall_from_library")))
        {
            return false;
        }

        foreach (var name in doors.Select(d => $"Door_{d.Key}"))
        {
            // The gallery's door is past the stair head, where the prologue ends. All of them are in east walls.
            var at = Marker(scene, name);
            if (at.Y < 1f && !await PushInto(scene, map, name, at + (Vector3.Left * 1.2f)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Walks to <paramref name="from"/>, then holds the forward key into the opening for three seconds.</summary>
    private async Task<bool> PushInto(PrologueScene scene, Rid map, string opening, Vector3 from)
    {
        var goal = Marker(scene, opening);
        await WalkPath(map, from);
        await TurnTo(PlanOf(goal));

        var lowest = scene.Player.GlobalPosition.Y;
        var started = scene.Now;
        Input.ActionPress("move_forward");
        while (scene.Now - started < 3)
        {
            await Frame();
            lowest = Mathf.Min(lowest, scene.Player.GlobalPosition.Y);
        }

        ReleaseAll();
        var at = scene.Player.GlobalPosition;
        if (lowest < goal.Y - 0.2f || !scene.Player.IsOnFloor())
        {
            GD.PushError($"[test-drive] FAIL: Nadia left the floor through {opening}: at {at}, {goal.Y - lowest:0.0} m down");
            return false;
        }

        // Held up short of the opening, the push would prove nothing; past it, she is out of the hall.
        var gap = new Vector2(at.X - goal.X, at.Z - goal.Z).Length();
        if (gap > 0.65f || Mathf.Abs(at.X) > Mathf.Abs(goal.X))
        {
            GD.PushError($"[test-drive] FAIL: Nadia did not stop at {opening}: {gap:0.00} m from it, at {at}");
            return false;
        }

        GD.Print($"[test-drive] three seconds into {opening} left her on the hall floor, at {at}");
        return true;
    }

    /// <summary>A spot inside the group's zone (about four fifths out) and as far as it can be from every other zone, on the navmesh.</summary>
    private static Vector3 StandPoint(Rid map, Vector3 centre, float radius, (Vector3 Centre, float Radius)[] others)
    {
        var best = centre;
        var bestMargin = float.MinValue;
        for (var i = 0; i < 16; i++)
        {
            var angle = Mathf.Tau * i / 16;
            var candidate = centre + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius * 0.78f;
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
            : throw new InvalidOperationException($"The level has no {name} marker.");

    /// <summary>Adds the villa's baked navmesh to the scene for routing, and waits until the map has it.</summary>
    private async Task<Rid> AddNavmesh(Node scene)
    {
        scene.AddChild(new NavigationRegion3D { Name = "TestDriveNavmesh", NavigationMesh = GD.Load<NavigationMesh>(NavmeshPath) });
        var map = _player().GetWorld3D().NavigationMap;
        while (NavigationServer3D.MapGetIterationId(map) == 0 || NavigationServer3D.MapGetClosestPoint(map, _player().GlobalPosition) == Vector3.Zero)
        {
            await Frame();
        }

        return map;
    }

    private void LogSubtitles(string shot)
    {
        var layer = GetTree().CurrentScene?.FindChild("Subtitles", recursive: true, owned: false) as SubtitleLayer;
        var rows = layer?.GetChild<Control>(0).GetChildren().OfType<Control>().Select(r => r.Modulate.A.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
        GD.Print($"[test-drive] {shot}: subtitles visible={layer?.IsVisibleInTree()} lines={layer?.VisibleLines} rows=[{string.Join(", ", rows ?? [])}]");
    }

    /// <summary>The subtitle rows, logged, once a table's line is mid-way and its row fully faded in; else null.</summary>
    private static string? HallSubtitleAtFullLife(PrologueScene scene)
    {
        if (scene.FindChild("Subtitles", recursive: true, owned: false) is not SubtitleLayer layer)
        {
            return null;
        }

        var now = scene.Now;
        var rows = layer.Rows.ToArray();
        var full = rows.Any(r => r.Line.GroupId is not null && r.Alpha >= 0.95f && now > r.Line.StartedAt + 0.6 && now < r.Line.EndsAt - 0.6);
        return full
            ? string.Join("; ", rows.Select(r => $"{r.Line.GroupId}/{r.Line.LineId ?? "free"} alpha {r.Alpha:0.00} at {now - r.Line.StartedAt:0.0} of {r.Line.EndsAt - r.Line.StartedAt:0.0} s"))
            : null;
    }

    private bool SubtitleShowing() =>
        GetTree().CurrentScene?.FindChild("Subtitles", recursive: true, owned: false) is SubtitleLayer { VisibleLines: > 0 } layer &&
        layer.GetChild<Control>(0).GetChildren().OfType<Control>().Any(row => row.Modulate.A > 0.6f);

    /// <summary>The signed yaw (radians) from her facing to a plan point; positive is to her left.</summary>
    private float YawTo(Vector2 plan)
    {
        var player = _player();
        var forward = -player.GlobalBasis.Z;
        var to = WorldOf(plan) - player.GlobalPosition;
        return new Vector2(forward.X, forward.Z).AngleTo(new Vector2(to.X, to.Z)) * -1f;
    }

    /// <summary>Holds the look stick toward the point, like a player turning with a gamepad.</summary>
    private static void Steer(float yaw)
    {
        var strength = Mathf.Clamp(Mathf.Abs(yaw) * 2.5f, 0.15f, 1f);
        Input.ActionRelease("look_left");
        Input.ActionRelease("look_right");
        if (Mathf.Abs(yaw) > 0.03f)
        {
            Input.ActionPress(yaw > 0 ? "look_left" : "look_right", strength);
        }
    }

    private async Task TurnTo(Vector2 plan)
    {
        var started = _now();
        while (Mathf.Abs(YawTo(plan)) > 0.05f && _now() - started < 5)
        {
            Steer(YawTo(plan));
            await Frame();
        }

        ReleaseAll();
    }

    /// <summary>Walks the navmesh path to <paramref name="goal"/>, corner by corner.</summary>
    private async Task WalkPath(Rid map, Vector3 goal)
    {
        var path = NavigationServer3D.MapGetPath(map, _player().GlobalPosition, goal, optimize: true);
        foreach (var corner in path.Skip(1))
        {
            if (!await WalkTo(PlanOf(corner)))
            {
                return;
            }
        }
    }

    /// <summary>Walks to <paramref name="plan"/>; false once Nadia has gone (the scene changed under her, as it does at the top of the stair).</summary>
    private async Task<bool> WalkTo(Vector2 plan)
    {
        var player = _player();
        var started = _now();
        var best = (Distance: float.MaxValue, At: started);
        while (true)
        {
            if (!IsInstanceValid(player) || !player.IsInsideTree())
            {
                ReleaseAll();
                return false;
            }

            var offset = WorldOf(plan) - player.GlobalPosition;
            var distance = new Vector2(offset.X, offset.Z).Length();
            if (distance < 0.25f)
            {
                break;
            }

            if (distance < best.Distance - 0.05f)
            {
                best = (distance, _now());
            }
            else if (_now() - best.At > 4)
            {
                GD.PushWarning($"[test-drive] stuck {distance:0.00} m from {plan}; going on.");
                break;
            }

            var yaw = YawTo(plan);
            Steer(yaw);
            Input.ActionRelease("move_forward");
            if (Mathf.Abs(yaw) < 0.6f)
            {
                Input.ActionPress("move_forward", Mathf.Clamp(distance / 0.8f, 0.3f, 1f));
            }

            await Frame();
        }

        ReleaseAll();
        return true;
    }

    /// <summary>
    /// Esc in the hall puts the pause card up, with the scene stopped and Nadia standing still; Esc on the card puts
    /// it down. The driver keeps real input out of the run, so the Esc is handed to the scene and the card directly.
    /// </summary>
    private async Task<bool> PauseAndResume(PrologueScene scene)
    {
        var esc = new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = true };
        scene._UnhandledInput(esc);
        if (!await WaitFor(() => PauseCard.Current is not null && GetTree().Paused, 5, "Esc did not put the pause card up in the hall"))
        {
            return false;
        }

        if (scene.Player.InputEnabled)
        {
            GD.PushError("[test-drive] Nadia still walks under the pause card.");
            return false;
        }

        var clock = scene.Now;
        await Seconds(1.0);
        if (scene.Now != clock)
        {
            GD.PushError("[test-drive] the prologue's clock ran under the pause card.");
            return false;
        }

        await Shot("01_pause");
        PauseCard.Current!._UnhandledInput(esc);
        if (!await WaitFor(() => PauseCard.Current is null && !GetTree().Paused && scene.Player.InputEnabled, 5, "Esc did not put the pause card down"))
        {
            return false;
        }

        Input.MouseMode = Input.MouseModeEnum.Visible;
        GD.Print("[test-drive] the pause card went up and down in the hall");
        return true;
    }

    private async Task<bool> WaitFor(Func<bool> condition, double seconds, string failure)
    {
        var deadline = Time.GetTicksMsec() + (ulong)(seconds * 1000 / Engine.TimeScale);
        while (!condition())
        {
            if (Time.GetTicksMsec() > deadline)
            {
                GD.PushError($"[test-drive] {failure}.");
                return false;
            }

            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        return true;
    }

    private async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);

    private async Task Seconds(double seconds) => await ToSignal(GetTree().CreateTimer(seconds, processAlways: true), SceneTreeTimer.SignalName.Timeout);

    private async Task Shot(string name)
    {
        if (DisplayServer.GetName() == "headless")
        {
            // Nothing is drawn, so there is nothing to wait for or to save.
            return;
        }

        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var image = GetViewport().GetTexture().GetImage();
        var path = $"{_shots}/prologue_{name}_{_locale}.png";
        var error = image.SavePng(path);
        GD.Print(error == Error.Ok ? $"[test-drive] saved {image.GetWidth()}x{image.GetHeight()} {path}" : $"[test-drive] capture failed: {error}");
    }
}
