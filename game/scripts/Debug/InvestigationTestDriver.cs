using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Save;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Prologue;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// TEST TOOL, not gameplay. Plays one whole case through the real investigation UI as a stand-in
/// player and exits 0 only if it got from the first prop through the closing steps and back to the menu.
/// <para>
/// Only <see cref="ScreenshotRunner"/> creates it, and only in a debug build started with
/// <c>--test-drive --shots=DIR --scene=res://scenes/investigation/investigation.tscn</c> and either
/// <c>--case=FILE</c> (played on the offline <see cref="DebugChatModel"/>) or <c>--tutorial</c> (the offline
/// Tutorial, which must never make or ask for a network model).
/// </para>
/// <para>
/// Real input events, through <see cref="KeyPresses"/>: E to pick up each prop and to talk, typing the
/// answer and Ctrl+Enter to submit it, Esc to put a panel down, Tab for the board, Enter to press the
/// focused button, the arrow keys to move focus, and Enter through the closing steps.
/// Not input: the investigator is stood in front of each prop and person (<c>PlaceAt</c>, the same call
/// the debug <c>--view=</c> uses) because walking the villa is the prologue drive's job, and the driver
/// never turns the camera except in that same placement. Everything else is read, not driven.
/// </para>
/// <para>
/// Before the puzzles it finds Nawal's earring in the office, the first scene evidence: E picks it up in the close-up,
/// a marked mouse drag, the arrow keys and the pad's stick each turn it, and Reveal (the key in Q's place, whatever
/// letter it types) held brings the thread behind its hook round; then the earring must be on the board under Other,
/// Nawal's question about it open, and the view back exactly where it was.
/// </para>
/// <para>
/// With <c>--walk-route</c> the props are walked to instead of stood at: from the start, the nearest prop by navmesh
/// path next, each reached by holding the move and look actions (<see cref="InputWalker"/>), as a gamepad would. A walk
/// that makes no headway for a few seconds fails the run naming the prop, so furniture moved across the way to a clue
/// is caught even though its puzzle still solves. Each solved prop's evidence must reach the board before the next walk.
/// Before that it walks into everyone who stands in the house (<see cref="PeopleCheck"/>).
/// </para>
/// <para>
/// With <c>--accuse=wrong</c> it names another suspect than the killer, and the closing steps go the other way.
/// </para>
/// <para>
/// With <c>--save-resume</c> it plays the save instead: two puzzles solved, the board looked at, Save and return to
/// menu from the pause card, then Campaign (Tutorial with <c>--tutorial</c>) and Continue; the resumed case must hold
/// the same evidence, pins, slot progress, room and overheard lines. With the disk refusing every write it must say
/// "Not saved" once and try again only every half minute. Then it damages the save (truncated, a newer version, and for
/// a case its case file gone) and checks the card's message for each, and that New case goes on.
/// </para>
/// <para>
/// With <c>--report</c> it plays a case with first answers that are not accepted, leaves and continues in the middle of
/// it, closes it, and checks that the report shows those answers and counts (<see cref="ReportOfPlay"/>).
/// </para>
/// <para>
/// With <c>--talk-check</c> it only checks conversations (<see cref="TalkCheck"/>), in every window shape: nobody may be
/// talked to from a view that loses their face, in any place round them, standing or walking, and the view must stay the
/// player's. Looking at them with the face out of view must show the prompt dimmed, with a key that does nothing. A Campaign case (<c>--case=</c>) gives the suspects the card to write on, an offline one the menu: check both.
/// The full drive makes the same sweep, in its own window, before it talks to each person.
/// </para>
/// <para>
/// The real mouse is kept out (<see cref="DriveMouseGuard"/>), and checked: a real-style mouse motion over the board's
/// Back button must leave the focus on Accuse, and with <c>--walk-route</c> one sent while walking must not turn the view.
/// </para>
/// Any failed wait ends the run with one <c>[test-drive] FAILED:</c> line and a non-zero exit.
/// </summary>
public partial class InvestigationTestDriver : Node
{
    private const double Patience = 25;
    private const double WatchdogSeconds = 15 * 60;

    /// <summary>Seconds with no headway before a <c>--walk-route</c> walk fails.</summary>
    private const double WalkStuckSeconds = 6;

    /// <summary>An offline case's accusation, by case and killer: each names pieces of that killer's own chain in that case.</summary>
    private static readonly Dictionary<string, Dictionary<string, Dictionary<string, string>>> Explanations = new(StringComparer.Ordinal)
    {
        ["game-development"] = new(StringComparer.Ordinal)
        {
            ["samir"] = new(StringComparer.Ordinal)
            {
                ["en_GB"] = "Samir owed the moneylender, and the thread of his green velvet on the cabinet hinge shows he lied when he claimed he never left the hall.",
                ["ar_EG"] = "سمير كان مديون للمرابي، وفتلة القطيفة الخضرا بتاعته على مفصّلة الدولاب بتقول إنه كدب لما ادعى إنه ماسابش الصالة.",
                ["fr"] = "Samir devait de l’argent à l’usurier, et le fil de son velours vert sur la charnière de la vitrine prouve qu’il a menti en disant n’avoir jamais quitté le hall.",
                ["es"] = "Samir debía dinero al prestamista, y el hilo de su terciopelo verde en la bisagra de la vitrina demuestra que mintió al decir que nunca salió del salón.",
                ["ru"] = "Самир задолжал ростовщику, а нитка его зелёного бархата на петле шкафчика доказывает, что он солгал, будто не покидал зала.",
                ["zh_CN"] = "萨米尔欠了钱，柜子合页上钩着他绿天鹅绒的丝线，说明他撒了谎，他离开过大厅。",
            },
            ["gamal"] = GamalTinAndSlate,
        },
        ["simple-machines"] = new(StringComparer.Ordinal)
        {
            ["samir"] = new(StringComparer.Ordinal)
            {
                ["en_GB"] = "Samir pawned his rings at a goldsmith in the Sagha and kept a twist of gilding salt, and the kitchen boy at the service lift saw him come down the servants' stair.",
                ["ar_EG"] = "سمير رهن خواتمه عند صايغ في الصاغة وخبّى ورقة ملح طلي الدهب، وصبي المطبخ اللي عند مصعد الخدمة شافه نازل من سلم الخدامين.",
                ["fr"] = "Samir a mis ses bagues en gage chez un orfèvre du Sagha et gardé un papier de sel à dorer, et le garçon de cuisine du monte-charge l’a vu descendre l’escalier de service.",
                ["es"] = "Samir empeñó sus anillos a un orfebre de la Sagha y guardó un papelillo de sal de dorar, y el pinche que estaba junto al montacargas lo vio bajar por la escalera de servicio.",
                ["ru"] = "Самир заложил кольца ювелиру в эс-Саге и припрятал кулёчек соли для золочения, а поварёнок у кухонного подъёмника видел, как он спускался по чёрной лестнице.",
                ["zh_CN"] = "萨米尔把戒指当给了萨加街的金匠，还藏了一小包镀金用的盐；升降机旁的厨房小厮看见他从仆人楼梯下来。",
            },
            ["gamal"] = GamalTinAndSlate,
        },
    };

    /// <summary>Gamal's chain holds the same tin and slate in both offline cases.</summary>
    private static Dictionary<string, string> GamalTinAndSlate => new(StringComparer.Ordinal)
    {
        ["en_GB"] = "Gamal took cyanide from the library tin whose register he keeps, and the footman's slate shows he went up for speech notes that never existed.",
        ["ar_EG"] = "جمال خد سيانيد من علبة المكتبة اللي هو ماسك دفترها، ولوح الفرّاش بيقول إنه طلع عشان ورق خطبة عمره ما كان موجود.",
        ["fr"] = "Gamal a pris du cyanure dans la boîte de la bibliothèque dont il tient le registre, et l’ardoise du valet montre qu’il est monté chercher un discours qui n’existait pas.",
        ["es"] = "Gamal sacó cianuro de la lata de la biblioteca, cuyo registro lleva él, y la pizarra del lacayo muestra que subió a buscar las notas de un discurso que nunca existió.",
        ["ru"] = "Гамаль взял цианид из библиотечной жестянки, журнал которой ведёт сам, а грифельная доска лакея показывает, что он поднялся за набросками речи, которой никогда не было.",
        ["zh_CN"] = "贾迈勒从藏书室的铁罐里取了氰化物，登记簿就归他管；男仆的石板上写着，他上楼去拿一份根本不存在的讲稿。",
    };

    private static readonly Dictionary<string, string> CaseExplanations = new(StringComparer.Ordinal)
    {
        ["en_GB"] = "The evidence on the board points to him: he had the means and the chance, and his story does not hold.",
        ["ar_EG"] = "الأدلة اللي على اللوحة بتشاور عليه: كان معاه الوسيلة والفرصة، وحكايته مش مظبوطة.",
        ["fr"] = "Les preuves du tableau mènent à lui : il avait le moyen et l’occasion, et son récit ne tient pas.",
        ["es"] = "Las pruebas del tablero lo señalan: tuvo el medio y la ocasión, y su relato no se sostiene.",
        ["ru"] = "Улики на доске указывают на него: у него были и средство, и возможность, а его рассказ не сходится.",
        ["zh_CN"] = "板上的证据都指向他：他有手段，也有机会，他的说法站不住脚。",
    };

    private static readonly Dictionary<string, string> Lines = new(StringComparer.Ordinal)
    {
        ["en_GB"] = "Where were you when the glasses were filled?",
        ["ar_EG"] = "كنت فين لما الكاسات اتملت؟",
        ["fr"] = "Où étiez-vous quand on a rempli les coupes ?",
        ["es"] = "¿Dónde estaba usted cuando llenaron las copas?",
        ["ru"] = "Где вы были, когда наполняли бокалы?",
        ["zh_CN"] = "斟酒的时候，您在哪里？",
    };

    /// <summary>Reasons that a judge calls sound: from the killer's own chain in an offline case, of any kind for the debug model.</summary>
    internal static string SoundReasons(string? offlineCase, string killer, string locale) =>
        (offlineCase is null ? CaseExplanations : Explanations[offlineCase][killer])[locale];

    private readonly string _shots;
    private readonly List<string> _heard = [];
    private InvestigationScene _scene = null!;
    private string _locale = "en_GB";

    /// <summary>The offline case this drive plays (its save file and accusation), or null for a Campaign case.</summary>
    private string? _offlineCase;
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
        // A solved puzzle stays up until the drive puts it down: a slow frame must not let it close by itself first.
        PuzzlePanel.DebugHoldSolved = true;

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
        _offlineCase = cases.Tutorial?.Info.Id;
        await WaitFor(() => InvestigationScene.Current is { Session: not null, Desk: not null } s && s.IsNodeReady(), 40, "the investigation did not open");
        _scene = InvestigationScene.Current!;
        var session = _scene.Session!;
        _locale = SettingsService.Instance.CurrentLocale.Code;
        var killer = cases.ActiveCase!.KillerId;
        session.PlayerHeard += m => _heard.Add(m.Command.SenderId);
        GD.Print($"[test-drive] {(tutorial ? "tutorial" : "case")} drive, locale {_locale}, killer {killer}{(UiTheme.ReducedMotion ? ", reduced motion" : string.Empty)}");
        Require(AgentModels.NetworkModelsCreated == 0 && (!tutorial || AgentModels.NetworkRequests == 0), "a network model was made before the drive began");

