using System;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// <c>--machines-only[=rods,knight,arm,taps,valves,shadows,records,drum,star]</c> lays the sample hands of each machine into the Game Development case and
/// plays them: the latched handle, a forecast by mouse, keys and pad, the machine run twice, which must not open the
/// evidence, and the written answer, which must; <c>--reduced-motion</c> steps through the still pictures
/// and <c>--easier</c> takes the easier machine once it is offered. Each <c>--hand-repeat=LOCALE</c> plays them all again in that language.
/// </summary>
public partial class InvestigationTestDriver
{
    private const string MachineSlot = "slot1";
    private const string MachinesFlag = "--machines-only";

    private static bool MachinesOnly => OS.GetCmdlineUserArgs().Any(a => a.StartsWith(MachinesFlag, StringComparison.Ordinal));

    private async Task MachinesDrive(string killer)
    {
        Require(_offlineCase == "game-development", $"{MachinesFlag} needs the Game Development case");
        const string repeat = "--hand-repeat=";
        var args = OS.GetCmdlineUserArgs();
        var named = args.First(a => a.StartsWith(MachinesFlag, StringComparison.Ordinal)).Split('=');
        var machines = named.Length > 1 ? named[1].Split(',') : HandMechanics.All.OfType<MachineMechanic>().Select(m => m.Id).ToArray();
        SettingsService.Instance.Update(s => s.WithReducedMotion(args.Contains("--reduced-motion")));
        foreach (var locale in args.Where(a => a.StartsWith(repeat, StringComparison.Ordinal)).Select(a => a[repeat.Length..]).Prepend(_locale))
        {
            _locale = locale;
            SettingsService.Instance.Update(s => s.WithLocale(_locale));
            foreach (var machine in machines)
            {
                TutorialCaseLoader.Sample = machine;
                CaseGenerationService.Instance.StartTutorial(_offlineCase, killerId: killer);
                Require(GetTree().ReloadCurrentScene() == Error.Ok, "could not reopen the investigation");
                await WaitFor(() => InvestigationScene.Current is { Session: not null, Desk: not null } next
                    && next != _scene && next.IsNodeReady(), 40, "the next paper did not open");
                _scene = InvestigationScene.Current!;
                await Seconds(2);
                await SolveSlot(MachineSlot, first: true);
            }
        }

        TutorialCaseLoader.Sample = null;
        Require(AgentModels.NetworkRequests == 0, "playing the machines made a network request");
    }

    private async Task PlayTheMachine()
    {
        var session = _scene.Session!;
        var answer = (TextEdit)GetViewport().GuiGetFocusOwner();
        var camera = _scene.CloseUp.Camera.GlobalTransform;
        await KeyPresses.Send(this, "padx");
        var play = (MachinePlay)_scene.Desk!.Hand(MachineSlot)!;
        var view = _scene.PuzzlePanel.FindChildren("*", owned: false).OfType<MachineView>().Last(v => !v.IsQueuedForDeletion());
        Require(view.IsVisibleInTree() && view.FirstControl.HasFocus(), "X did not bring up the machine");
        Require(answer.IsVisibleInTree() && answer.Editable, "the answer sheet did not stay open");
        Require(Named<Label>("QuestionText").Text == play.Hand.Turn, "the question is not the machine's turn");
        await Click(Named<Control>("Handle"));
        Require(!play.HasRun && view.Progress == 0, "the handle was not latched before a forecast");
        CheckMachine(view);

        if (OS.GetCmdlineUserArgs().Contains("--easier"))
        {
            (play, view) = await TakeEasierMachine(play);
        }

        switch (view)
        {
            case RodsView:
                await PlayRods(play, view);
                break;
            case KnightView:
                await PlayKnight((KnightPlay)play, view);
                break;
            case ArmView:
                await PlayArm(play, view);
                break;
            case TapsView:
                await PlayTaps(play, view);
                break;
            case ValvesView:
                await PlayValves(play, view);
                break;
            case ShadowsView:
                await PlayShadows(play, view);
                break;
            case RecordsView records:
                view = await PlayRecords(play, records);
                break;
            case DrumView:
                await PlayDrum(play, view);
                break;
            case StarView:
                await PlayStar(play, view);
                break;
            default:
                throw new DriveFailure($"no drive for {view.Name}");
        }

        Require(!play.Settled && !session.Progress(MachineSlot).Solved && session.Progress(MachineSlot).Attempts == 0 && session.Evidence.Count == 0,
            "the machine opened the evidence without a written answer");
        Require(_scene.CloseUp.Camera.GlobalTransform == camera, "the machine moved the view");
        await Click(answer);
        Require(answer.HasFocus() && view.IsVisibleInTree(), "the answer box did not open beside the machine");
    }

