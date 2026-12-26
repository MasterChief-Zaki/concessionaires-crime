using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Save;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Prologue;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// TEST TOOL, not gameplay (debug builds only). Plays the order of a run from the menu on, with keys and pad buttons
/// only: the prologue, what to learn, the case, the investigation, and the ways to skip and to leave. Started with
/// <c>--flow-drive=PART,PART... --shots=DIR</c> and, for a clean start, <c>--save-dir=user://...</c>; the parts are
/// played one after the other, each from the menu and back to it. The parts about the hall leave the opening film first.
/// <list type="bullet">
/// <item><c>film</c>: a player who has never finished the prologue leaves the film with every key and button there is,
/// at once, and sees nothing of the longer skip. <c>film-tap</c> is a returning player doing the same: the key that can
/// also be held leaves it as it comes up, and half a hold does nothing.</item>
/// <item><c>film-hold</c>: held over the film, from its start to across its end: film and prologue go together, in
/// silence. <c>film-card</c> and <c>film-card-pad</c>, one of them and first: held from the loading card into the film.</item>
/// <item><c>film-many</c>: the same key tapped again and again. <c>film-row</c>: the hints over the film in all six
/// languages, for whichever player the save folder holds.</item>
/// <item><c>first</c>: a player who has never finished the prologue. No line, no entry on the pause card, and the skip
/// key held does nothing, while loading, over the film and in the hall; leaving half way changes none of that.</item>
/// <item><c>hint</c>: a returning player who ignores the line. It shows and goes by itself while she walks, looks and
/// listens; a tap brings it back; a hold let go changes nothing.</item>
/// <item><c>hold</c>: held to the end in the hall; the key stays down into the question that follows, which waits for
/// it. Then a case, and the investigation, which remembers the prologue. <c>hold-pad</c> is the same with a pad.</item>
/// <item><c>loading</c>: held at different moments of the prologue's loading, and Enter still down from the menu.</item>
/// <item><c>pause</c>: Skip prologue on the pause card, by keyboard and by pad.</item>
/// <item><c>door</c>: held while the door loads, during its conversation and as she stumbles; not on the end cards.</item>
/// <item><c>tutorial</c>: every offline case after a skipped prologue; saved cases on the menu, Continue, New case, and
/// the warning on the list before a save is replaced.</item>
/// <item><c>campaign</c>: needs a model to answer (a stand-in on this machine will do). The check before the prologue,
/// the topic, the wait, back to the topic, the investigation, Continue, and New case over the save.</item>
/// <item><c>slow</c>: needs a model that takes its time. The clock and the line of the waiting card, until it says that
/// the case is slower than usual; best with <c>--timescale=</c>.</item>
/// <item><c>refused</c>: what a model that does not answer looks like on the menu and at the topic. With
/// <c>--refusal=KEY</c>, also what the game says by itself with the settings it was started with (no key, say).</item>
/// <item><c>failing</c>: needs a model that answers the check and refuses the case.</item>
/// </list>
/// Exit 0 only if every part went through. Settings are never written to disk.
/// </summary>
public partial class FlowTestDriver : Node
{
    private readonly string[] _parts;
    private readonly string _shots;
    private readonly HashSet<ulong> _own = [];
    private readonly InputWalker _walker;
    private string _part = string.Empty;

    // What the skip line did since the last Watch.
    private float _mostShown;
    private double _mostPaint;
    private string _lineState = string.Empty;
    private ulong _watched;
    private double _counted;
    private Key? _down;
    private ulong _downSince;

    public FlowTestDriver(string parts, string shots)
    {
        _parts = parts.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        _shots = shots.TrimEnd('/', '\\');
        _walker = new InputWalker(this, () => (PrologueScene.Current!.Player, PrologueScene.Current.Player.Camera), "flow-drive");
    }

    public FlowTestDriver()
        : this(string.Empty, string.Empty)
    {
    }

    private sealed class DriveFailure(string message) : Exception(message);

    private static SkipLine Line => SceneFader.Instance.SkipLine;

    private static CaseGenerationService Cases => CaseGenerationService.Instance;

    public override void _Ready()
    {
        Name = "FlowTestDriver";
        ProcessMode = ProcessModeEnum.Always;
        DirAccess.MakeDirRecursiveAbsolute(_shots);
        Callable.From(Start).CallDeferred();
    }

    /// <summary>Drops every real input event; only the driver's own reach the game.</summary>
    public override void _Input(InputEvent @event)
    {
        var own = @event is InputEventMouse ? !DriveMouseGuard.IsReal(@event) : _own.Contains(@event.GetInstanceId());
        if (!own)
        {
            GetViewport().SetInputAsHandled();
        }
    }

    /// <summary>Notes what the skip line does, frame by frame, with the time since the part's last <see cref="Watch"/>.</summary>
    public override void _Process(double delta)
    {
        // A key that stays down repeats, as on a real keyboard.
        if (_down is { } key && Time.GetTicksMsec() - _downSince > 400)
        {
            Send(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true, Echo = true });
        }