        if (OS.GetCmdlineUserArgs().Contains("--board-sample"))
        {
            await BoardSample();
            return;
        }

        if (OS.GetCmdlineUserArgs().Contains("--save-resume"))
        {
            await SaveResume(tutorial);
            return;
        }

        if (GlassesPart is { } part)
        {
            await CheckGlasses(part);
            return;
        }

        if (OS.GetCmdlineUserArgs().Contains("--report"))
        {
            await ReportOfPlay(killer);
            return;
        }

        await Seconds(2.0);
        if (OS.GetCmdlineUserArgs().Contains("--hand-resume"))
        {
            await HandResume(tutorial);
            return;
        }

        if (HandOnly)
        {
            await HandDrive(killer);
            return;
        }

        if (MachinesOnly)
        {
            await MachinesDrive(killer);
            return;
        }

        if (OS.GetCmdlineUserArgs().Contains("--lever-only"))
        {
            Require(_offlineCase == "simple-machines", "--lever-only needs --offline-case=simple-machines");
            await SolveSlot("slot1", first: true);
            // Repeat in the same process so each capture uses the actual localised paper and theme.
            const string repeat = "--lever-repeat=";
            foreach (var arg in OS.GetCmdlineUserArgs().Where(a => a.StartsWith(repeat, StringComparison.Ordinal)))
            {
                _locale = arg[repeat.Length..];
                SettingsService.Instance.Update(s => s.WithLocale(_locale));
                cases.StartTutorial(_offlineCase, killerId: killer);
                Require(GetTree().ReloadCurrentScene() == Error.Ok, "could not reopen the investigation");
                await WaitFor(() => InvestigationScene.Current is { Session: not null, Desk: not null } next
                    && next != _scene && next.IsNodeReady(), 40, "the next paper did not open");
                _scene = InvestigationScene.Current!;
                await Seconds(2);
                _shotNumber = 0;
                await SolveSlot("slot1", first: true);
            }

            Require(AgentModels.NetworkRequests == 0, "trying the lever made a network request");
            return;
        }

        await Shot("start");
        if (tutorial)
        {
            // The first coach card comes up by itself, takes no input, and fades: the drive goes on under it.
            await WaitFor(() => _scene.Coach?.Showing == OfflineCoach.Examine, 4, "the offline case did not coach Examine");
            await Seconds(0.5);
            await Shot("coach_examine");
        }

        if (OS.GetCmdlineUserArgs().Contains("--inspect-only"))
        {
            await InspectObjects();
            Require(AgentModels.NetworkRequests == 0, "inspecting the objects made a network request");
            return;
        }

        if (OS.GetCmdlineUserArgs().Contains("--talk-check"))
        {
            await CheckTalks();
            return;
        }

        await PauseAndResume();

        if (OS.GetCmdlineUserArgs().Contains("--walk-route"))
        {
            await WalkRoute();
        }
        else
        {
            await InspectEarring(tutorial, null);
            var first = true;
            foreach (var slotId in _scene.Props.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                await SolveSlot(slotId, first);
                if (first && tutorial)
                {
                    await AccuseTooEarly();
                }

                first = false;
            }
        }

        foreach (var npcId in _scene.Npcs.Keys.OrderByDescending(k => session.Agents.ContainsKey(k) || cases.Tutorial?.Template.Agents.Contains(k) == true).ThenBy(k => k, StringComparer.Ordinal))
        {
            await TalkTo(npcId);
        }

        if (tutorial)
        {
            var coached = _scene.Coach!.Offered.ToList();
            GD.Print($"[test-drive] coach cards shown: {string.Join(", ", coached)}");
            Require(
                new[] { OfflineCoach.Examine, OfflineCoach.Board, OfflineCoach.Questions, OfflineCoach.Accuse }.All(coached.Contains),
                $"the offline case coached only {string.Join(", ", coached)}");
        }

        if (OS.GetCmdlineUserArgs().Contains("--inspect-all"))
        {
            await InspectObjects();
        }

        var right = !OS.GetCmdlineUserArgs().Contains("--accuse=wrong");
        await Accuse(right ? killer : session.Suspects.First(id => id != killer), tutorial);
        await Close(right);

        // The offline Tutorial never made or asked for a network model; a debug case used the debug model.
        Require(AgentModels.NetworkModelsCreated == 0, $"{AgentModels.NetworkModelsCreated} HTTP model(s) were created");
        if (tutorial)
        {
            Require(AgentModels.NetworkRequests == 0, $"a network model was asked for {AgentModels.NetworkRequests} time(s) in the offline Tutorial");
        }