    /// <summary>Three different runs bring the offer; its button lays out the easier machine.</summary>
    private async Task<(MachinePlay Play, MachineView View)> TakeEasierMachine(MachinePlay play)
    {
        Require(!Named<Control>("Easier").IsVisibleInTree(), "the easier machine was offered too soon");
        foreach (var run in Enumerable.Range(0, 3))
        {
            var forecast = play.Mechanic.Arrangements(play.Hand).ElementAt(play is KnightPlay ? 0 : run);
            foreach (var (id, value) in forecast.Places)
            {
                play.Put(id, value);
            }

            play.Work();
            if (play is KnightPlay knight)
            {
                knight.Restart();
                while (!knight.WalkDone)
                {
                    knight.Jump(knight.Legal[run % knight.Legal.Count]);
                }
            }
        }

        await Click(Named<Control>("Handle"));
        await Click(Named<Control>("Easier"));
        var easier = (MachinePlay)_scene.Desk!.Hand(MachineSlot)!;
        var view = _scene.PuzzlePanel.FindChildren("*", owned: false).OfType<MachineView>().Last(v => !v.IsQueuedForDeletion());
        Require(easier.Hand.Easier && easier != play && view.IsVisibleInTree() && view.FirstControl.HasFocus(), "the easier machine was not laid out");
        CheckMachine(view);
        return (easier, view);
    }

    private async Task PlayRods(MachinePlay play, MachineView view)
    {
        await Click(Named<Control>("Card_flour"));
        await Click(Named<Control>("Card_oven"));
        Require(play.PlaceOf("oven") == RodsMechanic.Drops && play.CanWork, "the mouse did not mark a card");
        CheckMachine(view);
        await Shot("rods_forecast");
        await Click(Named<Control>("Handle"));
        await Finish(view);
        Require(Named<Control>("Card_oven").Position.Y < Named<Control>("Card_flour").Position.Y, "the oven did not hang above the flour");
        CheckMachine(view);
        await Shot("rods_ran");

        // The keys lower the rods and change a mark, the pad lifts them again.
        await KeyPresses.Send(this, $"enter,{Back},enter");
        Require(view.Progress == 0, "a new mark did not lower the rods");
        var forecast = play.Arrangement.Signature;
        await Pad(Ahead, JoyButton.A);
        await Finish(view);
        Require(forecast == play.Arrangement.Signature, "lifting the rods changed the forecast");
    }