        _counted += Math.Min(delta, PrologueSkip.LongestFrame);
        _mostShown = Mathf.Max(_mostShown, Line.Shown);
        _mostPaint = Math.Max(_mostPaint, Line.Paint);
        var shown = Line.Shown <= 0 ? "gone" : Line.Shown >= 0.99f ? "up" : Line.Light == SkipLight.Dimmed ? "dimmed" : "fading";
        var state = $"{shown}, {Line.Light}{(SceneFader.Instance.IsBusy ? ", loading" : string.Empty)}{(Line.IsHeld ? ", held" : string.Empty)}";
        if (state != _lineState)
        {
            _lineState = state;
            GD.Print($"[flow-drive]   line at {Watched:0.00} s: {state}");
        }
    }

    private double Watched => (Time.GetTicksMsec() - _watched) / 1000.0;

    private void Watch()
    {
        _watched = Time.GetTicksMsec();
        _counted = 0;
        _mostShown = 0;
        _mostPaint = 0;
    }

    private async void Start()
    {
        try
        {
            await WaitFor(() => MainMenu.Current is { } m && m.IsNodeReady(), 30, "the menu did not open");
            await Seconds(2.0);
            foreach (var part in _parts)
            {
                _part = part.Replace('-', '_');
                GD.Print($"[flow-drive] PART {part}");
                Watch();
                await Play(part);
                GD.Print($"[flow-drive] PASS {part}");
            }

            GD.Print("[flow-drive] DONE");
            GetTree().Quit(0);
        }
        catch (Exception exception)
        {
            GD.PushError($"[flow-drive] FAIL {_part}: {exception}");
            await Shot("FAILED");
            GetTree().Quit(1);
        }
    }

    private Task Play(string part) => part switch
    {
        "film" => FilmPressed(returning: false),
        "film-tap" => FilmPressed(returning: true),
        "film-hold" => FilmHeld(),
        "film-card" => HeldFromTheCard(pad: false),
        "film-card-pad" => HeldFromTheCard(pad: true),
        "film-many" => ManyTaps(),
        "film-row" => Row(),
        "first" => First(),
        "hint" => Hint(),
        "hold" => Hold(pad: false),
        "hold-pad" => Hold(pad: true),
        "loading" => WhileLoading(),
        "pause" => FromPauseCard(),
        "door" => AtTheDoor(),
        "tutorial" => Tutorial(),
        "campaign" => Campaign(),
        "slow" => Slow(),
        "refused" => Refused(),
        "failing" => Failing(),
        _ => throw new DriveFailure($"there is no part called {part}"),
    };

    // ---------------------------------------------------------------- the skip

    private async Task First()
    {
        Require(!SaveService.Instance.PrologueFinished, "this player has finished the prologue already");
        for (var round = 0; round < 2; round++)
        {
            Watch();
            await NewTutorial();

            // Held from the black on, through the loading and two seconds into the film: that leaves nothing.
            await WaitFor(() => SceneFader.Instance.IsDark, 5, "the screen did not go black");
            Hold(Key.Enter, down: true);
            var film = await AtTheFilm();
            await Until(film, 2.0);
            Hold(Key.Enter, down: false);
            await Seconds(0.3);
            Require(film.Playing, "a key held from the loading left the film");
            await Shot($"film_{round}");

            // Pressed and held over the film: it goes at the press, and the hold means nothing in the hall.
            Hold(Key.Enter, down: true);
            await InHall();
            await Seconds(2.0);
            Hold(Key.Enter, down: false);
            await Shot($"hall_{round}");
            await Seconds(1.0);
            Require(PrologueScene.Current is { IsOver: false }, "the key ended the prologue");
            Require(_mostShown == 0 && _mostPaint == 0, $"the line showed: {_mostShown}, stroke {_mostPaint}");

            await Tap(Key.Escape);
            await WaitFor(() => PauseCard.Current is not null, 5, "Esc did not put the pause card up");
            await Seconds(0.8);
            Require(PauseCard.Current!.SkipButton is null, "the pause card offers to skip");
            await Shot($"pause_{round}");
            await LeaveByPauseCard();
            Require(!SaveService.Instance.PrologueFinished, "leaving half way counted as having finished");
        }
    }

    private async Task Hint()
    {
        SaveService.Instance.MarkPrologueFinished();
        Watch();
        await NewTutorial();
        await LineWhileLoading();
        await InHall();
        var hall = PrologueScene.Current!;
        Watch();
        Require(Line.Light == SkipLight.Lit, "the line did not come into the hall");
        Require(GetViewport().GuiGetFocusOwner() is null, "something took the focus in the hall");
        Require(hall.Player.InputEnabled && !GetTree().Paused && Input.MouseMode == Input.MouseModeEnum.Captured, "she cannot walk or look while the line is up");

        // Ignored: she walks and looks while it is there, and it goes by itself.
        var from = hall.Player.GlobalPosition;
        var facing = hall.Player.GlobalRotation.Y;
        var clock = hall.Now;
        Input.ActionPress("move_forward");
        await Seconds(0.8);
        Input.ActionRelease("move_forward");
        await Shot("hall");
        Input.ActionPress("look_left", 0.6f);
        await Seconds(0.5);
        Input.ActionRelease("look_left");
        Require(Line.Shown >= 0.99f, "the line was gone before she had walked");
        Require(hall.Player.GlobalPosition.DistanceTo(from) > 0.4f, $"she walked only {hall.Player.GlobalPosition.DistanceTo(from):0.00} m under the line");
        Require(Mathf.Abs(Mathf.AngleDifference(facing, hall.Player.GlobalRotation.Y)) > 0.1f, "she did not look round under the line");
        Require(hall.Now > clock + 1, "the prologue's clock stood still under the line");
        await WaitFor(() => Line.Shown <= 0, 12, "the line did not go by itself");
        var gone = Watched;
        Require(gone is > 5.5 and < 8.5, $"the line went after {gone:0.0} s");
        await Shot("hall_after");

        // At a table: a tap brings it back for a moment, beside the subtitles, and the listening goes on.
        await ToATable(hall);
        var heard = hall.Director.Progress.Sum(p => p.Heard);
        await WaitFor(() => Subtitles() is { VisibleLines: > 0 }, 20, "nobody spoke at the table");
        Watch();
        await Tap(Key.Enter);
        Require(_mostPaint > 0, "the tap left no paint");
        await WaitFor(() => Line.Shown >= 0.99f, 1, "a tap did not bring the line back");
        await Seconds(0.6);
        await Shot("tap_at_table");
        await WaitFor(() => Line.Shown <= 0, 6, "the line did not go after the tap");
        Require(Watched is > 2.5 and < 5, $"after the tap the line went after {Watched:0.0} s");

        // Held for less than it takes, and let go: nothing comes of it.
        Watch();
        Hold(Key.Enter, down: true);
        await Seconds(0.55);
        await Shot("half_held");
        Hold(Key.Enter, down: false);
        await Seconds(0.5);
        Require(_mostPaint is > 0.35 and < 1 && Line.Paint == 0, $"half a hold laid {_mostPaint:0.00} and left {Line.Paint:0.00}");
        await WaitFor(() => hall.Director.Progress.Sum(p => p.Heard) > heard, 60, "nothing was overheard while the line came and went");
        Require(PrologueScene.Current == hall && !hall.IsOver && !SceneFader.Instance.IsBusy, "half a hold ended the prologue");
        await Tap(Key.Escape);
        await LeaveByPauseCard();
    }

    private async Task Hold(bool pad)
    {
        SaveService.Instance.MarkPrologueFinished();
        await NewTutorial(pad);
        await LineWhileLoading();
        await InHall(pad);
        await Seconds(1.0);
        Watch();
        Press(pad, down: true);
        await Seconds(0.7);
        await Shot("held");
        await AtTheQuestion();
        Require(PrologueScene.Current is null, "the hall is still there");
        var picker = TopicScreen.Current!.Picker!;

        // The key is still down: it chooses nothing, and nothing has the focus until it is let go.
        await Seconds(2.0);
        Require(TopicScreen.Current is { WaitCard: null } && Cases.ActiveCase is null, "the key held to skip chose a case");
        Require(GetViewport().GuiGetFocusOwner() is null, "a button took the focus under the held key");
        Press(pad, down: false);
        await WaitFor(() => GetViewport().GuiGetFocusOwner() == picker.CaseButtons[0], 3, "the first case did not take the focus once the key was let go");
        RequireWholePrologue();
        await Shot("question");
        await Accept(pad);
        await InInvestigation();
        RequireWholePrologue();
        Require(Cases.Tutorial?.Info.Id == picker.CaseIds[0], $"the case is {Cases.Tutorial?.Info.Id}");
        await Shot("investigation");
        await LeaveByPauseCard(pad);
        SaveService.Instance.Delete(SaveMode.Tutorial, picker.CaseIds[0]);
    }

    private async Task WhileLoading()
    {
        SaveService.Instance.MarkPrologueFinished();

        // Enter goes down on the menu's button and stays down: that is not a hold.
        Watch();
        await FocusEntry("ui_menu_tutorial");
        Hold(Key.Enter, down: true);
        var film = await AtTheFilm();
        await Until(film, 1.5);
        Require(_mostPaint == 0 && PrologueScene.Current is { IsOver: false }, "Enter still down from the menu began to skip");
        Hold(Key.Enter, down: false);
        await Seconds(0.3);
        Require(film.Playing, "Enter let go from the menu left the film");
        await InHall();
        await Tap(Key.Escape);
        await LeaveByPauseCard();

        foreach (var after in new[] { 0.15, 0.8, 1.4, 2.5, 4.0 })
        {
            Watch();
            await NewTutorial();
            while (Watched < after + 0.05)
            {
                await Frame();
            }

            var where = PrologueScene.Current is { } p && p.IsNodeReady() ? "the hall" : SceneFader.Instance.IsDark ? "the loading" : "the fade";
            Hold(Key.Enter, down: true);
            await AtTheQuestion();
            Hold(Key.Enter, down: false);
            GD.Print($"[flow-drive] held {after:0.00} s after the menu, in {where}: at the question after {Watched:0.0} s");
            RequireWholePrologue();
            await Back();
        }

        // As the hall is put on the screen, and with the film's first frames.
        Watch();
        await NewTutorial();
        await WaitFor(() => SceneFader.Instance.IsSwapping || !SceneFader.Instance.IsBusy, 60, "the hall was not put up");
        Hold(Key.Enter, down: true);
        await AtTheQuestion();
        Hold(Key.Enter, down: false);
        GD.Print($"[flow-drive] held from the hall's first frame: at the question after {Watched:0.0} s");
        RequireWholePrologue();

        // A scene read ahead stays until it is wanted; one that is not wanted after all goes, with no scene change to
        // take it along.
        static bool InMemory() => ResourceLoader.HasCached(PrologueScene.VillaHallScene);
        await WaitFor(() => !InMemory(), 5, "the skipped hall stays in memory");
        SceneFader.Instance.Preload(MainMenu.InvestigationScene);
        await WaitFor(InMemory, 60, "the investigation was not read ahead");
        await Seconds(1.0);
        Require(InMemory(), "what was read ahead was let go");
        SceneFader.Instance.DropPreload();
        await WaitFor(() => !InMemory(), 60, "a scene that is not wanted after all stays in memory");
        await Back();
    }

    private async Task FromPauseCard()
    {
        SaveService.Instance.MarkPrologueFinished();
        foreach (var pad in new[] { false, true })
        {
            await NewTutorial(pad);
            await InHall(pad);
            await Seconds(1.0);
            await (pad ? TapPad(JoyButton.Start) : Tap(Key.Escape));
            await WaitFor(() => PauseCard.Current is not null && GetTree().Paused, 5, "the pause card did not come up");
            await Seconds(0.8);
            Require(PauseCard.Current!.SkipButton is not null, "the pause card does not offer to skip");
            Require(Line.Shown <= 0, "the line is up under the pause card");
            for (var i = 0; i < 4 && FocusName() != "SkipButton"; i++)
            {
                await (pad ? TapPad(JoyButton.DpadDown) : Tap(Key.Down));
            }

            Require(FocusName() == "SkipButton", $"focus did not reach Skip prologue ({FocusName()})");
            await Seconds(0.3);
            await Shot(pad ? "card_pad" : "card");
            await Accept(pad);
            await AtTheQuestion();
            Require(!GetTree().Paused && PauseCard.Current is null, "the game is still paused after the skip");
            RequireWholePrologue();
            await Back(pad);
        }
    }

    private async Task AtTheDoor()
    {
        SaveService.Instance.MarkPrologueFinished();
        var doors = new (string When, Func<DiscoveryScene, Task> Until)[]
        {
            ("the conversation", async d => await WaitFor(() => Subtitles() is { VisibleLines: > 0 }, 60, "nobody spoke in the office")),
            ("the stumble", async d =>
            {
                var stumbled = false;
                d.Beat += b => stumbled |= b == "stumble";
                await WaitFor(() => stumbled, 180, "she did not stumble");
            }),
        };

        // While the door is being loaded.
        await NewTutorial();
        await InHall();
        SceneFader.Instance.ChangeScene(DiscoveryScene.ScenePath);
        await Seconds(0.9);
        Hold(Key.Enter, down: true);
        await AtTheQuestion();
        Hold(Key.Enter, down: false);
        Require(DiscoveryScene.Current is null, "the door was opened after the skip");
        RequireWholePrologue();
        await Back();

        foreach (var (when, until) in doors)
        {
            Cases.BeginRun(SaveMode.Tutorial);
            SceneFader.Instance.ChangeScene(DiscoveryScene.ScenePath);
            var door = await AtDoor();
            await until(door);
            Watch();
            Hold(Key.Enter, down: true);
            await Seconds(0.6);
            await Shot(when.Replace(' ', '_'));
            await AtTheQuestion();
            Hold(Key.Enter, down: false);
            GD.Print($"[flow-drive] skipped during {when}");
            await Seconds(3.0);
            Require(TopicScreen.Current is { WaitCard: null }, $"something followed the skip during {when}");
            RequireWholePrologue();
            await Back();
        }

        // On the end cards Enter is Continue's, and there is nothing left to skip.
        Cases.BeginRun(SaveMode.Tutorial);
        SceneFader.Instance.ChangeScene(DiscoveryScene.ScenePath);
        var last = await AtDoor();
        await WaitFor(() => last.Card is { } c && c.IsNodeReady() && GetViewport().GuiGetFocusOwner() == c.Button, 240, "the first end card did not come up");
        Watch();
        await Seconds(1.0);
        var card = last.Card;
        await Tap(Key.Enter);
        await WaitFor(() => last.Card != card, 5, "Enter did not press Continue on the end card");
        Require(_mostPaint == 0 && _mostShown == 0, "the line answered on an end card");
        await WaitFor(() => last.Card is { } c && c != card && GetViewport().GuiGetFocusOwner() == c.Button, 30, "the sealed house's card did not come up");
        await Seconds(1.0);
        await Tap(Key.Enter);
        await AtTheQuestion();
        await Back();
    }

    // ---------------------------------------------------------------- the ways through

    private async Task Tutorial()
    {
        SaveService.Instance.MarkPrologueFinished();
        var saves = SaveService.Instance;
        var ids = TutorialCaseLoader.Index.Cases.Select(c => c.Id).ToList();
        foreach (var id in ids)
        {
            saves.Delete(SaveMode.Tutorial, id);
        }

        // Every case once, and each leaves its save.
        for (var i = 0; i < ids.Count; i++)
        {
            await ToTutorialPrologue(saved: i > 0);
            await SkipInHall();
            var picker = TopicScreen.Current!.Picker!;
            Require(picker.CaseIds.SequenceEqual(ids), $"the list holds {string.Join(", ", picker.CaseIds)}");
            Require(picker.NewCaseButton is null, "the list after the prologue offers New case");
            if (i == 1)
            {
                await Shot("list_one_saved");
            }

            await Choose(picker, ids[i]);
            await InInvestigation();
            Require(Cases.Tutorial?.Info.Id == ids[i], $"the case is {Cases.Tutorial?.Info.Id}, not {ids[i]}");
            RequireWholePrologue();
            await LeaveByPauseCard();
            Require(saves.Load(SaveMode.Tutorial, ids[i]).Status == SaveLoadStatus.Ok, $"{ids[i]} was not saved");
        }

        // Continue: straight to the investigation.
        var visited = new List<string>();
        void Note(Node node)
        {
            if (node is PrologueScene or DiscoveryScene or TopicScreen)
            {
                visited.Add(node.GetType().Name);
            }
        }

        GetTree().NodeAdded += Note;
        await OpenSavedList();
        await Shot("saved_list");
        Require(FocusName() == "Case_" + ids[0], $"the first saved case does not have the focus ({FocusName()})");
        await Tap(Key.Enter);
        await WaitFor(() => MainMenu.Current is { ChoiceOpen: true }, 3, "a saved case did not open its card");
        await Seconds(0.8);
        await Shot("saved_case");
        await Tap(Key.Enter);
        await InInvestigation();
        GetTree().NodeAdded -= Note;
        Require(visited.Count == 0, $"Continue went through {string.Join(", ", visited)}");
        await LeaveByPauseCard();

        // New case from a saved case's card needs no warning yet; the list after the prologue gives it, once.
        var path = saves.FilePath(SaveMode.Tutorial, ids[0]);
        var before = System.IO.File.ReadAllBytes(path);
        await OpenSavedList();
        await Tap(Key.Enter);
        await WaitFor(() => MainMenu.Current is { ChoiceOpen: true }, 3, "a saved case did not open its card");
        await Seconds(0.6);
        await FocusTo("NewCaseButton");
        await Tap(Key.Enter);
        await InHall();
        await SkipInHall();
        var list = TopicScreen.Current!.Picker!;
        await Tap(Key.Enter);
        await WaitFor(() => list.Status == "ui.offline.replace_warning", 2, "the list did not warn that the save is replaced");
        await Seconds(0.4);
        await Shot("list_warning");
        Require(TopicScreen.Current is { WaitCard: null }, "the case began at the first press");
        Require(System.IO.File.ReadAllBytes(path).SequenceEqual(before), "the old save changed before the new case began");
        await Tap(Key.Escape);
        await AtMenu();
        Require(System.IO.File.ReadAllBytes(path).SequenceEqual(before), "leaving at the list changed the old save");

        // The same from the list's own New case, and through the warning this time.
        await ToTutorialPrologue(saved: true);
        await SkipInHall();
        await Tap(Key.Enter);
        await Seconds(0.3);
        await Tap(Key.Enter);
        await InInvestigation();
        Require(!System.IO.File.ReadAllBytes(path).SequenceEqual(before), "the new case did not take the old save's place");
        await LeaveByPauseCard();
        foreach (var id in ids)
        {
            saves.Delete(SaveMode.Tutorial, id);
        }
    }

    private async Task Campaign()
    {
        var saves = SaveService.Instance;
        saves.MarkPrologueFinished();
        saves.Delete(SaveMode.Campaign);
        await FocusEntry("ui_menu_campaign");
        await Tap(Key.Enter);
        await InHall();
        Require(Cases is { Mode: SaveMode.Campaign, Job: null }, "a case is being written before its topic is known");
        await SkipInHall();
        var screen = TopicScreen.Current!;
        Require(GetViewport().GuiGetFocusOwner() is LineEdit, $"the topic's line does not have the focus ({FocusName()})");
        await Shot("topic");
        await Type("Simple machines");
        await Tap(Key.Enter);
        await Type("Hana");
        await Tap(Key.Enter);
        await Seconds(0.2);
        await Shot("topic_sent");
        await WaitFor(() => screen.WaitCard is { WaitTime: not null }, 30, $"the topic was not taken ({screen.Topic!.Status})");
        await Seconds(1.6);
        await Shot("waiting");

        // Back to the topic, with the lines kept, and the case called off.
        await Tap(Key.Escape);
        await WaitFor(() => screen.WaitCard is null && Cases.Job is null, 3, "Esc on the waiting card did not go back to the topic");
        Require(screen.Topic!.Lines == ("Simple machines", "Hana"), $"the topic came back as {screen.Topic.Lines}");
        await Seconds(0.5);
        await Shot("topic_again");
        await Tap(Key.Enter);
        await Tap(Key.Enter);
        await WaitFor(() => screen.WaitCard is { WaitTime: not null }, 30, $"the topic was not taken again ({screen.Topic.Status})");
        var waited = Time.GetTicksMsec();
        await Seconds(8.0);
        if (TopicScreen.Current == screen && screen.WaitCard is { WaitTime: not null })
        {
            await Shot("waiting_later");
        }

        await InInvestigation(400);
        GD.Print($"[flow-drive] the case was on the screen {(Time.GetTicksMsec() - waited) / 1000.0:0.0} s after the topic was sent");
        RequireWholePrologue();
        await Shot("investigation");
        await LeaveByPauseCard();
        Require(saves.Load(SaveMode.Campaign).Status == SaveLoadStatus.Ok, "the Campaign was not saved");

        // Continue, then New case over the save: it stays as it is until a new case takes its place.
        await FocusEntry("ui_menu_campaign");
        await Tap(Key.Enter);
        await WaitFor(() => MainMenu.Current is { ChoiceOpen: true }, 3, "the saved Campaign's card did not open");
        await Seconds(0.8);
        await Tap(Key.Enter);
        await InInvestigation();
        await LeaveByPauseCard();
        var path = saves.FilePath(SaveMode.Campaign);
        var before = System.IO.File.ReadAllBytes(path);
        await FocusEntry("ui_menu_campaign");
        await Tap(Key.Enter);
        await WaitFor(() => MainMenu.Current is { ChoiceOpen: true }, 3, "the saved Campaign's card did not open");
        await Seconds(0.8);
        await FocusTo("NewCaseButton");
        await Tap(Key.Enter);
        await WaitFor(() => MainMenu.Current!.Choice.Status == "ui.campaign.replace_warning", 2, "New case did not warn");
        await Tap(Key.Enter);
        await InHall();
        await SkipInHall();
        await Back();
        Require(System.IO.File.ReadAllBytes(path).SequenceEqual(before), "a new case left at the topic changed the old save");
        saves.Delete(SaveMode.Campaign);
    }

    private async Task Slow()
    {
        SaveService.Instance.MarkPrologueFinished();
        SaveService.Instance.Delete(SaveMode.Campaign);
        var screen = await SendTopic();
        await WaitFor(() => screen.WaitCard is { WaitTime: not null }, 30, $"the topic was not taken ({screen.Topic!.Status})");
        Require(screen.WaitCard!.WaitNote == "ui.case.wait_note", $"the card first says {screen.WaitCard.WaitNote}");
        await WaitFor(() => screen.WaitCard?.WaitNote == "ui.case.wait_slow", 200, "the card never said that the case is slow");
        GD.Print($"[flow-drive] the card calls the wait slow at {screen.WaitCard.WaitTime}");
        await Shot("card");
        Require(GetViewport().GuiGetFocusOwner() is null, "something has the focus while there is nothing to choose");
        await Tap(Key.Escape);
        await Back();
    }

    private async Task Refused()
    {
        SaveService.Instance.MarkPrologueFinished();
        SaveService.Instance.Delete(SaveMode.Campaign);
        var menu = MainMenu.Current!;
        var refusal = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--refusal=", StringComparison.Ordinal))?["--refusal=".Length..];
        if (refusal is not null)
        {
            await FocusEntry("ui_menu_campaign");
            await Tap(Key.Enter);
            await WaitFor(() => menu.CheckCardOpen && menu.CheckCard.RetryButton is { Disabled: false }, 40, "the menu did not say why the Campaign cannot begin");
            await Seconds(0.6);
            var said = TranslationServer.Translate(menu.CheckCard.Status).ToString();
            GD.Print($"[flow-drive] the menu says: {said}");
            await Shot("menu_" + refusal.Split('.')[^1]);
            Require(menu.CheckCard.Status == refusal || said == TranslationServer.Translate(refusal), $"the menu does not say {refusal}");
            Require(MainMenu.Current == menu && !SceneFader.Instance.IsBusy, "the prologue began without a model");
            await Tap(Key.Escape);
            await WaitFor(() => !menu.CheckCardOpen, 3, "Esc did not put the card away");
            await Seconds(0.4);
        }

        CampaignGate.DebugUnreachable = true;
        try
        {
            await FocusEntry("ui_menu_campaign");
            await Tap(Key.Enter);
            await WaitFor(() => menu.CheckCardOpen && menu.CheckCard.Status == "ui.campaign.start_unreachable", 5, "the menu did not say that the model does not answer");
            await Seconds(0.6);
            await Shot("menu");
            Require(FocusName() == "RetryButton", $"Try again does not have the focus ({FocusName()})");
            await Tap(Key.Enter);
            await Seconds(0.6);
            Require(menu.CheckCardOpen && !SceneFader.Instance.IsBusy, "Try again went on without a model");
        }
        finally
        {
            CampaignGate.DebugUnreachable = false;
        }

        await Tap(Key.Escape);
        await WaitFor(() => !menu.CheckCardOpen, 3, "Esc did not put the card away");
    }

    private async Task Failing()
    {
        SaveService.Instance.MarkPrologueFinished();
        SaveService.Instance.Delete(SaveMode.Campaign);
        var screen = await SendTopic();
        await WaitFor(() => screen.WaitCard is { ShowsFailure: true, TopicButton: not null }, 200, $"the case did not fail ({screen.Topic!.Status})");
        await Seconds(1.4);
        GD.Print($"[flow-drive] the case failed; the focus is on {FocusName()}");
        await Shot("failed");
        await FocusTo("TopicButton", Key.Up, Key.Down);
        await Tap(Key.Enter);
        await WaitFor(() => screen.WaitCard is null, 3, "Change the topic did not go back to the topic");
        await Seconds(0.5);
        Require(screen.Topic!.Lines == ("Simple machines", "Hana") && FocusName() != "none", $"the topic came back as {screen.Topic.Lines}, focus {FocusName()}");
        RequireWholePrologue();
        await Shot("topic_again");
        await Back();
    }

    // ---------------------------------------------------------------- steps

    private async Task NewTutorial(bool pad = false)
    {
        await FocusEntry("ui_menu_tutorial", pad);
        await Accept(pad);
        await WaitFor(() => SceneFader.Instance.IsBusy, 3, "Tutorial did not begin the prologue");
        Require(GetViewport().GuiGetFocusOwner() is null, "the menu's button kept the focus behind the black");
    }

    /// <summary>From the menu through a skipped prologue to a topic that is sent.</summary>
    private async Task<TopicScreen> SendTopic()
    {
        await FocusEntry("ui_menu_campaign");
        await Tap(Key.Enter);
        await InHall();
        await SkipInHall();
        await Type("Simple machines");
        await Tap(Key.Enter);
        await Type("Hana");
        await Tap(Key.Enter);
        return TopicScreen.Current!;
    }

    /// <summary>To the Tutorial's prologue, past the list of saved cases when there is one.</summary>
    private async Task ToTutorialPrologue(bool saved)
    {
        if (saved)
        {
            await OpenSavedList();
            await FocusTo("NewCaseButton");
            await Tap(Key.Enter);
        }
        else
        {
            await NewTutorial();
        }

        await InHall();
    }

    private async Task OpenSavedList()
    {
        await FocusEntry("ui_menu_tutorial");
        await Tap(Key.Enter);
        await WaitFor(() => MainMenu.Current is { PickerOpen: true }, 3, "Tutorial did not open the list of saved cases");
        await Seconds(0.6);
    }

    private async Task Choose(OfflineCasePicker picker, string id)
    {
        var button = picker.CaseButtons[picker.CaseIds.IndexOf(id)];
        for (var i = 0; i < 6 && GetViewport().GuiGetFocusOwner() != button; i++)
        {
            await Tap(Key.Down);
        }

        await Tap(Key.Enter);
        if (picker.Status == "ui.offline.replace_warning")
        {
            await Tap(Key.Enter);
        }
    }

    /// <summary>The line comes up on the loading card. A hall read before in this session is there too soon for that.</summary>
    private async Task LineWhileLoading()
    {
        bool Loading() => SceneFader.Instance is { IsBusy: true, IsSwapping: false } && PrologueScene.Current is null;
        await WaitFor(() => !Loading() || Line.Shown >= 0.99f, 60, "the line did not show while loading");
        if (Loading())
        {
            await Shot("loading");
        }
        else
        {
            GD.Print("[flow-drive] the hall was read before the line could show on the loading card");
        }
    }

    /// <summary>In the hall with the walk: the opening film is left if a press has not done it already.</summary>
    private async Task InHall(bool pad = false)
    {
        await WaitFor(() => PrologueScene.Current is { } p && p.IsNodeReady() && !SceneFader.Instance.IsBusy && p.Film is null or { Playing: true } or { Running: false }, 90, "the prologue did not open");
        if (PrologueScene.Current!.Film is { Playing: true })
        {
            await (pad ? TapPad(JoyButton.B) : Tap(Key.Escape));
        }

        // Its black must have lifted too: until then it keeps the presses that leave it.
        await WaitFor(() => PrologueScene.Current is { Player.InputEnabled: true, Film: null }, 3, "the film was not left");
    }

    private async Task SkipInHall()
    {
        await Seconds(0.4);
        Hold(Key.Enter, down: true);
        await WaitFor(() => SceneFader.Instance.IsBusy, 4, "the hold did not skip");
        Hold(Key.Enter, down: false);
        await AtTheQuestion();
        await Seconds(0.4);
    }

    private async Task<DiscoveryScene> AtDoor()
    {
        await WaitFor(() => DiscoveryScene.Current is { } d && d.IsNodeReady() && !SceneFader.Instance.IsBusy, 60, "the door did not open");
        var door = DiscoveryScene.Current!;
        var walker = new InputWalker(this, () => (door.Player, door.Player.Camera), "flow-drive");
        var map = await walker.AddNavmesh(door, "FlowNavmesh");
        await walker.Walk(map, door.Zone.Centre + new Vector3(0.1f, 0, 0.5f));
        return door;
    }

    private async Task AtTheQuestion()
    {
        await WaitFor(() => TopicScreen.Current is { } t && t.IsNodeReady() && !SceneFader.Instance.IsBusy, 60, "what to learn was not asked");
        await Seconds(0.3);
    }

    private async Task InInvestigation(double seconds = 90)
    {
        await WaitFor(() => InvestigationScene.Current is { Session: not null } s && s.IsNodeReady() && !SceneFader.Instance.IsBusy, seconds, "the investigation did not open");
        await Seconds(1.0);
        Require(Line.Shown <= 0, "the skip line is up in the investigation");
    }

    private async Task AtMenu()
    {
        await WaitFor(() => MainMenu.Current is { } m && m.IsNodeReady() && !SceneFader.Instance.IsBusy, 60, "the menu did not come back");
        await Seconds(0.8);
    }

    /// <summary>Back from what to learn leads to the menu.</summary>
    private async Task Back(bool pad = false)
    {
        await (pad ? TapPad(JoyButton.B) : Tap(Key.Escape));
        if (GetViewport().GuiGetFocusOwner() is LineEdit && !SceneFader.Instance.IsBusy)
        {
            // The first press only stops the writing in the topic's line.
            await (pad ? TapPad(JoyButton.B) : Tap(Key.Escape));
        }

        await AtMenu();
    }

    /// <summary>The pause card's last entry, which is Back to menu, or Save and return.</summary>
    private async Task LeaveByPauseCard(bool pad = false)
    {
        if (PauseCard.Current is null)
        {
            await (pad ? TapPad(JoyButton.Start) : Tap(Key.Escape));
        }

        await WaitFor(() => PauseCard.Current is not null, 5, "the pause card did not come up");
        await Seconds(0.6);
        var last = PauseCard.Current!.MenuButton;
        for (var i = 0; i < 5 && GetViewport().GuiGetFocusOwner() != last; i++)
        {
            await (pad ? TapPad(JoyButton.DpadDown) : Tap(Key.Down));
        }

        await Accept(pad);
        await AtMenu();
    }

    private async Task ToATable(PrologueScene hall)
    {
        var map = await _walker.AddNavmesh(hall, "FlowNavmesh");
        var from = hall.Player.GlobalPosition;
        var (centre, radius) = hall.Director.Content.Groups.Select(g => hall.Zone(g.Id)).MinBy(z => z.Centre.DistanceTo(from));
        var out_ = (from - centre) with { Y = 0 };
        await _walker.Walk(map, centre + (out_.Normalized() * radius * 0.75f));
        await _walker.LookAt(centre + (Vector3.Up * 1.3f));
    }

    private static void RequireWholePrologue()
    {
        var all = new[] { PrologueScene.ContentPath, DiscoveryScene.DoorContentPath }
            .Sum(p => PrologueScene.LoadContent(p).Groups.Sum(g => g.Beats.Count));
        Require(Cases.PrologueBeats.Count == all, $"{Cases.PrologueBeats.Count} of the prologue's {all} lines are remembered");
    }

    private async Task FocusEntry(string name, bool pad = false)
    {
        Require(MainMenu.Current is not null, "not at the menu");
        for (var i = 0; i < 8 && FocusName() != name; i++)
        {
            await (pad ? TapPad(JoyButton.DpadDown) : Tap(Key.Down));
        }

        Require(FocusName() == name, $"focus did not reach {name} ({FocusName()})");
    }

    private async Task FocusTo(string name, params Key[] keys)
    {
        var tries = keys.Length == 0 ? [Key.Down, Key.Right, Key.Left] : keys;
        foreach (var key in tries)
        {
            for (var i = 0; i < 5 && FocusName() != name; i++)
            {
                await Tap(key);
            }
        }

        Require(FocusName() == name, $"focus did not reach {name} ({FocusName()})");
    }

    private string FocusName() => GetViewport().GuiGetFocusOwner()?.Name ?? "none";

    private SubtitleLayer? Subtitles() =>
        GetTree().CurrentScene?.FindChild("Subtitles", recursive: true, owned: false) as SubtitleLayer;

    // ---------------------------------------------------------------- input and waiting

    private void Send(InputEvent @event)
    {
        _own.Add(@event.GetInstanceId());
        Input.ParseInputEvent(@event);
    }

    private void Hold(Key key, bool down)
    {
        _down = down ? key : null;
        _downSince = Time.GetTicksMsec();
        Send(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = down });
    }

    private void HoldPad(JoyButton button, bool down) => Send(new InputEventJoypadButton { ButtonIndex = button, Pressed = down });

    /// <summary>The key (or pad button) that skips, down or up.</summary>
    private void Press(bool pad, bool down)
    {
        if (pad)
        {
            HoldPad(JoyButton.Y, down);
        }
        else
        {
            Hold(Key.Enter, down);
        }
    }

    private async Task Tap(Key key)
    {
        Hold(key, down: true);
        await Seconds(0.06);
        Hold(key, down: false);
        await Seconds(0.24);
    }

    private async Task TapPad(JoyButton button)
    {
        HoldPad(button, down: true);
        await Seconds(0.06);
        HoldPad(button, down: false);
        await Seconds(0.24);
    }

    private Task Accept(bool pad) => pad ? TapPad(JoyButton.A) : Tap(Key.Enter);

    private async Task Type(string text)
    {
        foreach (var c in text)
        {
            Send(new InputEventKey { Unicode = c, Pressed = true });
            Send(new InputEventKey { Unicode = c, Pressed = false });
            await Frame();
        }

        await Seconds(0.2);
    }

    private static void Require(bool condition, string failure)
    {
        if (!condition)
        {
            throw new DriveFailure(failure);
        }
    }

    private async Task WaitFor(Func<bool> condition, double seconds, string failure)
    {
        var started = Time.GetTicksMsec();
        while (!condition())
        {
            if (Time.GetTicksMsec() - started > seconds * 1000)
            {
                throw new DriveFailure(failure);
            }

            await Frame();
        }
    }

    private async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

    private async Task Seconds(double seconds) => await ToSignal(GetTree().CreateTimer(seconds, processAlways: true), SceneTreeTimer.SignalName.Timeout);

    private async Task Shot(string name)
    {
        if (DisplayServer.GetName() == "headless")
        {
            return;
        }

        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var path = $"{_shots}/{_part}_{name}_{SettingsService.Instance.CurrentLocale.Code}.jpg";
        var error = GetViewport().GetTexture().GetImage().SaveJpg(path, 0.92f);
        GD.Print(error == Error.Ok ? $"[flow-drive] saved {path}" : $"[flow-drive] capture failed: {error}");
    }
}