        GD.Print($"[test-drive] no HTTP model was created ({AgentModels.NetworkRequests} requests)");
    }

    /// <summary>
    /// <c>--walk-route</c>: walks to every prop by input, nearest by navmesh path first, solves it, and checks that its
    /// evidence reached the board; then opens the board to see all of it pinned.
    /// </summary>
    private async Task WalkRoute()
    {
        await PeopleStop();
        var session = _scene.Session!;
        var player = _scene.Player;
        var walker = new InputWalker(this, () => (player, player.Camera), "test-drive");
        var map = await walker.AddNavmesh(_scene, "WalkRouteNavmesh", tight: true);
        var left = _scene.Props.Keys.ToList();
        var first = true;
        var timings = new List<string>();
        while (left.Count > 0)
        {
            var here = player.GlobalPosition;
            var slotId = left.OrderBy(k => InputWalker.PathLength(map, here, _scene.Props[k].GlobalPosition)).ThenBy(k => k, StringComparer.Ordinal).First();
            left.Remove(slotId);
            var prop = _scene.Props[slotId];
            var what = $"the prop of {slotId} ({prop.Name})";
            var started = Time.GetTicksMsec();
            try
            {
                await walker.Approach(map, prop, what, failWhenStuck: true, stuckSeconds: WalkStuckSeconds, aimAt: InputWalker.ReachCentre(prop));
            }
            catch (WalkFailure failure)
            {
                await Shot($"{slotId}_walk_failed");
                throw new DriveFailure(failure.Message);
            }

            var walked = (Time.GetTicksMsec() - started) / 1000.0;
            var metres = here.DistanceTo(player.GlobalPosition);
            GD.Print($"[test-drive] walked to {what} in {walked:0.0}s ({metres:0.0} m as the crow flies)");
            await Shot($"{slotId}_reached");
            if (first && DisplayServer.GetName() != "headless") // no mouse there to look with
            {
                await RealMouseCannotLook();
            }

            await SolveSlot(slotId, first, stand: false);
            first = false;

            // Control comes back once the card is down (and any close-up has handed the view back).
            await WaitFor(() => !_scene.PanelOpen && player.InputEnabled, 10, $"control did not come back after {slotId}");
            var evidence = session.Evidence.Where(e => e.SlotId == slotId).Select(e => e.EvidenceId).ToList();
            Require(evidence.Count > 0, $"solving {what} found no evidence");
            var pinned = _scene.Board.Pins.Select(p => p.EvidenceId).ToHashSet(StringComparer.Ordinal);
            Require(evidence.All(pinned.Contains), $"the evidence of {what} ({string.Join(",", evidence)}) is not on the board");
            timings.Add($"{slotId} {prop.Name} {walked:0.0}s");
        }

        // Last, upstairs to the office doorway for the earring.
        await InspectEarring(CaseGenerationService.Instance.Tutorial is not null, (walker, map));

        await KeyPresses.Send(this, "tab");
        await WaitFor(() => _scene.Board.IsOpen, 5, "Tab did not open the evidence board");
        await Seconds(1.0);
        await Shot("board_walked");
        Require(_scene.Board.Pins.Count == session.Evidence.Count && session.Evidence.Count >= _scene.Props.Count, $"the board holds {_scene.Board.Pins.Count} pins for {session.Evidence.Count} evidence from {_scene.Props.Count} props");
        await KeyPresses.Send(this, "esc");
        await WaitFor(() => !_scene.PanelOpen, 5, "Esc did not put the board down");
        GD.Print($"[test-drive] walked the route: {string.Join("; ", timings)}");
    }

    /// <summary>
    /// Finds Nawal's earring by input: stood at (or walked to) in the office doorway, picked up with E, turned with a
    /// mouse drag, the keys and a stick, and its thread brought round with Reveal held. It must then be pinned under
    /// Other, open Nawal's question about it, and hand the view back unchanged with the earring lying as it lay.
    /// </summary>
    private async Task InspectEarring(bool tutorial, (InputWalker Walker, Rid Map)? walk)
    {
        var session = _scene.Session!;
        Require(_scene.Inspectables.TryGetValue("earring", out var earring), "the earring is not lying in the house");
        var question = !tutorial ? "q.nawal.t2" : _offlineCase == "game-development" ? "tut.q.nawal.found" : "sm.q.nawal.found";
        Require(session.MenuFor("nawal").All(q => q.Id != question), $"Nawal's question {question} is open before the earring is found");
        if (walk is { } route)
        {
            try
            {
                await route.Walker.Approach(route.Map, earring!, "the earring", failWhenStuck: true, stuckSeconds: WalkStuckSeconds, aimAt: InputWalker.ReachCentre(earring!));
            }
            catch (WalkFailure failure)
            {
                await Shot("earring_walk_failed");
                throw new DriveFailure(failure.Message);
            }
        }
        else
        {
            await Stand(earring!, "the earring");
        }

        await Seconds(0.6);
        await Shot("earring_prompt");
        var rest = earring!.Model.GlobalTransform;
        var eyes = _scene.Player.Camera;
        var before = eyes.GlobalTransform;
        var beforeFov = eyes.Fov;
        var beforeFeet = _scene.Player.GlobalPosition;
        await KeyPresses.Send(this, "e");
        var view = _scene.Inspection;
        await WaitFor(() => view.Started && _scene.CloseUp.Arrived, 5, "E did not pick up the earring");
        await Seconds(0.4);
        var camera = GetViewport().GetCamera3D();
        Require(camera == _scene.CloseUp.Camera, "the close-up did not take the view of the earring");
        if (!Headless)
        {
            var size = GetViewport().GetVisibleRect().Size;
            var (min, max) = Projected(camera, _scene.CloseUp.FramedPoints, "earring");
            Require(min.X >= 0 && max.X <= size.X && min.Y >= 0 && max.Y <= size.Y, "the earring can turn out of the frame");
            GD.Print($"[test-drive] earring framed: x {min.X / size.X:0.00}-{max.X / size.X:0.00}, y {min.Y / size.Y:0.00}-{max.Y / size.Y:0.00}, {camera.GlobalPosition.DistanceTo(earring.GlobalPosition):0.000} m away");
        }

        var tracker = view.Tracker ?? throw new DriveFailure("the earring has no detail to look for");
        Require(!tracker.Found && !tracker.OnTarget, $"the thread is already in view ({tracker.Error:0} degrees off)");
        await Shot("earring_before");

        // The mouse: a drag with the left button held turns it.
        var turned = tracker.Orientation;
        var middle = GetViewport().GetVisibleRect().Size / 2;
        Input.ParseInputEvent(DriveMouseGuard.Mark(new InputEventMouseMotion { Position = middle, GlobalPosition = middle, ButtonMask = MouseButtonMask.Left, Relative = new Vector2(90, 30), ScreenRelative = new Vector2(90, 30) }));
        await Frames(3);
        Require(tracker.Orientation != turned, "a mouse drag did not turn the earring");

        // The keys: the right arrow held turns it.
        turned = tracker.Orientation;
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.Right, PhysicalKeycode = Key.Right, Pressed = true });
        await Seconds(0.3);
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.Right, PhysicalKeycode = Key.Right, Pressed = false });
        await Frames(2);
        Require(tracker.Orientation != turned, "the arrow keys did not turn the earring");

        // A pad: the right stick turns it.
        turned = tracker.Orientation;
        Input.ParseInputEvent(new InputEventJoypadMotion { Axis = JoyAxis.RightY, AxisValue = -1f });
        await Seconds(0.3);
        Input.ParseInputEvent(new InputEventJoypadMotion { Axis = JoyAxis.RightY, AxisValue = 0f });
        await Frames(2);
        Require(tracker.Orientation != turned, "the pad's stick did not turn the earring");
        Require(_scene.Pause is null && !GetTree().Paused && view.IsOpen, "turning the earring did something else");
        await Seconds(0.3);
        await Shot("earring_turned");
        GD.Print($"[test-drive] the mouse, the keys and a stick each turned the earring; the thread is {tracker.Error:0} degrees off");

        // On a French keyboard (AZERTY) the key that turns it left, in A's place, types Q: it must not reveal as well.
        turned = tracker.Orientation;
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.Q, PhysicalKeycode = Key.A, Pressed = true });
        await Seconds(0.3);
        Require(tracker.Orientation != turned, "the key in A's place did not turn the earring");
        Require(!view.Revealing, "the key in A's place, which types Q on a French keyboard, revealed as well as turned");
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.Q, PhysicalKeycode = Key.A, Pressed = false });
        await Frames(2);

        // Reveal, held (the key in Q's place, which types A there): the thread comes round by itself, with no fine movement.
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.A, PhysicalKeycode = Key.Q, Pressed = true });
        await WaitFor(() => tracker.Found, 8, $"holding Reveal did not find the thread ({tracker.Error:0} degrees off)");
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.A, PhysicalKeycode = Key.Q, Pressed = false });
        await Seconds(0.35);
        await Shot("earring_found");
        var line = TranslationServer.Translate("case.inspect.earring.thread").ToString();
        Require(view.Line == line, $"the card reads \"{view.Line}\", not the thread's line");
        Require(view.Pinned && session.Evidence.Any(e => e.EvidenceId == "earring" && e.IsScene), "the earring was not pinned when its thread was found");
        Require(session.IsDetailFound("earring.thread"), "the thread was not remembered");
        Require(session.MenuFor("nawal").Any(q => q.Id == question), $"Nawal's question {question} did not open with the earring");
        await Seconds(1.4);
        await Shot("earring_line");

        await KeyPresses.Send(this, "esc");
        await WaitFor(() => !_scene.PanelOpen, 5, "Esc did not put the earring down");
        Require(_scene.Pause is null && !GetTree().Paused, "the Esc that put the earring down also put the pause card up");
        CheckViewBack("earring", before, beforeFov, beforeFeet);
        var lay = earring.Model.GlobalTransform;
        Require(lay.Origin.DistanceTo(rest.Origin) < 1e-4f && (lay.Basis.X - rest.Basis.X).Length() + (lay.Basis.Y - rest.Basis.Y).Length() + (lay.Basis.Z - rest.Basis.Z).Length() < 1e-4f, "the earring was not put back as it lay");

        // On the board, under Other: it points at Nawal, who is not a suspect.
        await KeyPresses.Send(this, "tab");
        await WaitFor(() => _scene.Board.IsOpen, 5, "Tab did not open the evidence board");
        await Seconds(1.0);
        await Shot("board_earring");
        Require(_scene.Board.Pins.Any(p => p.EvidenceId == "earring"), "the earring is not pinned on the board");
        Require(session.Board()[^1].Cards.Any(c => c.Entry.EvidenceId == "earring" && c.RoomId == "office"), "the earring is not under Other, found in the office");
        Require(_scene.Board.FindChild("Card_earring", recursive: true, owned: false) is not null, "the board shows no card for the earring");
        await KeyPresses.Send(this, "esc");
        await WaitFor(() => !_scene.PanelOpen, 5, "Esc did not put the board down");
        GD.Print($"[test-drive] the earring: found by turning it, pinned under Other, and {question} is open");
    }

    /// <summary>Exercise the actual reach ray, pick-up, reveal, put-down and re-examination of every item in this run.</summary>
    private async Task InspectObjects()
    {
        var session = _scene.Session!;
        var objects = _scene.Inspectables;
        Require(objects.Count == session.SceneEvidence.Count, $"only {objects.Count} of {session.SceneEvidence.Count} objects are present");
        var view = _scene.Inspection;
        foreach (var (id, prop) in objects)
        {
            var piece = prop.Definition.Evidence;
            if (session.Evidence.Any(entry => entry.EvidenceId == piece))
            {
                continue;
            }

            await Stand(prop, id);
            await Seconds(0.3);
            var rest = prop.Model.GlobalTransform;
            var closed = Interactable.Bounds(prop.Model);
            var animation = prop.Model.FindChildren("*", "AnimationPlayer", true, false).OfType<AnimationPlayer>()
                .FirstOrDefault(player => player.HasAnimation("unfold"));
            GD.Print($"[test-drive] {id} at {prop.GlobalPosition} from {_scene.Player.GlobalPosition}");
            await Shot(id + "_prompt");
            for (var pass = 0; pass < 2; pass++)
            {
                await KeyPresses.Send(this, "e");
                await WaitFor(() => view.Started, 5, $"could not pick up {id}");
                Require(view.Prop == prop, $"picked up {view.Prop?.Name} instead of {id}");
                if (pass == 0)
                {
                    await Seconds(0.25);
                    await Shot(id + "_start");
                    if (view.Tracker?.Action == Concessionaire.Core.Investigation.InspectionAction.Unfold)
                    {
                        Require(animation is not null, $"{id} has no unfolding animation");
                    }

                    Input.ParseInputEvent(new InputEventKey { Keycode = Key.Q, PhysicalKeycode = Key.Q, Pressed = true });
                    await WaitFor(() => view.Pinned, 10, $"revealing {id} did not pin it");
                    Input.ParseInputEvent(new InputEventKey { Keycode = Key.Q, PhysicalKeycode = Key.Q, Pressed = false });
                    await Seconds(0.35);
                    await Shot(id + "_found");
                    Require(view.RingAt is { } at && (Headless || GetViewport().GetVisibleRect().HasPoint(at)), $"{id} detail is off screen");
                }

                Require(view.Pinned && view.Tracker is { Found: true }, $"{id} was not remembered");
                Require(session.Evidence.Count(entry => entry.EvidenceId == piece) == 1, $"{id} did not make a single board entry");
                Require(prop.Definition.Details.All(detail => session.IsDetailFound(prop.Definition.DetailId(detail))), $"{id} lost its detail");
                await KeyPresses.Send(this, "esc");
                await WaitFor(() => !_scene.PanelOpen, 5, $"could not put down {id}");
                Require(prop.Model.GlobalTransform.IsEqualApprox(rest), $"{id} moved after inspection");
                Require(Interactable.Bounds(prop.Model).IsEqualApprox(closed), $"{id} stayed open after inspection");
                await WaitFor(() => _scene.Player.Focus == prop, 3, $"{id} could not be reached again from the same spot");
            }
        }

        await KeyPresses.Send(this, "tab");
        await WaitFor(() => _scene.Board.IsOpen, 5, "the board did not open after inspection");
        await Seconds(0.6);
        await Shot("board_objects");
        Require(_scene.Board.Pins.Count == session.Evidence.Count, "the board lost evidence");
        await KeyPresses.Send(this, "esc");
        await WaitFor(() => !_scene.PanelOpen, 5, "the evidence board did not close");
        GD.Print($"[test-drive] examined all {objects.Count} objects and put them back");
    }

    private async Task SolveSlot(string slotId, bool first, bool stand = true)
    {
        var session = _scene.Session!;
        var prop = _scene.Props[slotId];
        if (stand)
        {
            await Stand(prop, $"the prop of {slotId}");
        }
        if (first)
        {
            await Seconds(0.6);
            await Shot("prop_prompt");
        }

        var eyes = _scene.Player.Camera;
        var before = eyes.GlobalTransform;
        var beforeFov = eyes.Fov;
        var beforeFeet = _scene.Player.GlobalPosition;
        await KeyPresses.Send(this, "e");

        // The prop alone first, framed large; on the first, Enter brings the cards up early, else they come by themselves.
        await WaitFor(() => _scene.Presenting == slotId && _scene.CloseUp.Arrived, 5, $"E did not frame the prop of {slotId}");
        Require(_scene.PuzzlePanel.OpenSlot is null, $"{slotId}: the cards came up before the prop was shown alone");
        await Seconds(0.3);
        CheckPropAlone(slotId);
        await Shot($"{slotId}_prop");
        if (first)
        {
            await KeyPresses.Send(this, "enter");
            await WaitFor(() => _scene.PuzzlePanel.OpenSlot == slotId, 1, $"Enter did not bring up the cards of {slotId}");
        }

        await WaitFor(() => _scene.PuzzlePanel.OpenSlot == slotId, 5, $"the cards of {slotId} did not come up");
        await Seconds(0.8);
        Require(GetViewport().GuiGetFocusOwner() is TextEdit, $"{slotId}: the answer box does not have focus when the puzzle opens");
        Require(GetViewport().GetCamera3D() == _scene.CloseUp.Camera, $"{slotId}: the close-up let go of the view under the cards");
        await Shot($"{slotId}_open");
        if (_offlineCase == "simple-machines" && slotId == "slot1")
        {
            await TryLever();
        }

        if (first)
        {
            await LookAside(slotId);
        }

        if ((HandOnly || PlayHands) && session.CurrentHand(slotId) is { } hand)
        {
            await PlayHand(slotId, hand);
        }

        if (MachinesOnly)
        {
            await PlayTheMachine();
        }

        var answer = session.CurrentHand(slotId)?.TurnAnswer ?? session.CurrentPuzzle(slotId).ReferenceAnswer;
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
        CheckViewBack(slotId, before, beforeFov, beforeFeet);
        GD.Print($"[test-drive] solved {slotId}");
    }

    private async Task TryLever()
    {
        var camera = _scene.CloseUp.Camera.GlobalTransform;
        var feet = _scene.Player.GlobalPosition;
        var answer = (TextEdit)GetViewport().GuiGetFocusOwner();
        var attempts = _scene.Session!.Progress("slot1").Attempts;
        await KeyPresses.Send(this, "padx");
        var chart = _scene.PuzzlePanel.FindChild("Lever", owned: false) as Control
            ?? throw new DriveFailure("no lever on the first paper");
        var lever = chart.GetParent<LeverTryOut>();
        Require(chart.IsVisibleInTree() && lever.FirstControl.HasFocus(), "X did not give the lever focus");
        await KeyPresses.Send(this, "enter");
        await Shot("lever_middle");
        var rtl = _locale == "ar_EG";
        await KeyPresses.Send(this, rtl ? "right" : "left");
        Require(lever.Reading.LoadArm == 100, "arrow moved the block the wrong way");

        // Drag to the stop by the load, then take one step back towards the middle with the pad.
        var middle = chart.GetGlobalRect().GetCenter();
        var edge = middle + Vector2.Right * (rtl ? 1 : -1) * chart.Size.X * 0.45f;
        // Let just these synchronous GUI events hit the paper through the drive's hover shield.
        var shield = (Control)GetTree().Root.FindChild("MouseShield", owned: false);
        shield.MouseFilter = Control.MouseFilterEnum.Ignore;
        GetViewport().PushInput(DriveMouseGuard.Mark(new InputEventMouseButton { Position = middle, ButtonIndex = MouseButton.Left, Pressed = true }), true);
        GetViewport().PushInput(DriveMouseGuard.Mark(new InputEventMouseMotion { Position = edge, ButtonMask = MouseButtonMask.Left, Relative = edge - middle }), true);
        GetViewport().PushInput(DriveMouseGuard.Mark(new InputEventMouseButton { Position = edge, ButtonIndex = MouseButton.Left }), true);
        shield.MouseFilter = Control.MouseFilterEnum.Pass;
        await Frames(3);
        Require(lever.Reading.LoadArm == 10, "drag did not reach the load end");
        foreach (var button in new[] { rtl ? JoyButton.DpadLeft : JoyButton.DpadRight, JoyButton.A })
        {
            Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = true });
            Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = false });
            await Frames(3);
        }

        await Seconds(0.5);
        Require(lever.Reading is { LoadArm: 20, LoadTravel: 4, EffortTravel: -40 }
            && lever.FirstControl is CardButton { Text: "ui.lever.reset" }, "pad did not lift the load");
        var cards = (Control)_scene.PuzzlePanel.FindChild("Cards", owned: false);
        var key = (Label)cards.FindChild("TryOutKey", owned: false);
        Require(key.Text == "F2 / X" && key.TextDirection == Control.TextDirection.Ltr, "shortcut was localised");
        Require(GetViewport().GetVisibleRect().Encloses(cards.GetGlobalRect()), $"cards overflow in {_locale}");
        GD.Print($"[test-drive] {_locale}: cards {cards.Size}, lever {chart.Size}");
        await Shot("lever_lift");
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.F2, Pressed = true });
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.F2, Pressed = false });
        await Frames(3);
        Require(answer.HasFocus() && !chart.IsVisibleInTree(), "F2 did not return to the answer");
        var progress = _scene.Session.Progress("slot1");
        Require(!progress.Solved && progress.Attempts == attempts, "trying the lever submitted an answer");
        Require(_scene.CloseUp.Camera.GlobalTransform == camera && _scene.Player.GlobalPosition == feet, "lever moved the view or player");
    }

    /// <summary>
    /// The close-up has the view and the prop alone: every point of its meshes lands inside the screen, a margin in
    /// from each edge, and it fills a good share of it; the corners of its meshes' (looser) bounds stay on the screen.
    /// </summary>
    private void CheckPropAlone(string slotId)
    {
        var camera = GetViewport().GetCamera3D();
        var closeUp = _scene.CloseUp;
        Require(camera == closeUp.Camera, $"{slotId}: the close-up did not take the view");
        var size = GetViewport().GetVisibleRect().Size;
        var (min, max) = Projected(camera, closeUp.FramedPoints, slotId);
        var (cornerMin, cornerMax) = Projected(camera, closeUp.FramedCorners, slotId);

        // Framed with a tenth clear on each side; a little slack for rounding, but none for a crop.
        const float edge = 0.08f;
        var share = Mathf.Max((max.X - min.X) / size.X, (max.Y - min.Y) / size.Y);
        var centre = closeUp.FramedPoints.Aggregate(Vector3.Zero, (a, c) => a + c) / closeUp.FramedPoints.Count;
        GD.Print($"[test-drive] {slotId} prop alone: x {min.X / size.X:0.000}-{max.X / size.X:0.000}, y {min.Y / size.Y:0.000}-{max.Y / size.Y:0.000}, "
            + $"fills {share:0.00}, camera {camera.GlobalPosition.DistanceTo(centre):0.00} m away, "
            + $"{-Mathf.RadToDeg(Mathf.Asin(-camera.GlobalBasis.Z.Y)):0} degrees down, fov {camera.Fov:0}, {closeUp.HiddenCount} hidden, corners x {cornerMin.X / size.X:0.000}-{cornerMax.X / size.X:0.000}, y {cornerMin.Y / size.Y:0.000}-{cornerMax.Y / size.Y:0.000}");
        if (Headless)
        {
            // The framing is checked where it is drawn: a headless run only logs it.
            return;
        }

        Require(
            min.X >= size.X * edge && max.X <= size.X * (1 - edge) && min.Y >= size.Y * edge && max.Y <= size.Y * (1 - edge),
            $"{slotId}: the prop reaches past the screen's margin");
        Require(
            cornerMin.X >= 0 && cornerMax.X <= size.X && cornerMin.Y >= 0 && cornerMax.Y <= size.Y,
            $"{slotId}: the corners of the prop's bounds fall off the screen");
        Require(share >= 0.55f, $"{slotId}: the prop fills only {share:0.00} of the screen");
        Require(_scene.Props[slotId].GetNodeOrNull<Light3D>("Key") is not { Visible: true }, $"{slotId}: the prop's own key light is still on in the close-up");
    }

    /// <summary>The screen rectangle <paramref name="points"/> land in through <paramref name="camera"/>; none may be behind it.</summary>
    private (Vector2 Min, Vector2 Max) Projected(Camera3D camera, IReadOnlyList<Vector3> points, string slotId)
    {
        var min = new Vector2(float.MaxValue, float.MaxValue);
        var max = new Vector2(float.MinValue, float.MinValue);
        foreach (var point in points)
        {
            Require(!camera.IsPositionBehind(point), $"{slotId}: part of the prop is behind the close-up camera");
            var at = camera.UnprojectPosition(point);
            min = min.Min(at);
            max = max.Max(at);
        }

        return (min, max);
    }

    /// <summary>Tab puts the cards aside to look at the prop, and back, with the answer box's focus kept and no board.</summary>
    private async Task LookAside(string slotId)
    {
        var panel = _scene.PuzzlePanel;
        await KeyPresses.Send(this, "tab");
        await WaitFor(() => panel.Peeking, 2, $"Tab did not put the cards of {slotId} aside");
        Require(!_scene.Board.IsOpen && panel.OpenSlot == slotId, $"{slotId}: Tab under the puzzle did something else");
        Require(GetViewport().GuiGetFocusOwner() is null, $"{slotId}: something still has focus with the cards aside");
        await Seconds(0.6);
        await Shot($"{slotId}_look");
        await KeyPresses.Send(this, "tab");
        await WaitFor(() => !panel.Peeking, 2, $"Tab did not bring the cards of {slotId} back");
        await Seconds(0.4);
        Require(GetViewport().GuiGetFocusOwner() is TextEdit, $"{slotId}: the answer box did not get its focus back");
        GD.Print($"[test-drive] {slotId}: Tab put the cards aside and back");
    }

    /// <summary>Putting the puzzle down handed the view back to the investigator's eyes, exactly as they were.</summary>
    private void CheckViewBack(string slotId, Transform3D before, float beforeFov, Vector3 beforeFeet)
    {
        var eyes = _scene.Player.Camera;
        Require(GetViewport().GetCamera3D() == eyes, $"{slotId}: the view was not handed back to the investigator");
        var after = eyes.GlobalTransform;

        // A stand-in placement can leave the body above the floor, and it settles under gravity while the puzzle is
        // up: that moves the eyes with it, which is not the close-up's doing. Compare the view as from where it stood.
        var settled = _scene.Player.GlobalPosition - beforeFeet;
        if (settled.Length() > 1e-4f)
        {
            GD.Print($"[test-drive] {slotId}: the investigator settled by {settled} under the puzzle (stand-in placement), so the view is compared from the feet");
            before = before.Translated(settled);
        }

        var moved = after.Origin.DistanceTo(before.Origin);
        var turned = (after.Basis.X - before.Basis.X).Length() + (after.Basis.Y - before.Basis.Y).Length() + (after.Basis.Z - before.Basis.Z).Length();
        GD.Print($"[test-drive] {slotId} view back: moved {moved:0.000000} m ({before.Origin} -> {after.Origin}), turned {turned:0.000000}, fov {beforeFov:0.##} -> {eyes.Fov:0.##}");
        Require(moved < 1e-4f && turned < 1e-4f && Mathf.IsEqualApprox(beforeFov, eyes.Fov), $"{slotId}: the view came back changed");
        var handOver = _scene.CloseUp.Camera.GlobalTransform;
        Require(handOver.Origin.DistanceTo(after.Origin) < 1e-4f, $"{slotId}: the close-up did not ease all the way back before handing over");
    }

    /// <summary>
    /// An offline case with one puzzle solved: Accuse on the board says it is too early, in crimson under the title,
    /// and opens nothing; the accusation is not used up.
    /// </summary>
    private async Task AccuseTooEarly()
    {
        var board = _scene.Board;
        Require(!_scene.Session!.CanAccuse, "one puzzle was already enough to accuse");
        await KeyPresses.Send(this, "tab");
        await WaitFor(() => board.IsOpen, 5, "Tab did not open the evidence board");
        await Seconds(0.8);
        Require(GetViewport().GuiGetFocusOwner()?.Name == "ui_board_accuse", $"the board's Accuse button does not have focus (focus: {GetViewport().GuiGetFocusOwner()?.Name})");
        await KeyPresses.Send(this, "enter");
        var early = TranslationServer.Translate("ui.board.accuse_early").ToString();
        await WaitFor(() => board.Note == early, 3, "Accuse too early did not say so on the board");
        Require(!_scene.AccusationPanel.IsOpen && board.IsOpen && !_scene.Session.AccusationMade, "Accuse too early opened the accusation");
        await Seconds(0.4);
        await Shot("accuse_too_early");
        await KeyPresses.Send(this, "esc");
        await WaitFor(() => !_scene.PanelOpen, 5, "Esc did not put the board down");
        GD.Print("[test-drive] Accuse too early said so and used nothing up");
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
        Require(MouseCaptured, "the mouse was not taken back after the pause card");

        await KeyPresses.Send(this, "esc");
        await WaitFor(() => _scene.Pause is not null, 5, "Esc did not put the pause card up again");
        await Seconds(0.5);
        await KeyPresses.Send(this, "enter");
        await WaitFor(() => _scene.Pause is null && !GetTree().Paused, 5, "Enter on Resume did not put the pause card down");
        GD.Print("[test-drive] the pause card went up and down");
    }

    /// <summary>
    /// Two puzzles, a look at the board, then Save and return to menu and Continue: everything must come back as it was.
    /// </summary>
    private async Task SaveResume(bool tutorial)
    {
        var saves = SaveService.Instance;
        var mode = tutorial ? SaveMode.Tutorial : SaveMode.Campaign;
        var session = _scene.Session!;
        await Seconds(2.0);
        Require(saves.LastReason == "start" && System.IO.File.Exists(saves.FilePath(mode, _offlineCase)), "the case was not saved when it opened");

        // This drive starts after the prologue, so the first line of each table is remembered here, as the prologue would.
        var prologue = PrologueScene.LoadContent(PrologueScene.ContentPath);
        foreach (var group in prologue.Groups)
        {
            var beat = group.Beats[0];
            PrologueScene.Remember(prologue, new BeatHeardEvent(group.Id, beat, 1, 1));
        }

        var overheard = CaseGenerationService.Instance.PrologueBeats.ToList();
        Require(overheard.Count == prologue.Groups.Count, $"{overheard.Count} lines were remembered from {prologue.Groups.Count} tables");

        var slots = _scene.Props.Keys.OrderBy(k => k, StringComparer.Ordinal).Take(2).ToList();
        var first = true;
        foreach (var slotId in slots)
        {
            await SolveSlot(slotId, first);
            first = false;
        }

        await KeyPresses.Send(this, "tab");
        await WaitFor(() => _scene.Board.IsOpen, 5, "Tab did not open the evidence board");
        await Seconds(1.0);
        await Shot("board_pinned");
        await KeyPresses.Send(this, "esc");
        await WaitFor(() => !_scene.PanelOpen, 5, "Esc did not put the board down");
        await WaitFor(() => _scene.SavedTag is not null, 3, "putting the board down did not show the Saved tag");
        Require(saves.LastReason == "board", $"putting the board down saved for '{saves.LastReason}'");
        await Seconds(0.3);
        await Shot("saved_tag");
        await WaitFor(() => _scene.SavedTag is null, 3, "the Saved tag stayed up past a second and a half");

        var evidence = session.Evidence.Select(e => e.EvidenceId).ToList();
        var pins = _scene.Board.Pins.ToList();
        var progress = _scene.Props.Keys.ToDictionary(k => k, k => Describe(session, k), StringComparer.Ordinal);
        var feet = _scene.Player.GlobalPosition;
        var room = _scene.Rooms.Locate(feet);
        Require(evidence.Count == 2 && pins.Count == 2, $"two puzzles gave {evidence.Count} evidence and {pins.Count} pins");
        Require(room.Length > 0, "the investigator is in no room");
        GD.Print($"[test-drive] before saving: evidence {string.Join(",", evidence)}, pins {string.Join(",", pins)}, room {room}");

        // The pause card: Options opens the menu's options beside it, and Esc puts them away.
        await KeyPresses.Send(this, "esc");
        await WaitFor(() => _scene.Pause is not null && GetTree().Paused, 5, "Esc did not put the pause card up");
        await Seconds(0.8);
        await Shot("pause");
        var pause = _scene.Pause!;
        Require(pause.MenuButton.Name == "SaveQuitButton", "the investigation's pause card does not offer Save and return to menu");
        await FocusUntil(() => FocusName() == "OptionsButton", "focus did not reach Options", "down");
        await KeyPresses.Send(this, "enter");
        await WaitFor(() => pause.OptionsOpen && pause.Options.Visible, 5, "Options did not open the options panel");
        await Seconds(0.6);
        await Shot("pause_options");
        await ReducedMotionOption();
        await KeyPresses.Send(this, "esc");
        await WaitFor(() => !pause.OptionsOpen && _scene.Pause is not null, 5, "Esc did not put the options away (or it closed the pause card)");
        await Seconds(0.3);
        Require(FocusName() == "OptionsButton", $"focus did not come back to Options (focus: {FocusName()})");

        await FocusUntil(() => FocusName() == "SaveQuitButton", "focus did not reach Save and return to menu", "down");
        await KeyPresses.Send(this, "enter");
        await WaitFor(() => MainMenu.Current is not null, 20, "Save and return did not reach the menu");
        Require(saves.LastReason == "menu", $"Save and return saved for '{saves.LastReason}'");
        Require(saves.Peek(mode, _offlineCase) is { SlotsSolved: 2, SlotCount: 6 }, "the save does not hold two of six puzzles solved");
        await Seconds(2.5);

        await OpenChoice(tutorial);
        var choice = MainMenu.Current!.Choice;
        Require(choice.ContinueButton is not null && choice.Message is null, $"the card offers no Continue (message {choice.Message})");
        Require(FocusName() == "ContinueButton", $"Continue does not have focus on the card (focus: {FocusName()})");
        await Shot("continue_card");
        await KeyPresses.Send(this, "enter");
        await WaitFor(() => InvestigationScene.Current is { Session: not null, Desk: not null } s && s != _scene && s.IsNodeReady(), 30, "Continue did not open the investigation");
        await WaitFor(() => !SceneFader.Instance.IsBusy, 60, "the investigation did not come on the screen");
        _scene = InvestigationScene.Current!;
        session = _scene.Session!;
        Require(_scene.ResumedFrom is not null, "the investigation did not resume the save");
        await Seconds(1.5);

        Require(session.Evidence.Select(e => e.EvidenceId).SequenceEqual(evidence), $"evidence came back as {string.Join(",", session.Evidence.Select(e => e.EvidenceId))}");
        Require(_scene.Board.Pins.SequenceEqual(pins), $"pins came back as {string.Join(",", _scene.Board.Pins)}");
        foreach (var (slotId, before) in progress)
        {
            var after = Describe(session, slotId);
            Require(after == before, $"{slotId} came back as {after}, not {before}");
        }

        var back = CaseGenerationService.Instance.PrologueBeats;
        Require(back.SequenceEqual(overheard), $"{back.Count} of {overheard.Count} overheard lines came back");
        var now = _scene.Player.GlobalPosition;
        Require(now.DistanceTo(feet) < 0.05f, $"the investigator came back at {now}, not {feet}");
        Require(_scene.Rooms.Locate(now) == room, $"the investigator came back in {_scene.Rooms.Locate(now)}, not {room}");
        Require(!_scene.PanelOpen && _scene.Pause is null && !GetTree().Paused, "a panel or the pause card is up after Continue");
        Require(MouseCaptured && _scene.Player.InputEnabled, "the investigator cannot walk after Continue");
        await Shot("resumed");
        GD.Print($"[test-drive] resumed: evidence, pins, slot progress, {back.Count} overheard lines and room ({room}) all came back");

        await ResumeWhereSomeoneStands(mode);
        await AutosaveFails();
        await SaveFails();
        await DamagedSaves(tutorial, mode);
        Require(AgentModels.NetworkModelsCreated == 0, $"{AgentModels.NetworkModelsCreated} HTTP model(s) were created");
    }

    /// <summary>Reduced motion, by input: on at the row's far end, and off again with Restore defaults.</summary>
    private async Task ReducedMotionOption()
    {
        var was = UiTheme.ReducedMotion;
        await FocusUntil(() => FocusName() == "ui_options_reduced_motion", "focus did not reach Reduced motion", "down", "down", "down");
        await KeyPresses.Send(this, _locale == "ar_EG" ? "left" : "right");
        Require(UiTheme.ReducedMotion && SettingsService.Instance.Current.ReducedMotion, "turning Reduced motion on did nothing");
        await Seconds(0.3);
        await Shot("options_reduced_motion");
        await FocusUntil(() => FocusName() == "ui_options_reset", "focus did not reach Restore defaults", "down", "down");
        await KeyPresses.Send(this, "enter");
        Require(!UiTheme.ReducedMotion && !SettingsService.Instance.Current.ReducedMotion, "Restore defaults left Reduced motion on");
        SettingsService.Instance.Update(s => s.WithReducedMotion(was));
        GD.Print("[test-drive] Reduced motion went on, and off with Restore defaults");
    }

    /// <summary>
    /// The disk refuses every write: "Not saved" shows once, the game tries again every half minute rather than every
    /// frame, and once the disk takes a save again it says "Saved".
    /// </summary>
    private async Task AutosaveFails()
    {
        var saves = SaveService.Instance;
        var refused = SaveService.DebugRefusedWrites;
        var told = 0;
        void Told(string reason) => told++;
        saves.NotSaved += Told;
        SaveService.DebugFailWrites = true;
        var speed = Engine.TimeScale;
        try
        {
            await KeyPresses.Send(this, "tab");
            await WaitFor(() => _scene.Board.IsOpen, 5, "Tab did not open the evidence board");
            await KeyPresses.Send(this, "esc");
            await WaitFor(() => _scene.SavedTag?.Name == "NotSavedTag", 3, "a save that failed did not show the Not saved tag");
            await Seconds(0.5);
            await Shot("not_saved_tag");
            await WaitFor(() => _scene.SavedTag is null, 5, "the Not saved tag stayed up");

            // Two more tries fall due while the disk still refuses; run them quickly.
            Engine.TimeScale = 10;
            await Seconds(2.5 * AutosaveTimer.RetrySeconds);
            var tries = SaveService.DebugRefusedWrites - refused;
            Require(tries == 3, $"the save was tried {tries} times in 80 seconds, not 3");
            Require(told == 1 && _scene.SavedTag is null, $"Not saved was said {told} times for one run of failures");
            SaveService.DebugFailWrites = false;
            await WaitFor(() => saves.LastReason == "timer", AutosaveTimer.RetrySeconds + 5, "the save was not tried again once the disk took it");
            Require(_scene.SavedTag?.Name == "SavedTag", "the save that worked again did not show the Saved tag");
        }
        finally
        {
            Engine.TimeScale = speed;
            SaveService.DebugFailWrites = false;
            saves.NotSaved -= Told;
        }

        GD.Print("[test-drive] with the disk refusing, Not saved was said once and 3 saves were tried in 80 seconds; then it saved");
    }

    /// <summary>A save that cannot be written: the pause card stays up and says so, and the case goes on.</summary>
    private async Task SaveFails()
    {
        await KeyPresses.Send(this, "esc");
        await WaitFor(() => _scene.Pause is not null, 5, "Esc did not put the pause card up");
        await Seconds(0.5);
        var pause = _scene.Pause!;
        SaveService.DebugFailWrites = true;
        try
        {
            await FocusUntil(() => FocusName() == "SaveQuitButton", "focus did not reach Save and return to menu", "down");
            await KeyPresses.Send(this, "enter");
            await WaitFor(() => pause.ShowsSaveFailure, 5, "a failed save did not say so on the pause card");
            await Seconds(0.8);
            Require(InvestigationScene.Current == _scene && _scene.Pause == pause && GetTree().Paused, "a failed save left the case");
            Require(CaseGenerationService.Instance.ActiveCase is not null, "a failed save cancelled the case");
            Require(FocusName() == "SaveQuitButton", $"focus is not on Save and return after the failure (focus: {FocusName()})");
            await Shot("save_failed");
        }
        finally
        {
            SaveService.DebugFailWrites = false;
        }

        await KeyPresses.Send(this, "esc");
        await WaitFor(() => _scene.Pause is null && !GetTree().Paused, 5, "Esc did not resume after a failed save");
        Require(_scene.Session is { AccusationMade: false }, "the case is gone after a failed save");
        GD.Print("[test-drive] a failed save kept the case and said so");
    }

    /// <summary>The save damaged three ways: each card says why, and New case goes on after its warning.</summary>
    private async Task DamagedSaves(bool tutorial, SaveMode mode)
    {
        var saves = SaveService.Instance;
        await KeyPresses.Send(this, "esc");
        await WaitFor(() => _scene.Pause is not null, 5, "Esc did not put the pause card up");
        await Seconds(0.5);
        await FocusUntil(() => FocusName() == "SaveQuitButton", "focus did not reach Save and return to menu", "down");
        await KeyPresses.Send(this, "enter");
        await WaitFor(() => MainMenu.Current is not null, 20, "Save and return did not reach the menu");
        await Seconds(2.5);

        if (!tutorial)
        {
            // Continue with a model that does not answer: the card says so, naming Continue, and stays.
            CampaignGate.DebugUnreachable = true;
            try
            {
                await OpenChoice(tutorial);
                var card = MainMenu.Current!.Choice;
                await KeyPresses.Send(this, "enter");
                await WaitFor(() => card.Status == "ui.campaign.model_unreachable", 5, "Continue did not say the model is unreachable");
                await Seconds(0.6);
                Require(MainMenu.Current is not null && MainMenu.Current.ChoiceOpen, "an unreachable model left the card");
                await Shot("continue_unreachable");
            }
            finally
            {
                CampaignGate.DebugUnreachable = false;
            }

            await KeyPresses.Send(this, "esc");
            await WaitFor(() => !MainMenu.Current!.ChoiceOpen, 3, "Esc did not put the card away");
            await Seconds(0.4);
        }

        var path = saves.FilePath(mode, _offlineCase);
        var good = System.IO.File.ReadAllText(path);
        System.IO.File.Delete(path + ".bak");

        // Truncated, with no backup to fall back to.
        System.IO.File.WriteAllText(path, good[..(good.Length / 2)]);
        await ExpectMessage(tutorial, "ui.save.corrupt", "save_corrupt");

        // A version from a newer game, its checksum left alone: too new, not damaged.
        var node = System.Text.Json.Nodes.JsonNode.Parse(good)!.AsObject();
        node["version"] = 99;
        node["payload"]!["version"] = 99;
        System.IO.File.WriteAllText(path, node.ToJsonString());
        await ExpectMessage(tutorial, "ui.save.too_new", "save_too_new");

        if (!tutorial)
        {
            // A generated case whose file is gone.
            System.IO.File.WriteAllText(path, good);
            var caseFile = ProjectSettings.GlobalizePath(CaseGenerationService.CaseDirectory + "debug-case.json");
            var caseText = System.IO.File.ReadAllText(caseFile);
            System.IO.File.Delete(caseFile);
            await ExpectMessage(tutorial, "ui.save.case_missing", "save_case_missing");
            System.IO.File.WriteAllText(caseFile, caseText);
        }

        // New case, from the damaged save's card, on to the prologue. The Campaign warns first; the Tutorial's list of
        // cases does, after the prologue.
        System.IO.File.WriteAllText(path, good[..(good.Length / 2)]);
        await OpenChoice(tutorial);
        var choice = MainMenu.Current!.Choice;
        Require(FocusName() == "NewCaseButton", $"New case does not have focus on a damaged save's card (focus: {FocusName()})");
        if (!tutorial)
        {
            await KeyPresses.Send(this, "enter");
            await WaitFor(() => choice.Status == "ui.campaign.replace_warning", 3, "New case did not warn that it replaces the save");
            await Seconds(0.5);
            await Shot("new_case_warning");
        }

        await KeyPresses.Send(this, "enter");
        await WaitFor(() => GetTree().CurrentScene?.SceneFilePath == MainMenu.PrologueScene, 40, "New case did not start the prologue");
        Require(CaseGenerationService.Instance.Mode == mode, $"the prologue belongs to a {CaseGenerationService.Instance.Mode} run");
        await WaitFor(() => PrologueScene.Current?.Film is { Playing: true, At: > 1.5 }, 40, "a new case did not open with the film");
        await Shot("new_case_film");
        await KeyPresses.Send(this, "esc");
        await WaitFor(() => PrologueScene.Current is { Player.InputEnabled: true }, 3, "Esc did not leave the opening film");
        GD.Print("[test-drive] a new case opened with the film, and Esc left it");
        await Seconds(1.5);
        await Shot("new_case");
        saves.Delete(mode, _offlineCase);
        GD.Print("[test-drive] damaged saves: each card said why, and New case went on");
    }

    private async Task ExpectMessage(bool tutorial, string key, string shot)
    {
        await OpenChoice(tutorial);
        var choice = MainMenu.Current!.Choice;
        Require(choice.Message == key && choice.ContinueButton is null, $"the card says {choice.Message ?? "nothing"}, not {key}");
        await Shot(shot);
        await KeyPresses.Send(this, "esc");
        await WaitFor(() => !MainMenu.Current!.ChoiceOpen, 3, "Esc did not put the card away");
        if (tutorial)
        {
            // An offline case's card goes back to the list of cases; Esc again puts that away.
            await WaitFor(() => MainMenu.Current!.PickerOpen, 3, "Esc on an offline case's card did not go back to the list of cases");
            await Seconds(0.4);
            await KeyPresses.Send(this, "esc");
            await WaitFor(() => !MainMenu.Current!.PickerOpen, 3, "Esc did not put the list of cases away");
        }

        await Seconds(0.4);
    }

    /// <summary>
    /// Campaign (or Tutorial) on the menu, by input: focus to it, then Enter. Tutorial opens the list of saved cases,
    /// with the first case focused; Down moves to the case this drive plays, and Enter chooses it.
    /// </summary>
    private async Task OpenChoice(bool tutorial)
    {
        var menu = MainMenu.Current ?? throw new DriveFailure("not at the menu");
        var want = tutorial ? "ui_menu_tutorial" : "ui_menu_campaign";
        await WaitFor(() => !SceneFader.Instance.IsBusy, 30, "the menu stayed behind its loading card");
        await FocusUntil(() => FocusName() == want, $"focus did not reach {want}", "up", "down");
        await KeyPresses.Send(this, "enter");
        if (tutorial)
        {
            await WaitFor(() => menu.PickerOpen, 5, "Tutorial did not open the list of saved cases");
            await Seconds(0.8);
            var picker = menu.Picker;
            var playing = _offlineCase ?? Concessionaire.Core.Tutorial.OfflineCaseIndex.DefaultId;
            var at = picker.CaseIds.IndexOf(playing);
            Require(at >= 0, $"the list of cases ({string.Join(",", picker.CaseIds)}) does not hold {playing}");
            Require(GetViewport().GuiGetFocusOwner() == picker.CaseButtons[0], $"the first case does not have focus on the list (focus: {FocusName()})");
            await FocusUntil(() => GetViewport().GuiGetFocusOwner() == picker.CaseButtons[at], $"focus did not reach the {playing} case", "down");
            GD.Print($"[test-drive] the list of cases holds {string.Join(", ", picker.CaseIds)}; choosing {playing}");
            await Shot("picker");
            await KeyPresses.Send(this, "enter");
        }

        await WaitFor(() => menu.ChoiceOpen, 5, "the menu entry did not open the Continue / New case card");
        await Seconds(0.8);
    }

    private static string Describe(Concessionaire.Core.Investigation.InvestigationSession session, string slotId)
    {
        var p = session.Progress(slotId);
        return $"{p.Version}/hint {p.HintLevel}/{(p.Solved ? "solved" : "open")}/{p.Attempts} tries";
    }

    /// <summary>
    /// <c>--talk-check</c>: in each window shape, looks over everyone from all round, then talks to each as a player might
    /// who has been looking at the middle of them, and to one while walking past. Every fault is found before it fails.
    /// </summary>
    private async Task CheckTalks()
    {
        var check = new TalkCheck(this, _scene);
        var faults = new List<string>();
        foreach (var window in TalkCheck.Windows)
        {
            await check.Resize(window);
            var shape = $"{window.X}x{window.Y}";
            GD.Print($"[talk-check] {shape}: the view is {GetViewport().GetVisibleRect().Size}");
            foreach (var npcId in _scene.Npcs.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                var found = await check.Sweep(npcId);
                GD.Print($"[talk-check] {shape} {npcId}: {found.Offered} of {found.Views} views from {found.Spots} places offer Talk, {found.Lost} of them without the face");
                faults.AddRange(found.Faults.Select(f => $"{shape} {f}"));
                if (await TalkFromMiddle(check, npcId, shape) is { } standing)
                {
                    faults.Add($"{shape} {npcId}, standing: {standing}");
                }

                if (window == TalkCheck.Windows[0] && await PromptBeforeTheFace(check, npcId, pad: npcId == "samir") is { } prompt)
                {
                    faults.Add($"{shape} {npcId}, the prompt: {prompt}");
                }
            }

            if (await TalkWalkingPast(check, "samir", shape) is { } walking)
            {
                faults.Add($"{shape} samir, walking past: {walking}");
            }
        }

        foreach (var fault in faults)
        {
            GD.Print($"[talk-check] FAULT {fault}");
        }

        Require(faults.Count == 0, $"{faults.Count} fault(s) in how conversations show the face, the first: {faults.FirstOrDefault()}");
    }

    /// <summary>
    /// Stands an arm's length in front of someone looking at the middle of them, raises the view until Talk is offered, and
    /// presses E. Returns what is wrong with the view of the conversation, or null.
    /// </summary>
    private async Task<string?> TalkFromMiddle(TalkCheck check, string npcId, string shape)
    {
        var npc = _scene.Npcs[npcId];
        var player = _scene.Player;
        var feet = await InFrontOf(check, npc);
        var middle = InputWalker.ReachCentre(npc);
        var raised = 0f;
        do
        {
            TalkCheck.Aim(player, feet, middle + (Vector3.Up * raised));
            await PhysicsFrames(2);
            raised += 0.05f;
        }
        while (!ReferenceEquals(player.Focus, npc) && raised < 1.2f);
        if (!ReferenceEquals(player.Focus, npc))
        {
            return "Talk is never offered";
        }

        GD.Print($"[talk-check] {shape} {npcId}: Talk is offered looking {raised - 0.05f:0.00} m above the middle of them");
        var eyes = player.Camera;
        var (yaw, pitch, fov) = (player.Yaw, player.Pitch, eyes.Fov);
        await KeyPresses.Send(this, "e");
        await WaitFor(() => _scene.ConversationPanel.OpenNpc == npcId, 5, $"E did not start talking to {npcId}");
        await Seconds(0.8);
        var fault = check.Fault(npc);
        await Shot($"{shape}_{npcId}");
        Require(
            GetViewport().GetCamera3D() == eyes && player.Yaw == yaw && player.Pitch == pitch && eyes.Fov == fov,
            $"the view was turned while talking to {npcId}");
        await LeaveTalk(npcId);
        return fault;
    }

    /// <summary>
    /// Looks someone up and down from an arm's length. Below where Talk is offered the prompt must be up but dimmed, and
    /// the key must do nothing; right at the edge of the offer, held for a few seconds while they breathe and sway, it must
    /// not come and go. Returns what is wrong, or null.
    /// </summary>
    private async Task<string?> PromptBeforeTheFace(TalkCheck check, string npcId, bool pad)
    {
        const float Step = 0.01f;
        const int Settle = 2;
        var npc = _scene.Npcs[npcId];
        var player = _scene.Player;
        var prompt = _scene.Prompt;
        var feet = await InFrontOf(check, npc);
        async Task LookUp(float height, int frames = Settle)
        {
            TalkCheck.Aim(player, feet, npc.FacePoint with { Y = npc.GlobalPosition.Y + height });
            await PhysicsFrames(frames);
        }

        var low = 1.2f;
        do
        {
            low -= 0.05f;
            await LookUp(low);
        }
        while (player.Focus is not null && low > 0.1f);
        if (player.Focus is not null)
        {
            // Someone seated low is all in view at once: there is nothing to dim.
            GD.Print($"[talk-check] {npcId}: the face is in view however low one looks");
            return prompt.Dimmed ? "it is dimmed where Talk is offered" : null;
        }

        if (!ReferenceEquals(player.InReach, npc))
        {
            return $"nowhere to look at them without the face (looking {low:0.00} m up, in reach {player.InReach?.Name})";
        }

        await Seconds(0.4);
        if (!prompt.Dimmed || prompt.Verb != npc.VerbKey)
        {
            return $"it is not up and dimmed looking {low:0.00} m up them ({prompt.Verb ?? "hidden"})";
        }

        await KeyPresses.Send(this, pad ? "padx" : "e");
        await Shot($"prompt_{npcId}_dimmed");
        if (_scene.PanelOpen || _scene.ConversationPanel.OpenNpc is not null || !player.InputEnabled)
        {
            return "the key did something while it was dimmed";
        }

        var edge = low;
        while (player.Focus is null && edge < 1.8f)
        {
            edge += Step;
            await LookUp(edge);
        }

        if (!ReferenceEquals(player.Focus, npc) || prompt.Dimmed || prompt.Verb != npc.VerbKey)
        {
            return $"it is not lit where Talk is offered, looking {edge:0.00} m up them";
        }

        await Seconds(0.3);
        await Shot($"prompt_{npcId}_lit");
        var changes = 0;
        void Count() => changes++;
        await LookUp(low);
        await LookUp(edge - Step);
        player.OfferChanged += Count;
        await Seconds(4);
        player.OfferChanged -= Count;
        GD.Print($"[talk-check] {npcId}: the prompt is dimmed looking up to {edge - Step:0.00} m up them and lit from {edge:0.00} m; held at the edge for 4 s it changed {changes} time(s)");
        return changes > 1 ? $"it flickers at the edge of the offer: {changes} changes in 4 s" : null;
    }

    /// <summary>
    /// Walks sideways past someone, away from the side the conversation card comes up on, and talks to them with the face
    /// just past the middle of the view. Returns what is wrong with the view once the investigator has come to rest, or null.
    /// </summary>
    private async Task<string?> TalkWalkingPast(TalkCheck check, string npcId, string shape)
    {
        var npc = _scene.Npcs[npcId];
        var player = _scene.Player;
        var rtl = SettingsService.Instance.CurrentLocale.IsRightToLeft;
        var feet = await InFrontOf(check, npc);
        TalkCheck.Aim(player, feet, npc.FacePoint);
        var along = player.GlobalBasis.X * (rtl ? -1 : 1);
        player.PlaceAt(feet - (along * 0.8f), player.Yaw, player.Pitch);
        var walk = rtl ? "move_left" : "move_right";
        Input.ActionPress(walk);
        try
        {
            // Used on the physics step itself, as E would: a key press waits for a frame, and a slow one lands paces later.
            var from = Time.GetTicksMsec();
            for (var past = 0f; past <= 0.08f; past = (player.GlobalPosition - feet).Dot(along))
            {
                Require(Time.GetTicksMsec() - from < 5000, $"the walk past {npcId} did not get there");
                await PhysicsFrames(1);
            }

            if (!ReferenceEquals(player.Focus, npc))
            {
                return "Talk is not offered";
            }

            npc.Activate();
        }
        finally
        {
            Input.ActionRelease(walk);
        }

        await WaitFor(() => _scene.ConversationPanel.OpenNpc == npcId, 5, $"walking past {npcId} did not start talking to them");
        await Seconds(0.8);
        GD.Print($"[talk-check] {shape} {npcId}: came to rest {(player.GlobalPosition - feet).Dot(along):0.00} m past them");
        var fault = check.Fault(npc);
        await Shot($"{shape}_{npcId}_walking");
        await LeaveTalk(npcId);
        return fault;
    }

    /// <summary>Somewhere with room to stand in front of someone, an arm's length off if there is.</summary>
    private async Task<Vector3> InFrontOf(TalkCheck check, CaseNpc npc)
    {
        await PhysicsFrames(1);
        foreach (var distance in new[] { 1.1f, 1.4f, 0.8f, 1.7f })
        {
            var spots = check.Spots(npc, [distance]).ToList();
            if (spots.Count > 0)
            {
                return spots.MaxBy(s => (s.Feet - npc.GlobalPosition).Normalized().Dot(-npc.GlobalBasis.Z)).Feet;
            }
        }

        throw new DriveFailure($"there is nowhere to stand to talk to {npc.NpcId}");
    }

    private async Task LeaveTalk(string npcId)
    {
        await KeyPresses.Send(this, "esc");
        await WaitFor(() => !_scene.PanelOpen, 5, $"Esc did not leave {npcId}");
    }

    private async Task PhysicsFrames(int count)
    {
        for (var i = 0; i < count; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
    }

    private async Task TalkTo(string npcId)
    {
        var check = new TalkCheck(this, _scene);
        var found = await check.Sweep(npcId);
        Require(found.Faults.Count == 0, found.Faults.FirstOrDefault() ?? string.Empty);
        GD.Print($"[test-drive] {npcId}: {found.Offered} of {found.Views} views from {found.Spots} places offer Talk, every one with their face");
        var heardBefore = _heard.Count(h => h == npcId);
        var npc = _scene.Npcs[npcId];
        TalkCheck.Aim(_scene.Player, await InFrontOf(check, npc), npc.FacePoint);
        await PhysicsFrames(3);
        Require(ReferenceEquals(_scene.Player.Focus, npc), $"looking at {npcId} does not offer Talk (focus {_scene.Player.Focus?.Name})");
        var stood = _scene.Player.GlobalPosition;
        await KeyPresses.Send(this, "e");
        await WaitFor(() => _scene.ConversationPanel.OpenNpc == npcId, 5, $"E did not start talking to {npcId}");
        await Seconds(0.8);
        await Shot($"talk_{npcId}_open");
        var hidden = check.Fault(npc);
        Require(hidden is null, $"talking to {npcId}: {hidden}");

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

        // Whoever has a face says it: the mouth moves, and they face the investigator, clear of the card.
        if (_scene.Npcs[npcId].Actor is { } actor)
        {
            await WaitFor(() => actor.IsSpeaking && actor.MouthOpen > 0.02f, 1.0, $"{npcId} answered without moving their mouth");
            GD.Print($"[test-drive] {npcId} speaks the answer");
            var camera = GetViewport().GetCamera3D() ?? throw new DriveFailure("no camera");
            var face = camera.UnprojectPosition(actor.EyePoint);
            var view = GetViewport().GetVisibleRect();
            var card = _scene.ConversationPanel.CardRect;
            Require(!camera.IsPositionBehind(actor.EyePoint) && view.HasPoint(face), $"{npcId}'s face ({face}) is out of view ({view.Size})");
            Require(!card.HasPoint(face), $"{npcId}'s face ({face}) is behind the card ({card})");
            GD.Print($"[test-drive] {npcId}'s face is in view at {face.X / view.Size.X:P0} across, the card ends at {(card.Position.X + (card.Position.X < view.Size.X / 2 ? card.Size.X : 0)) / view.Size.X:P0}");
        }

        await Seconds(1.0);
        await Shot($"talk_{npcId}_answered");
        hidden = check.Fault(npc);
        Require(hidden is null, $"{npcId} has answered: {hidden}");
        var carried = _scene.Player.GlobalPosition.DistanceTo(stood);
        Require(carried < 0.05f, $"the investigator was carried {carried:0.00} m while talking to {npcId}");
        await KeyPresses.Send(this, "esc");
        await WaitFor(() => !_scene.PanelOpen, 5, $"Esc did not leave {npcId}");
        if (_scene.Npcs[npcId].Actor is { } quiet)
        {
            await WaitFor(() => !quiet.IsSpeaking, 0.5, $"{npcId} kept talking after the conversation ended");
        }
        Require(_scene.Pause is null && !GetTree().Paused, $"the Esc that left {npcId} also put the pause card up");
    }

    private async Task Accuse(string killer, bool tutorial)
    {
        var session = _scene.Session!;
        var board = _scene.Board;
        await KeyPresses.Send(this, "tab");
        await WaitFor(() => board.IsOpen, 5, "Tab did not open the evidence board");

        // Someone at the PC moving the real cursor across Back must not take the focus from Accuse.
        var back = board.FindChild("ui_common_back", recursive: true, owned: false) as Control ?? throw new DriveFailure("the board has no Back button");
        await RealMouseOver(back);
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
        await KeyPresses.Type(this, SoundReasons(_offlineCase, killer, _locale));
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

    /// <summary>
    /// Through the closing steps to the menu: with the right name the chapter up to its last page, else the last screen
    /// and the annex, on foot. The case is kept until they are seen through. <see cref="ClosingDrive"/> plays the other ways.
    /// </summary>
    private async Task Close(bool right)
    {
        var mode = _offlineCase is null ? SaveMode.Campaign : SaveMode.Tutorial;
        await WaitFor(() => InvestigationScene.Current is null && GameFlow.Closing is not null && !SceneFader.Instance.IsBusy, 60, "the closing steps did not come");
        Require(SaveService.Instance.ReadClosed(mode, _offlineCase)?.Step == ClosingOrder.First(right), "the closed case is not kept beside its save");
        Require(GetTree().CurrentScene?.SceneFilePath == (right ? GameFlow.ChapterScene : DebriefScreen.ScenePath), $"the case is closed in {GetTree().CurrentScene?.SceneFilePath}");
        await Seconds(3.0);
        await Shot("closing");
        if (Screen() is { } screen)
        {
            var headline = screen.FindChild("Headline", recursive: true, owned: false) as Label;
            Require(headline?.Text == "ui.debrief.wrong", $"the wrong name reads {headline?.Text}");
            await KeyPresses.Send(this, "right,right,down,down,down");
            await Shot("closing_scrolled");
        }

        await PressOnTo(() => GameFlow.Closing?.Step == ClosingStep.Report, "Enter did not lead to the report");
        Require(SaveService.Instance.Peek(mode, _offlineCase) is null == right, right ? "with its report shown the case is still saved" : "the case is gone before its end");
        await Seconds(1.0);
        await Shot("report");
        if (!right)
        {
            await PressOnTo(() => GameFlow.Closing?.Step == ClosingStep.Annex, "Enter did not lead from the report to the annex");
            await WaitFor(() => GetTree().CurrentScene?.SceneFilePath == GameFlow.AnnexScenePath && !SceneFader.Instance.IsBusy, 60, "the annex did not open");
            await new AnnexWalk(this, Shot).ToTheEnd();
            await WaitFor(() => MainMenu.Current is not null && !SceneFader.Instance.IsBusy, 40, "the end of the annex does not lead to the menu");
        }
        else
        {
            await PressOnTo(() => MainMenu.Current is not null, "Enter did not lead from the report to the menu");
        }

        Require(SaveService.Instance.Peek(mode, _offlineCase) is null && GameFlow.Closing is null, "the case is still there at the menu");
        await Seconds(2.0);
        await Shot("menu");
        GD.Print("[test-drive] back at the menu");
    }

    /// <summary>Enter, twice a second, until <paramref name="reached"/>. What stands under the keys may have to be read first.</summary>
    private async Task PressOnTo(Func<bool> reached, string failure)
    {
        var until = Time.GetTicksMsec() + 90_000;
        while (!reached())
        {
            Require(Time.GetTicksMsec() < until, $"{failure} (focus: {FocusName()})");
            if (!SceneFader.Instance.IsBusy)
            {
                GetViewport().GuiGetFocusOwner()?.ReleaseFocus();
                await KeyPresses.Send(this, "enter");
            }

            await KeyPresses.Send(this, "enter");
        }
    }

    /// <summary>
    /// Stands the investigator in front of <paramref name="target"/>, looking at it, on a spot from which the
    /// interact ray reaches it (nothing is in the way). Placement is the one thing the driver does not do by input.
    /// </summary>
    private async Task Stand(Interactable target, string what)
    {
        var player = _scene.Player;
        var aim = InputWalker.ReachCentre(target);
        var noFloor = 0;
        var other = new Dictionary<string, int>(StringComparer.Ordinal);
        // A spot on the floor where the body fits comes first: from inside a table it is pushed out while the puzzle is up.
        foreach (var (distance, fits) in from f in new[] { true, false } from d in new[] { 1.1f, 1.4f, 0.8f, 1.7f, 0.6f } select (d, f))
        {
            for (var i = 0; i < 16; i++)
            {
                var angle = Mathf.Tau * i / 16;
                var flat = aim + (new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * distance);
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                var space = player.GetWorld3D().DirectSpaceState;
                var above = target is InspectableProp ? 1.8f : 0.5f;
                var down = PhysicsRayQueryParameters3D.Create(new Vector3(flat.X, aim.Y + above, flat.Z), new Vector3(flat.X, aim.Y - 3f, flat.Z), Interactable.WorldLayer);
                var hit = space.IntersectRay(down);
                if (hit.Count == 0)
                {
                    noFloor++;
                    continue;
                }

                var feet = hit["position"].AsVector3() + (Vector3.Up * 0.02f);
                // Stand on a floor, never on the desk or case that holds the object.
                if ((fits || target is InspectableProp) && Mathf.Min(Mathf.Abs(feet.Y), Mathf.Abs(feet.Y - 5.4f)) > 0.16f)
                {
                    continue;
                }

                player.PlaceAt(feet, 0);
                if (fits && player.TestMove(player.GlobalTransform, Vector3.Up * 0.01f, recoveryAsCollision: true))
                {
                    continue;
                }

                var eye = player.Camera.GlobalPosition;
                var forward = (aim - eye).Normalized();
                player.PlaceAt(feet, Mathf.Atan2(-forward.X, -forward.Z), Mathf.Asin(Mathf.Clamp(forward.Y, -1f, 1f)));
                for (var frame = 0; frame < 3; frame++)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                }

                if (target is InspectableProp && ReferenceEquals(player.Focus, target))
                {
                    await Seconds(0.35);
                    if (player.GlobalPosition.DistanceTo(feet) > 0.08f || !player.IsOnFloor())
                    {
                        continue;
                    }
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

    /// <summary>
    /// Sends a mouse motion onto the middle of <paramref name="control"/> as the OS would (unmarked, so real to the
    /// <see cref="DriveMouseGuard"/>), and checks that it did not move the focus there.
    /// </summary>
    private async Task RealMouseOver(Control control)
    {
        var focus = FocusName();
        var point = GetTree().Root.GetFinalTransform() * (control.GetGlobalTransformWithCanvas() * (control.Size / 2));
        var dropped = DriveMouseGuard.Dropped;
        Input.ParseInputEvent(new InputEventMouseMotion { Position = point, GlobalPosition = point, Relative = new Vector2(40, 12), ScreenRelative = new Vector2(40, 12) });
        await Frames(3);
        Require(FocusName() == focus, $"a real mouse motion over {control.Name} at {point} moved the focus from {focus} (focus: {FocusName()})");
        Require(DriveMouseGuard.Dropped > dropped, $"the mouse guard did not see a real mouse motion over {control.Name}");
        GD.Print($"[test-drive] a real mouse motion over {control.Name} at {point} left the focus on {focus}");
    }

    /// <summary>
    /// While walking with the mouse captured, a real mouse motion must not turn the view, and the drive's own marked
    /// motion still must (then it is turned back).
    /// </summary>
    private async Task RealMouseCannotLook()
    {
        var player = _scene.Player;
        var eyes = player.Camera;
        Require(MouseCaptured && player.InputEnabled, "the mouse is not captured for walking");
        static InputEventMouseMotion Motion(float x, float y) => new() { Relative = new Vector2(x, y), ScreenRelative = new Vector2(x, y) };
        float Turned(Basis from) => (from.Inverse() * eyes.GlobalBasis).GetRotationQuaternion().GetAngle();

        var before = eyes.GlobalBasis;
        var dropped = DriveMouseGuard.Dropped;
        Input.ParseInputEvent(Motion(240, 120));
        await Frames(3);
        var real = Turned(before);
        Require(real < 1e-5f, $"a real mouse motion turned the view by {real:0.000000} rad while walking");
        Require(DriveMouseGuard.Dropped > dropped, "the mouse guard did not see a real mouse motion while walking");

        Input.ParseInputEvent(DriveMouseGuard.Mark(Motion(240, 120)));
        await Frames(3);
        var marked = Turned(before);
        Require(marked > 0.01f, $"the drive's own mouse motion did not turn the view ({marked:0.000000} rad)");
        Input.ParseInputEvent(DriveMouseGuard.Mark(Motion(-240, -120)));
        await Frames(3);
        GD.Print($"[test-drive] while walking a real mouse motion turned the view {real:0.000000} rad, the drive's own {marked:0.000} rad (turned back to {Turned(before):0.000000})");
    }

    private async Task Frames(int count)
    {
        for (var i = 0; i < count; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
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

    /// <summary>A headless run has no window: it draws nothing and cannot capture the mouse.</summary>
    private static bool Headless => DisplayServer.GetName() == "headless";

    /// <summary>The mouse is captured for walking (a headless run cannot capture it, so only the windowed run checks).</summary>
    private static bool MouseCaptured => Headless || Input.MouseMode == Input.MouseModeEnum.Captured;

    private async Task BoardSample()
    {
        await Seconds(2);
        _scene.OpenBoard();
        Require(_scene.Board.IsOpen, "board did not open");
        // Keep the investigation in panel mode (including the tutorial coach) during the preview.
        _scene.Board.Visible = false;
        _scene.Board.SetProcessInput(false);
        var board = new EvidenceBoard();
        _scene.Board.GetParent().AddChild(board);
        board.Attach(_scene.Session!, InvestigationCast.NameKey, []);
        foreach (var locale in new[] { "en_GB", "ar_EG" })
        {
            SettingsService.Instance.Update(s => s.WithLocale(locale));
            await Seconds(0.4);
            board.FillSample(false);
            await Seconds(1.2);
            var first = board.FindChild("Card_*earring", recursive: true, owned: false) as Control;
            Require(first is not null && first.GetGlobalRect().Grow(30).HasPoint(board.SamplePin(1)), "paper separated from its pin");
            Require(first!.GetChildren().OfType<Label>().All(l => new Rect2(Vector2.Zero, first.Size).Encloses(l.GetRect())), "writing slid off its paper");
            await Shot(locale + "_few");
            var next = locale == "ar_EG" ? "left" : "right";
            await KeyPresses.Send(this, "enter");
            await KeyPresses.Send(this, next);
            await KeyPresses.Send(this, "enter");
            Require(board.Links.Count == 4, "a duplicate string went up");
            board._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Position = board.SamplePin(4), Pressed = true });
            board._Input(new InputEventMouseMotion { Position = board.SamplePlace(new BoardSpot(1.2f, 1.2f)) });
            await Seconds(0.3);
            await Shot(locale + "_pull");
            board._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Position = board.SamplePin(1) });
            Require(board.Links.Count == 5, "pulling a string did not tie it");
            board._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Position = board.SamplePin(4), Pressed = true });
            board._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Position = board.SamplePlace(new BoardSpot(1.2f, 1.2f)) });
            await KeyPresses.Send(this, "enter");
            Require(board.Links.Count == 5, "a string dropped on bare cloth was tied");
            await KeyPresses.Send(this, "esc");
            var paper = new Vector2(0, 100);
            async Task<BoardPin> Drag(int number, Vector2 to, string? shot = null)
            {
                BoardPin Card() => board.Pins.Concat(board.ExtraPins).First(p => p.Number == number);
                var from = board.SamplePin(number);
                board._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Position = from + paper, Pressed = true });
                board._Input(new InputEventMouseMotion { Position = to + paper });
                await Seconds(0.2);
                if (shot is not null)
                {
                    await Shot(shot);
                }

                board._Input(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Position = to + paper });
                return Card();
            }

            var put = await Drag(1, board.SamplePlace(new BoardSpot(0.1f, 0.63f)));
            Require(Math.Abs(put.X - 0.1f) < 0.05f && Math.Abs(put.Y - 0.63f) < 0.05f, $"the card did not stay where it was put: {put}");
            var beside = await Drag(1, board.SamplePin(4) + new Vector2(20, 30), locale + "_drop");
            var other = board.Pins.First(p => p.Number == 4);
            Require(Math.Abs(beside.X - other.X) > 0.74f || Math.Abs(beside.Y - other.Y) > 0.73f, "a card was lost under another");
            var edge = await Drag(1, new Vector2(-900, 4000));
            Require(edge.X is >= 0 and <= 3 && edge.Y is >= 0 and <= 3, $"a card left the board: {edge}");
            board._Input(new InputEventKey { Keycode = Key.M, Pressed = true });
            await KeyPresses.Send(this, "up");
            await KeyPresses.Send(this, "enter");
            Require(Math.Abs(board.Pins[0].Y - edge.Y + 0.1f) < 0.02f, $"the key did not move the card a small step: {board.Pins[0]}");
            board.Close(true);
            board.FillSample(true);
            Require(board.Pins.Count == 25 && board.Links.Count == 10, "incomplete board sample");
            await Seconds(0.8);
            await Shot(locale + "_many");
            void Pad(JoyButton button) => board._Input(new InputEventJoypadButton { ButtonIndex = button, Pressed = true });
            var forward = locale == "ar_EG" ? JoyButton.DpadLeft : JoyButton.DpadRight;
            var reverse = locale == "ar_EG" ? JoyButton.DpadRight : JoyButton.DpadLeft;
            Pad(JoyButton.Y);
            Pad(forward);
            Pad(JoyButton.A);
            Require(board.Links[0].Contradiction, "the pad did not mark a contradiction");
            Pad(JoyButton.RightShoulder);
            Pad(reverse);
            Pad(JoyButton.A);
            Require(board.Links.Count == 9, "the pad did not cut the string");
            Pad(JoyButton.X);
            Pad(forward);
            Pad(JoyButton.A);
            Require(Math.Abs(board.Pins[0].X - 0.1f) < 0.02f, "the pad did not move the card a small step");
            Pad(JoyButton.LeftShoulder);
            Pad(JoyButton.A);
            Require(board.ExtraPins.Count == 3, "the pad did not add a portrait");
            board.Close(true);
        }

        Require(AgentModels.NetworkRequests == 0, "the board sample made a network request");
    }

    private async Task Shot(string name)
    {
        // A headless run draws no frames: it plays the drive through, without captures.
        if (Headless)
        {
            GD.Print($"[test-drive] headless, no capture of {name}");
            return;
        }

        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var image = GetViewport().GetTexture().GetImage();
        _shotNumber++;
        var directory = _shots;
        if (OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--lever-repeat=", StringComparison.Ordinal)))
        {
            if (name is not ("lever_middle" or "lever_lift"))
            {
                return;
            }

            directory += "/" + _locale;
            DirAccess.MakeDirRecursiveAbsolute(directory);
        }

        var path = $"{directory}/{_shotNumber.ToString("00", CultureInfo.InvariantCulture)}_{name}.png";
        var error = image.SavePng(path);
        GD.Print(error == Error.Ok ? $"[test-drive] saved {image.GetWidth()}x{image.GetHeight()} {path}" : $"[test-drive] capture failed: {error}");
    }
}