    private async Task PlayKnight(KnightPlay play, MachineView view)
    {
        await Click(Named<Control>("Square_2_1"));
        Require(play.Path.Count == 1, "the knight jumped before the forecast");
        foreach (var mark in play.Machine.Marks(play.Hand))
        {
            await Click(Named<Control>($"Mark_{mark.Id}_ivory"));
        }

        Require(play.CanWork && play.Legal.Count == 4, "the mouse did not mark the colour");
        await Click(Named<Control>("Square_3_2"));
        Require(play.Path.Count == 1, "the knight walked instead of jumping");
        await Click(Named<Control>("Square_2_1"));
        await Seconds(0.5);
        CheckMachine(view);
        await Shot("knight_forecast");

        // The keys from 2,1 to 0,2, then the pad to 2,3: the board is never mirrored. The mouse makes the rest.
        await KeyPresses.Send(this, "up,up,right,enter");
        Require(play.Knight == new BoardSquare(0, 2), $"the keys did not jump ({play.Knight})");
        await Pad(JoyButton.DpadDown, JoyButton.DpadDown, JoyButton.DpadRight, JoyButton.A);
        Require(play.Knight == new BoardSquare(2, 3), $"the pad did not jump ({play.Knight})");
        while (!play.WalkDone)
        {
            await Click(Named<Control>($"Square_{play.Legal[0].Row}_{play.Legal[0].Column}"));
        }

        await Seconds(0.5);
        Require(play.HasRun && play.Knight.IsIvory == play.Hand.Easier && Named<Control>("Handle").HasFocus(), "the walk did not end on its colour");
        CheckMachine(view);
        await Shot("knight_ran");

        await Pad(JoyButton.A);
        Require(play is { OnErrand: true, Path.Count: 1 }, "the pad did not send him home");
        while (!play.WalkDone)
        {
            await Click(Named<Control>($"Square_{play.Legal[^1].Row}_{play.Legal[^1].Column}"));
        }

        await KeyPresses.Send(this, "down,enter");
        await Seconds(0.5);
        Require(play.TagHangs && play.Knight != KnightMechanic.Home, "the keys did not hang the tag");
        CheckMachine(view);
        await Shot("knight_errand");
    }

    private async Task PlayArm(MachinePlay play, MachineView view)
    {
        await Click(Named<Control>("Pivot_20"));
        await Click(Named<Control>("Rule_load"));
        Require(play.PlaceOf(ArmMechanic.Pivot) == "20" && play.PlaceOf(ArmMechanic.Load) is "8" or "12", "the mouse did not set the pivot and the first mark");

        // The middle of the rule lies between two marks: the keys go down to its foot and count from there.
        await KeyPresses.Send(this, "down,down,down,down,up,up");
        Require(play.PlaceOf(ArmMechanic.Load) == "8", "the keys did not move the mark");

        // Along the pivot's places to the rule at the other end.
        await Pad([.. Enumerable.Repeat(Ahead, play.Machine.Settings(play.Hand)[0].Values.Count + 1), JoyButton.DpadDown, JoyButton.DpadDown]);
        Require(play.PlaceOf(ArmMechanic.Push) == "8", $"the pad did not mark the push ({play.PlaceOf(ArmMechanic.Push)})");
        CheckMachine(view);
        await Shot("arm_forecast");
        await Pad(Ahead, JoyButton.A);
        await Finish(view);
        Require(play.Shown[ArmMechanic.Load] == "4" && play.Shown[ArmMechanic.Push] == "20", "the beam moved wrongly");
        CheckMachine(view);
        await Shot("arm_ran");

        await Click(Named<Control>("Pivot_60"));
        Require(view.Progress == 0, "moving the pivot did not let the beam down");
        await Click(Named<Control>("Handle"));
        await Finish(view);
        Require(play.Shown[ArmMechanic.Load] == "0", "the weak push lifted the load");
        CheckMachine(view);
    }

