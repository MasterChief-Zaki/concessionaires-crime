using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Core.Case;
using Concessionaire.Core.Prologue;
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
/// hall, waiting until it is heard, pushing her into a guest who stands, the open library arch and the shut doors (she
/// must stay on the floor), then up the stair. Before the first table it looks for a way to everything she needs.
/// It never moves or turns her directly, but for one step of the physics in
/// which she is walked into everyone who stands and put back (<see cref="PeopleCheck"/>).
/// Its routes come from a navmesh of the hall as it stands, guests included (<see cref="InputWalker.AddNavmesh"/>).
/// <para>
/// Before the first table she picks Madame Nawal's earring up with the interact key; with <c>--leave-earring</c> she
/// passes it by, and it must lie there until it is too late, then be gone once nobody looks. Either way Nadia's own
/// captions must come after each table, and never while anyone else is being overheard.
/// </para>
/// <para>
/// With <c>--hurry</c> it plays the player who waits for nothing: from table to table, straight up the stair and to the
/// door. What Nadia says of the earring must still have been read in full before the stumble. That run takes no captures
/// of the crash, and logs its longest frame instead. <c>--tables=g3,g4,g2,g1</c> sets the order of the tables.
/// </para>
/// <para>
/// The opening film comes first, and is watched; <c>--skip-film</c> leaves it at once, and <c>--film-check</c> checks
/// every way out of it and plays nothing else (see the film part of this class).
/// </para>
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
/// through. With <c>--headless --fixed-fps 60</c> it plays the same evening without captures, faster than life.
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

    /// <summary>How long each line of Nadia's has stood in the captions, in seconds.</summary>
    private readonly Dictionary<OverheardLine, double> _captioned = [];
    private readonly bool _hurries = OS.GetCmdlineUserArgs().Contains("--hurry");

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
        GetTree().ProcessFrame += WatchCaptions;
        Callable.From(Start).CallDeferred();
    }

    /// <summary>Keeps the real mouse, keyboard and pad out of the run, so it plays the same each time.</summary>
    public override void _Input(InputEvent @event)
    {
        if (_sending)
        {
            return;
        }

        Input.MouseMode = Input.MouseModeEnum.Visible;
        GetViewport().SetInputAsHandled();
    }

    public override void _ExitTree()
    {
        GetTree().ProcessFrame -= WatchCaptions;
        ReleaseAll();
    }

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
        if (OS.GetCmdlineUserArgs().Contains("--film-check"))
        {
            return await CheckFilm();
        }

        if (PrologueScene.Current is { } prologue)
        {
            if (!await PassFilm(prologue) || !await DriveHall(prologue))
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

        var said = new List<string>();
        scene.Asides.Spoke += line =>
        {
            said.Add(line.LineId ?? line.Text);
            GD.Print($"[test-drive] Nadia says {line.LineId} at {line.StartedAt:0.0}s for {line.EndsAt - line.StartedAt:0.0}s");
        };
        var map = await AddNavmesh(scene);
        if (!_hurries)
        {
            if (!await WaitFor(() => said.Contains(NadiaEvening.TwoGlassesLine), 10, "she did not count the glasses upstairs"))
            {
                return false;
            }

            await Seconds(0.8);
            await Shot("05_upstairs");
            if (!NadiaCaptioned())
            {
                GD.PushError("[test-drive] FAIL: her line upstairs has no caption.");
                return false;
            }
        }

        var (centre, _) = scene.Zone;
        await WalkPath(map, centre + new Vector3(0.1f, 0, 0.5f));
        await TurnTo(PlanOf(centre + new Vector3(0, 0, -1f)));
        if (!await WaitFor(SubtitleShowing, 60, "no line was overheard at the door"))
        {
            return false;
        }

        await Shot("06_door");
        LogSubtitles("06_door");
        if (!HandsFit(scene.Player, "at the door"))
        {
            return false;
        }

        var release = WatchRelease(scene);
        if (!await WaitFor(() => beats.Contains("order"), 120, "she did not speak up at the door"))
        {
            return false;
        }

        await Seconds(0.8);
        await Shot("06_order");
        if (!await WaitFor(() => beats.Contains("stumble"), 120, "the door conversation did not end in the stumble"))
        {
            return false;
        }

        if (_hurries)
        {
            var unread = new[] { NadiaEvening.NawalLine, NadiaEvening.KeepLine, NadiaEvening.TwoGlassesLine, NadiaEvening.OrderLine }.Where(l => !WasRead(l)).ToArray();
            if (unread.Length > 0)
            {
                GD.PushError($"[test-drive] FAIL: in a hurry the player never got to read {string.Join(", ", unread)}.");
                return false;
            }

            GD.Print("[test-drive] in a hurry, all she says of the earring was still read before the stumble");
            var began = Time.GetTicksUsec();
            var (last, longest, at) = (began, 0ul, 0ul);
            while (!beats.Contains("black"))
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var now = Time.GetTicksUsec();
                (longest, at) = now - last > longest ? (now - last, last - began) : (longest, at);
                last = now;
            }

            GD.Print($"[test-drive] the crash: longest frame {longest / 1000.0:0.0} ms, {at / 1e6:0.00} s after the stumble");
        }
        else if (!await CaptureCrash(beats))
        {
            return false;
        }

        if (release.Count > 0)
        {
            GD.PushError($"[test-drive] FAIL: {release[0]}.");
            return false;
        }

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

        // With the simple view there is no house front to walk up to: the wait is on this screen.
        SettingsService.Instance.Update(s => s.WithWindowView(Concessionaire.Core.Settings.WindowView.Simple));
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

    /// <summary>The stumble, the first glass breaking, and the glasses broken.</summary>
    private async Task<bool> CaptureCrash(HashSet<string> beats)
    {
        await Seconds(0.28);
        await Shot("07_stumble");
        if (!await WaitFor(() => beats.Contains("falling"), 10, "the tray did not fall"))
        {
            return false;
        }

        await Shot("08_falling");
        await Seconds(0.3);
        await Shot("08_falling_2");
        await Seconds(0.3);
        await Shot("08_falling_3");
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
        var asides = new List<OverheardLine>();
        var talkedOver = 0;
        OverheardLine? overheard = null;
        director.LineSpoken += line =>
        {
            // At a table the hall's stray remarks do not reach her.
            overheard = line.GroupId is null && director.FocusedGroupId is not null ? overheard : line;
        };
        scene.Evening.Asides.Spoke += line =>
        {
            asides.Add(line);
            GD.Print($"[test-drive] Nadia says {line.LineId} at {line.StartedAt:0.0}s for {line.EndsAt - line.StartedAt:0.0}s");
            if (overheard is { } other && scene.Now < other.EndsAt && (other.GroupId is null || other.GroupId == director.FocusedGroupId))
            {
                talkedOver++;
                GD.PushError($"[test-drive] FAIL: {line.LineId} talks over {other.LineId ?? "a line"}.");
            }
        };
        scene.Evening.Asides.BrokeOff += line => GD.Print($"[test-drive] Nadia breaks off {line.LineId} at {scene.Now:0.0}s");
        var saidGone = false;
        var goneTooSoon = false;
        director.BeatHeard += heard => saidGone |= heard.Beat.LineId is NadiaEvening.EarringGoneLine or NadiaEvening.PastNineLine;
        scene.Evening.EarringGone += byPlayer =>
        {
            goneTooSoon |= !byPlayer && !saidGone;
            GD.Print($"[test-drive] the earring left the floor at {scene.Now:0.0}s, {(byPlayer ? "picked up" : "unseen")}");
        };
        var map = await AddNavmesh(scene);

        await Seconds(2.0);
        await Shot("01_start");
        if (!await PauseAndResume(scene) || !await GuestsStopHer(scene) || !HasWaysThroughTheHall(scene, map) || !await HandsInStride(scene.Player))
        {
            return false;
        }

        var leaves = OS.GetCmdlineUserArgs().Contains("--leave-earring");
        if (!(_hurries && leaves) && !await GoToEarring(scene, map, leaves, asides))
        {
            return false;
        }

        var overheardShot = false;
        var progressShot = false;
        foreach (var group in TablesInOrder(director))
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

            if (_hurries)
            {
                continue;
            }

            if (!progressShot)
            {
                progressShot = true;
                if (!HandsFit(scene.Player, "listening"))
                {
                    return false;
                }

                await Seconds(0.5);
                await Shot("03_progress");
            }

            // What she makes of it, once it is quiet.
            if (AfterTable(group.Id) is { } expected)
            {
                if (!await WaitFor(() => asides.Any(a => a.LineId == expected), 30, $"Nadia did not say {expected} after {group.Id}"))
                {
                    return false;
                }

                await Seconds(0.8);
                await Shot($"03_nadia_{group.Id}");
                if (scene.Evening.Asides.IsSpeaking && !NadiaCaptioned())
                {
                    GD.PushError($"[test-drive] FAIL: {expected} has no caption.");
                    return false;
                }

                await WaitFor(() => !scene.Evening.Asides.IsSpeaking, 15, "Nadia did not finish");
            }
        }

        GetTree().ProcessFrame -= CheckMouths;
        GD.Print($"[test-drive] {mouthsMoved} of {actorLines} lines from the party moved a mouth");
        if (actorLines == 0 || mouthsMissed > 0)
        {
            GD.PushError("[test-drive] the party's lines did not move their mouths.");
            return false;
        }

        if (_hurries)
        {
            var done = scene.Now;
            scene.Finished += () => GD.Print($"[test-drive] up the stair {scene.Now - done:0.0}s after the last table; still to say: {(DiscoveryScene.StillToSay.Count > 0 ? string.Join(", ", DiscoveryScene.StillToSay) : "nothing")}");
            await WalkPath(map, Marker(scene, "Entry_hall_stair_head_west"));
            if (talkedOver > 0 || goneTooSoon || scene.Evening.EarringOnFloor)
            {
                GD.PushError($"[test-drive] FAIL: Nadia's evening went wrong: talked over {talkedOver}, earring gone too soon {goneTooSoon}, on the floor {scene.Evening.EarringOnFloor}");
                return false;
            }

            return true;
        }

        if (talkedOver > 0 || goneTooSoon || scene.Earring is not null || asides.All(a => a.LineId != NadiaEvening.StartLine)
            || asides.Any(a => a.LineId == NadiaEvening.EarringLine) == leaves)
        {
            GD.PushError($"[test-drive] FAIL: Nadia's evening went wrong: talked over {talkedOver}, earring gone too soon {goneTooSoon}, on the floor {scene.Earring is not null}, said {string.Join(", ", asides.Select(a => a.LineId))}");
            return false;
        }

        if (!director.IsStairOpen)
        {
            GD.PushError("[test-drive] the stair did not open.");
            return false;
        }

        if (!await PushIntoGuest(scene, map) || !await PushIntoOpenings(scene, map))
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

    /// <summary>The tables as <c>--tables=</c> has them, else as the content does.</summary>
    private static IEnumerable<ConversationGroupSpec> TablesInOrder(PrologueDirector director)
    {
        const string Option = "--tables=";
        var order = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(Option, StringComparison.Ordinal))?[Option.Length..].Split(',') ?? [];
        return director.Content.Groups.OrderBy(g => Array.IndexOf(order, g.Id));
    }

    /// <summary>The last line of her thought after a table, or null where she says nothing.</summary>
    private static string? AfterTable(string group) => group switch
    {
        NadiaEvening.LadysTable => NadiaEvening.LadyLine,
        NadiaEvening.SamirsTable => NadiaEvening.SamirLine,
        NadiaEvening.NawalsTable => NadiaEvening.KeepLine,
        _ => null,
    };

    /// <summary>
    /// Walks to the foot of the stair and looks at the earring: the prompt must offer it, Yassin must have a clear view
    /// of it from his chair, and the interact key must pick it up, unless she <paramref name="leaves"/> it.
    /// <paramref name="asides"/> is what Nadia has said so far.
    /// </summary>
    private async Task<bool> GoToEarring(PrologueScene scene, Rid map, bool leaves, List<OverheardLine> asides)
    {
        var spot = HallEarring.Spot;
        await WalkPath(map, NavigationServer3D.MapGetClosestPoint(map, spot + new Vector3(0.55f, 0, 2.2f)));
        await LookAt(scene, spot);

        // Its glint comes and goes: a few looks at it.
        for (var look = 1; look <= 4; look++)
        {
            await Shot($"01_earring_far_{look}");
            await Seconds(0.45);
        }

        await WalkPath(map, NavigationServer3D.MapGetClosestPoint(map, spot + new Vector3(0.3f, 0, 0.95f)));
        await LookAt(scene, spot);
        if (!await WaitFor(() => scene.Prompt == "ui.interact.pick_up", 5, $"no prompt at the earring, from {scene.Player.GlobalPosition}"))
        {
            return false;
        }

        await Seconds(0.4);
        await Shot("01_earring_prompt");

        if (scene.Acting.Actor("static:S2") is not { } yassin)
        {
            GD.PushError("[test-drive] FAIL: Yassin is not in the hall.");
            return false;
        }

        foreach (var (what, at) in new[] { ("the earring", spot + new Vector3(0, 0.12f, 0)), ("Nadia", scene.Player.Camera.GlobalPosition) })
        {
            var sight = PhysicsRayQueryParameters3D.Create(yassin.EyePoint, at, Interactable.WorldLayer, [scene.Player.GetRid()]);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            var hit = scene.GetWorld3D().DirectSpaceState.IntersectRay(sight);
            var aside = Mathf.RadToDeg((-yassin.GlobalBasis.Z).AngleTo((at - yassin.EyePoint) with { Y = 0 }));
            GD.Print($"[test-drive] Yassin sees {what} {yassin.EyePoint.DistanceTo(at):0.0} m away, {aside:0} degrees off straight ahead: {(hit.Count == 0 ? "clear" : $"blocked by {(hit["collider"].AsGodotObject() as Node)?.GetPath()}")}");
            if (hit.Count > 0)
            {
                GD.PushError($"[test-drive] FAIL: Yassin cannot see {what}.");
                return false;
            }
        }

        // What he has before his eyes.
        var eye = new Camera3D { Name = "YassinView", Fov = 40 };
        scene.AddChild(eye);
        eye.GlobalPosition = yassin.EyePoint + ((spot - yassin.EyePoint).Normalized() * 0.25f);
        eye.LookAt(spot + new Vector3(0, 0.7f, 0));
        eye.MakeCurrent();
        await Frame();
        await Shot("01_yassin_view");
        scene.Player.Camera.MakeCurrent();
        eye.QueueFree();
        await Frame();

        if (leaves)
        {
            GD.Print("[test-drive] she leaves the earring where it is.");
            return true;
        }

        // The earring lies in earshot of a table. A word about it goes before what she makes of the table, which is then
        // soon too late to say: this run wants to hear both.
        if (scene.Director.FocusedGroupId is { } near && AfterTable(near) is { } remark
            && !await WaitFor(() => asides.Any(a => a.LineId == remark), 60, $"Nadia did not say {remark} at the earring"))
        {
            return false;
        }

        scene._UnhandledInput(new InputEventAction { Action = "interact", Pressed = true });
        await Seconds(0.22);
        await Shot("01_earring_taken");
        if (scene.Earring is not null || scene.Prompt is not null)
        {
            GD.PushError("[test-drive] FAIL: the interact key did not pick the earring up.");
            return false;
        }

        await Seconds(1.6);
        await Shot("01_earring_line");
        return await WaitFor(() => !scene.Evening.Asides.IsSpeaking, 15, "Nadia did not finish");
    }

    /// <summary>Turns her to a point, then tips the view down or up to it, by the look actions.</summary>
    private async Task LookAt(PrologueScene scene, Vector3 at)
    {
        await TurnTo(PlanOf(at));
        var started = _now();
        while (_now() - started < 5)
        {
            var to = at - scene.Player.Camera.GlobalPosition;
            var off = Mathf.Atan2(to.Y, new Vector2(to.X, to.Z).Length()) - scene.Player.Camera.GlobalRotation.X;
            Input.ActionRelease("look_up");
            Input.ActionRelease("look_down");
            if (Mathf.Abs(off) < 0.02f)
            {
                break;
            }

            Input.ActionPress(off > 0 ? "look_up" : "look_down", Mathf.Clamp(Mathf.Abs(off) * 2.5f, 0.15f, 1f));
            await Frame();
        }

        ReleaseAll();
    }

    /// <summary>
    /// The prologue loads only the hall, so there is no floor beyond its library arch or its hinged doors. The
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

        foreach (var (name, before) in Openings(scene))
        {
            if (!await PushInto(scene, map, name, before))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The library arch and the hinged doors of this floor, each with where she stands before it.</summary>
    private static IEnumerable<(string Name, Vector3 Before)> Openings(PrologueScene scene) =>
    [
        (PrologueScene.LibraryArchMarker, Marker(scene, "Entry_hall_from_library")),

        // The gallery's door is past the stair head, where the prologue ends. All of them are in east walls.
        .. scene.FindChildren("Swing_*", nameof(Node3D), recursive: true, owned: false).OfType<VillaDoor>().Select(d => $"Door_{d.Key}")
            .Where(name => Marker(scene, name).Y < 1f)
            .Select(name => (name, Marker(scene, name) + (Vector3.Left * 1.2f))),
    ];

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

    /// <summary>The ground she can walk on in the scene as it stands (<see cref="InputWalker.AddNavmesh"/>).</summary>
    private Task<Rid> AddNavmesh(Node scene) =>
        new InputWalker(this, () => (_player(), GetViewport().GetCamera3D()), "test-drive").AddNavmesh(scene, "TestDriveNavmesh");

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

    /// <summary>Counts how long each line of hers has been there to read.</summary>
    private void WatchCaptions()
    {
        if (GetTree().CurrentScene?.FindChild("Subtitles", recursive: true, owned: false) is not SubtitleLayer layer || !layer.IsVisibleInTree())
        {
            return;
        }

        foreach (var (line, alpha) in layer.Rows)
        {
            if (line.SpeakerId == NadiaAsides.SpeakerId && alpha > 0.5f)
            {
                _captioned[line] = _captioned.GetValueOrDefault(line) + GetProcessDeltaTime();
            }
        }
    }

    /// <summary>Whether a line of hers once stood in the captions for as long as it takes to be understood.</summary>
    private bool WasRead(string lineId) =>
        _captioned.Any(c => c.Key.LineId == lineId && c.Value >= PrologueDirector.HeardFraction * (c.Key.EndsAt - c.Key.StartedAt) - 0.3);

    /// <summary>Whether a line of Nadia's own stands in the captions, fully up.</summary>
    private bool NadiaCaptioned() =>
        GetTree().CurrentScene?.FindChild("Subtitles", recursive: true, owned: false) is SubtitleLayer layer
        && layer.Rows.Any(r => r.Line.SpeakerId == NadiaAsides.SpeakerId && r.Alpha > 0.9f);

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
            GD.Print($"[test-drive] no window, no capture: {name}");
            return;
        }

        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var image = GetViewport().GetTexture().GetImage();
        var path = $"{_shots}/prologue_{name}_{_locale}.png";
        var error = image.SavePng(path);
        GD.Print(error == Error.Ok ? $"[test-drive] saved {image.GetWidth()}x{image.GetHeight()} {path}" : $"[test-drive] capture failed: {error}");
    }
}