    private async Task PlayTaps(MachinePlay play, MachineView view)
    {
        // One press lets in two cups more, and after the most the tap is shut again.
        await Click(Named<Control>("Tap_left"));
        Require(play.PlaceOf(TapsMechanic.Left) == (play.Hand.Easier ? "6" : "0"), "the mouse did not turn the tap");
        await KeyPresses.Send(this, "enter,enter");
        Require(play.PlaceOf(TapsMechanic.Left) == "4", "the keys did not turn the tap");
        if (!play.Hand.Easier)
        {
            await Pad(Ahead, JoyButton.A, JoyButton.A);
            Require(play.PlaceOf(TapsMechanic.Right) == "4", "the pad did not turn the other tap");
        }

        await Click(Named<Control>("Scale"));
        Require(play.PlaceOf(TapsMechanic.Level) is { } mark && play.CanWork, "the mouse did not mark the scale");
        await KeyPresses.Send(this, string.Join(',', Enumerable.Repeat("down", 8).Concat(Enumerable.Repeat("up", 6))));
        Require(play.PlaceOf(TapsMechanic.Level) == "6", "the keys did not move the mark");
        CheckMachine(view);
        await Shot("taps_forecast");
        await Pad(Ahead, JoyButton.A);
        await Finish(view);
        Require(play.Shown[TapsMechanic.Level] == (play.Hand.Easier ? "4" : "8"), "the water settled wrongly");
        CheckMachine(view);
        await Shot("taps_ran");
        if (play.Hand.Easier)
        {
            return;
        }

        // Half the water, and then twice the drain.
        await Click(Named<Control>("Tap_left"));
        Require(view.Progress == 0 && play.PlaceOf(TapsMechanic.Left) == "0", "turning a tap did not empty the bowl");
        await KeyPresses.Send(this, "down,enter");
        Require(play.PlaceOf(TapsMechanic.Drain) == TapsMechanic.BothHoles, "the keys did not pull the second plug");
        CheckMachine(view);
        await Click(Named<Control>("Handle"));
        await Finish(view);
        Require(play.Shown[TapsMechanic.Level] == "2", "half the water over twice the drain settled wrongly");
        CheckMachine(view);
        await Shot("taps_again");
    }

    private async Task PlayValves(MachinePlay play, MachineView view)
    {
        // Plain glass, then with the arrow, then against it.
        await Click(Named<Control>("Valve_right"));
        Require(play.PlaceOf(ValvesMechanic.Right) == ValvesMechanic.Forward, "the mouse did not set the valve");
        if (!play.Hand.Easier)
        {
            // The ring is never mirrored: the left valve is on the left in Arabic too.
            await KeyPresses.Send(this, "left,enter,enter");
            Require(play.PlaceOf(ValvesMechanic.Left) == ValvesMechanic.Backward, "the keys did not turn the other valve");
            await Pad(JoyButton.A, JoyButton.A);
            Require(play.PlaceOf(ValvesMechanic.Left) == ValvesMechanic.Forward, "the pad did not turn the other valve");
        }

        await Click(Named<Control>("Mark_rocks"));
        Require(play.PlaceOf(ValvesMechanic.Bead) == ValvesMechanic.Rocks && play.CanWork, "the mouse did not mark a forecast");
        CheckMachine(view);
        await Shot("valves_forecast");
        await KeyPresses.Send(this, "down,down");
        await Pad(JoyButton.A);
        if (!UiTheme.ReducedMotion)
        {
            await Seconds(0.45);
            await Shot("valves_squeezed");
        }

        await Finish(view);
        Require(play.Shown[ValvesMechanic.Bead] == ValvesMechanic.Forward, "the bead went the wrong way");
        CheckMachine(view);
        await Shot("valves_ran");

        await Click(Named<Control>("Valve_right"));
        Require(view.Progress == 0 && play.PlaceOf(ValvesMechanic.Right) == ValvesMechanic.Backward, "turning a valve did not put the bead back");
        await Click(Named<Control>("Handle"));
        await Finish(view);
        Require(play.Shown[ValvesMechanic.Bead] == (play.Hand.Easier ? ValvesMechanic.Backward : ValvesMechanic.Stops), "the turned valve let the bead go on");
        CheckMachine(view);
        await Shot("valves_turned");
    }

    private async Task PlayShadows(MachinePlay play, MachineView view)
    {
        var studs = play.Machine.Marks(play.Hand).Select(m => m.Id).ToList();
        await Click(Named<Control>("Strip_" + studs[0]));
        Require(play.PlaceOf(studs[0]) is not null, "the mouse did not chalk the cloth");
        await KeyPresses.Send(this, "down,down,down,down,down,down,up");
        Require(play.PlaceOf(studs[0]) == "15", "the keys did not move the chalk mark");
        if (!play.Hand.Easier)
        {
            // The tempting guess: as much again at every step.
            await Pad(Ahead, JoyButton.DpadUp, JoyButton.DpadUp, JoyButton.DpadUp);
            Require(play.PlaceOf(studs[1]) == "20" && !play.CanWork, "the pad did not chalk the second strip");
            await KeyPresses.Send(this, $"{(Back == "left" ? "right" : "left")},up,up,up,up");
        }

        Require(play.CanWork, "the forecast is not whole");
        CheckMachine(view);
        await Shot("shadows_forecast");
        await Pad(Ahead, JoyButton.A);
        if (!UiTheme.ReducedMotion)
        {
            await Seconds(1.9);
            await Shot("shadows_half");
        }

        await Finish(view);
        Require(play.Shown[studs[^1]] == (play.Hand.Easier ? "20" : "30"), "the last shadow has the wrong height");
        CheckMachine(view);
        await Shot("shadows_ran");
        await Click(Named<Control>("Strip_" + studs[^1]));
        await KeyPresses.Send(this, "up");
        Require(view.Progress == 0, "a new mark did not put the bird back");
        CheckMachine(view);
    }

    private string Back => _locale == "ar_EG" ? "right" : "left";

    private JoyButton Ahead => _locale == "ar_EG" ? JoyButton.DpadLeft : JoyButton.DpadRight;

    /// <summary>Waits for the machine to have shown what happens; with reduced motion steps through its still pictures.</summary>
    private async Task Finish(MachineView view, double seconds = 8)
    {
        if (UiTheme.ReducedMotion)
        {
            for (var still = 2; still <= 3; still++)
            {
                Require(view.Progress is > 0 and < 1, "reduced motion did not stop at a still picture");
                await KeyPresses.Send(this, "enter");
            }
        }

        await WaitFor(() => view.Progress >= 1, seconds, "the machine did not run to its end");
        await Frames(3);
    }

    /// <summary>The cards on the screen, every part on the paper and every text whole.</summary>
    private void CheckMachine(MachineView view)
    {
        var cards = Named<Control>("Cards");
        Require(GetViewport().GetVisibleRect().Encloses(cards.GetGlobalRect()) && cards.Size.Y <= 842, $"the cards overflow in {_locale}: {cards.GetGlobalRect()}");
        var paper = Named<Control>("Document").GetGlobalRect();
        var types = view.FindChildren("*", owned: false).OfType<Label>().Where(l => l.ClipText && l.Text.Length > 0 && l.IsVisibleInTree()).Select(l => l.GetThemeFontSize("font_size")).ToList();
        GD.Print($"[test-drive] type {view.Name} {_locale}: {types.Min()} to {types.Max()}, question {HandView.QuestionType}, board {Named<Control>("Board").Size}");
        foreach (var part in view.FindChildren("*", owned: false).OfType<Control>().Where(c => c is MachinePart or Label && c.IsVisibleInTree()))
        {
            Require(paper.Encloses(part.GetGlobalRect()), $"{part.Name} lies off the paper in {_locale}: {part.GetGlobalRect()} on {paper}");
            if (part is Label { ClipText: true } label)
            {
                var needed = label.GetThemeFont("font").GetMultilineStringSize(label.Text, HorizontalAlignment.Center, label.Size.X, label.GetThemeFontSize("font_size"));
                Require(needed.X <= label.Size.X + 1 && needed.Y <= label.Size.Y + 1, $"\"{label.Text}\" does not fit in {_locale}: {needed} on {label.Size}");
            }
        }
    }
}
