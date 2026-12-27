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
/// <c>--hand-only</c> plays The Run of the Game Development case, <c>--hand-only=SLOT,SLOT</c> the hands of those slots and
/// <c>--hand-sample=ID</c> the puzzle laid in by that switch: misses by mouse, keys and pad, a clue, the easier hand on
/// offer, then settled, which must not open the evidence, and the written answer, which must; <c>--reduced-motion</c> too. Each
/// <c>--hand-repeat=LOCALE</c> plays it again in that language and takes the easier hand. <c>--play-hands</c> does the
/// same with every hand of the case in the whole drive. <c>--hand-resume</c> leaves two hands half played, the one of
/// slot3 and the one laid into slot1 by <c>--hand-sample</c>, saves, continues, and plays both to their end.
/// </summary>
public partial class InvestigationTestDriver
{
    private string _handSlot = "slot2";

    private bool _takeEasier;

    private static bool HandOnly => OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--hand-only", StringComparison.Ordinal));

    private static bool PlayHands => OS.GetCmdlineUserArgs().Contains("--play-hands");

    private async Task HandDrive(string killer)
    {
        Require(_offlineCase == "game-development", "--hand-only needs the Game Development case");
        SettingsService.Instance.Update(s => s.WithReducedMotion(OS.GetCmdlineUserArgs().Contains("--reduced-motion")));
        FindHand();
        await SolveSlot(_handSlot, first: true);
        foreach (var next in OS.GetCmdlineUserArgs().Where(a => a.StartsWith("--hand-only=", StringComparison.Ordinal)).SelectMany(a => a.Split('=')[1].Split(',').Skip(1)))
        {
            await SolveSlot(next, first: false);
        }

        const string repeat = "--hand-repeat=";
        foreach (var arg in OS.GetCmdlineUserArgs().Where(a => a.StartsWith(repeat, StringComparison.Ordinal)))
        {
            _locale = arg[repeat.Length..];
            _takeEasier = true;
            SettingsService.Instance.Update(s => s.WithLocale(_locale));
            CaseGenerationService.Instance.StartTutorial(_offlineCase, killerId: killer);
            Require(GetTree().ReloadCurrentScene() == Error.Ok, "could not reopen the investigation");
            await WaitFor(() => InvestigationScene.Current is { Session: not null, Desk: not null } next
                && next != _scene && next.IsNodeReady(), 40, "the next paper did not open");
            _scene = InvestigationScene.Current!;
            FindHand();
            await Seconds(2);
            await SolveSlot(_handSlot, first: true);
        }

        Require(AgentModels.NetworkRequests == 0, "playing the cards made a network request");
    }

    private void FindHand()
    {
        const string slot = "--hand-only=";
        const string sample = "--hand-sample=";
        var args = OS.GetCmdlineUserArgs();
        if (args.FirstOrDefault(a => a.StartsWith(sample, StringComparison.Ordinal)) is { } laid)
        {
            var mechanic = laid[sample.Length..].Split(':')[0];
            _handSlot = _scene.Props.Keys.First(id => _scene.Session!.CurrentHand(id)?.Mechanic == mechanic);
        }
        else if (args.FirstOrDefault(a => a.StartsWith(slot, StringComparison.Ordinal)) is { } named)
        {
            _handSlot = named[slot.Length..].Split(',')[0];
        }
    }

    private async Task HandResume(bool tutorial)
    {
        string[] slots = ["slot3", "slot1"];
        var left = new System.Collections.Generic.Dictionary<string, string>();
        foreach (var slotId in slots)
        {
            await OpenSlot(slotId);
            await KeyPresses.Send(this, "padx");
            var play = _scene.Desk!.Hand(slotId)!;
            if (play is MachinePlay machine)
            {
                foreach (var mark in machine.Machine.Settings(play.Hand).Concat(machine.Machine.Marks(play.Hand)))
                {
                    machine.Put(mark.Id, mark.Values[^1]);
                }

                await Press(OnPaper<HandView>().FirstControl, By.Mouse);
                machine.Work();
                if (machine is KnightPlay knight)
                {
                    while (!knight.WalkDone)
                    {
                        await Click(Named<Control>($"Square_{knight.Legal[0].Row}_{knight.Legal[0].Column}"));
                    }

                    await Click(Named<Control>("Tag"));
                }
            }
            else
            {
                // A miss with its clue.
                var right = Right(play);
                await Lay(play, play.Mechanic.Arrangements(play.Hand).First(a => play.Mechanic.IsComplete(play.Hand, a) && !play.Mechanic.Accepts(play.Hand, a) && Apart(a, right) > 1), By.Mouse);
                await Press(Handle(play), By.Mouse);
                Require(play.Failures == 1, "the hand to be saved was not played wrong");
            }

            await Shot($"{slotId}_left");
            left[slotId] = Signature(slotId);
            await KeyPresses.Send(this, "esc");
            await WaitFor(() => !_scene.PanelOpen, 5, $"Esc did not put {slotId} down");
        }

        await KeyPresses.Send(this, "esc");
        await WaitFor(() => _scene.Pause is not null, 5, "Esc did not put the pause card up");
        await FocusUntil(() => FocusName() == "SaveQuitButton", "focus did not reach Save and return to menu", "down");
        await KeyPresses.Send(this, "enter");
        await WaitFor(() => MainMenu.Current is not null, 20, "Save and return did not reach the menu");
        await Seconds(2.5);
        await OpenChoice(tutorial);
        await KeyPresses.Send(this, "enter");
        await WaitFor(() => InvestigationScene.Current is { Session: not null, Desk: not null } s && s != _scene && s.IsNodeReady(), 30, "Continue did not open the investigation");
        _scene = InvestigationScene.Current!;
        Require(_scene.ResumedFrom is not null, "the investigation did not resume the save");
        await Seconds(1.5);
        foreach (var slotId in slots)
        {
            Require(Signature(slotId) == left[slotId], $"{slotId} came back as {Signature(slotId)}, not {left[slotId]}");
            GD.Print($"[test-drive] {slotId} came back: {left[slotId]}");
            await OpenSlot(slotId);
            await KeyPresses.Send(this, "padx");
            await Frames(3);
            await Shot($"{slotId}_back");
            var play = _scene.Desk!.Hand(slotId)!;
            if (play is not MachinePlay)
            {
                await Lay(play, Right(play), By.Mouse);
                await Press(Handle(play), By.Mouse);
                Require(play.Settled, "the hand that came back did not settle");
            }

            await Click(Named<TextEdit>("Answer"));
            await KeyPresses.Type(this, play.Hand.TurnAnswer);
            await KeyPresses.Send(this, "ctrl+enter");
            await WaitFor(() => _scene.Session!.Progress(slotId).Solved, Patience, $"{slotId} was not solved after the save");
            await Seconds(0.7);
            await KeyPresses.Send(this, "esc");
            await WaitFor(() => !_scene.PanelOpen, 5, $"Esc did not put {slotId} down");
        }

        async Task OpenSlot(string slotId)
        {
            await Stand(_scene.Props[slotId], $"the prop of {slotId}");
            await KeyPresses.Send(this, "e");
            await WaitFor(() => _scene.PuzzlePanel.OpenSlot == slotId, 12, $"the cards of {slotId} did not come up");
            await Seconds(0.8);
        }

        string Signature(string slotId)
        {
            var play = _scene.Session!.HandInPlay(slotId)!;
            return $"{play.Arrangement.Signature} | {play.Failures} | {string.Join(',', play.Clues)} | {play.ClueOf} | {(play as MachinePlay)?.HasRun}";
        }
    }

    private async Task PlayHand(string slotId, PuzzleHand hand)
    {
        _handSlot = slotId;
        await (HandMechanics.Find(hand.Mechanic) switch
        {
            RunMechanic => PlayTheRun(),
            OwnMechanic => PlayOwnWords(),
            _ => PlayCards(),
        });
        GD.Print($"[test-drive] played {hand.Mechanic} in {slotId}, {_locale}");
    }

    /// <summary>From the open paper to the settled lift, leaving the answer box focused.</summary>
    private async Task PlayTheRun()
    {
        var desk = _scene.Desk!;
        var session = _scene.Session!;
        var answer = (TextEdit)GetViewport().GuiGetFocusOwner();
        var camera = _scene.CloseUp.Camera.GlobalTransform;
        var evidence = session.Evidence.Count;
        await KeyPresses.Type(this, "mm");
        await KeyPresses.Send(this, "padx");
        var play = desk.Hand(_handSlot)!;
        var view = OnPaper<RunView>();
        Require(view.IsVisibleInTree() && view.FirstControl.HasFocus(), "X did not bring up the cards");
        Require(answer.IsVisibleInTree() && answer.Editable && answer.Text == "mm", "the answer sheet did not stay open");
        Require(Named<Label>("QuestionText").Text == play.Hand.Turn, "the question is not the hand's turn");
        CheckCards(view);
        answer.Text = string.Empty;
        await Shot("run_unsolved");

        // Too early: the crank is latched, whatever is pressed.
        await Click(Named<Control>("Crank"));
        Require(play.Failures == 0 && !play.Settled, "the crank turned before the shelves were filled");

        // The mouse: the cards as they lie, the peg on the first, and the crank.
        foreach (var (part, place) in play.Hand.Parts.Take(play.Places.Count).Zip(play.Places).ToList())
        {
            await Click(Slip("Card_" + part.Id));
            await Click(Slip("Shelf_" + place));
            Require(play.PlaceOf(part.Id) == place, $"the mouse did not put {part.Id} on shelf {place}");
        }

        Require(!play.CanWork, "the crank was free before a card was pegged");
        await Click(Named<Control>("Peg"));
        await Click(Slip("Shelf_1"));
        Require(play.Peg == play.PartAt("1"), "the mouse did not peg the first card");
        await Click(Named<Control>("Crank"));
        await Seconds(0.9);
        var clue = play.Hand.Parts.Single(p => p.Id == play.Peg).Clue;
        Require(play.Failures == 1 && view.Travel < 0, "the wrong order did not sink the lift");
        Require(Named<Label>("Clue") is { } shown && shown.IsVisibleInTree() && shown.Text.Contains(clue, StringComparison.Ordinal), "the pegged card did not show its clue");
        CheckCards(view);
        await Shot("run_clue");

        // The keys, from the crank: the fourth card up a shelf. Then the pad: the third up one.
        var back = _locale == "ar_EG" ? "right" : "left";
        await KeyPresses.Send(this, $"{back},enter,up,enter");
        Require(Named<Control>("Crank").HasFocus(), "the keys did not lead back to the crank");
        Require(!Named<Control>("Easier").IsVisibleInTree(), "the easier hand was offered too soon");
        await KeyPresses.Send(this, "enter");
        Require(play.Failures == 2, "the keys did not play a second order");
        await Pad(_locale == "ar_EG" ? JoyButton.DpadRight : JoyButton.DpadLeft, JoyButton.DpadUp, JoyButton.A, JoyButton.DpadUp, JoyButton.A, JoyButton.A);
        Require(play.Failures == 3, $"the pad did not play a third order ({play.Failures})");
        Require(play.OffersEasier && Named<Control>("Easier").IsVisibleInTree(), "three misses did not offer the easier hand");
        await Seconds(0.8);
        CheckCards(view);
        await Shot("run_offer");

        if (_takeEasier)
        {
            desk.SaveDraft(_handSlot, "mm");
            await Click(Named<Control>("Easier"));
            play = desk.Hand(_handSlot)!;
            view = OnPaper<RunView>();
            Require(session.Progress(_handSlot) is { Version: PuzzleVersion.Remedial, Attempts: 0 } && view.IsVisibleInTree(), "the easier hand was not laid out");
            Require(answer.Text == "mm", "taking the easier hand lost the draft");
        }

        // Settled: the right order by mouse, the crank by pad.
        var right = play.Mechanic.Arrangements(play.Hand).First(a => play.Mechanic.Accepts(play.Hand, a));
        foreach (var (part, place) in right.Places.OrderBy(p => p.Value, StringComparer.Ordinal))
        {
            if (play.PlaceOf(part) == place)
            {
                continue;
            }

            await Click(Slip(play.PlaceOf(part) is { } from ? "Shelf_" + from : "Card_" + part));
            await Click(Slip("Shelf_" + place));
        }

        if (play.Peg is null)
        {
            await Click(Named<Control>("Peg"));
            await Click(Slip("Shelf_2"));
        }

        Require(Named<Control>("Crank").HasFocus() || play.CanWork, "the crank stayed latched");
        Named<Control>("Crank").GrabFocus();
        await Pad(JoyButton.A);
        await Seconds(1.4);
        Require(play.Settled && view.Travel > 0.99f, "the right order did not settle");
        Require(!session.Progress(_handSlot).Solved && session.Progress(_handSlot).Attempts == 0 && session.Evidence.Count == evidence,
            "the settled lift opened the evidence without a written answer");
        CheckCards(view);
        await Shot("run_settled");
        Require(_scene.CloseUp.Camera.GlobalTransform == camera, "the cards moved the view");

        await Click(answer);
        Require(answer.HasFocus() && view.IsVisibleInTree(), "the answer box did not open beside the cards");
        answer.Text = string.Empty;
    }

    private T OnPaper<T>()
        where T : HandView =>
        _scene.PuzzlePanel.FindChildren("*", owned: false).OfType<T>().Last(v => !v.IsQueuedForDeletion());

    private HandSlip Slip(string name) => Named<HandSlip>(name);

    /// <summary>A control of the open puzzle by name; the hand laid out last wins.</summary>
    private T Named<T>(string name)
        where T : Control =>
        _scene.PuzzlePanel.FindChildren(name, owned: false).OfType<T>().LastOrDefault(c => !c.IsQueuedForDeletion())
        ?? throw new DriveFailure($"no {name} on the puzzle");

    /// <summary>Both cards on the screen, every text inside its slip, and nothing pushed out of the paper.</summary>
    private void CheckCards(HandView view)
    {
        var cards = Named<Control>("Cards");
        Require(GetViewport().GetVisibleRect().Encloses(cards.GetGlobalRect()), $"the cards overflow in {_locale}: {cards.GetGlobalRect()}");
        Require(cards.Size.Y <= 842, $"the cards grew to {cards.Size.Y} in {_locale}");
        foreach (var slip in view.FindChildren("*", owned: false).OfType<HandSlip>().Where(s => s.Part is not null))
        {
            Require(slip.TextFits, $"the text of {slip.Part} does not fit in {_locale}: {slip.TextRect} on {slip.Size}");
        }

        // No card lies over another, not even one that has dropped.
        var slips = view.FindChildren("*", owned: false).OfType<HandSlip>().Where(s => s.Part is not null && s.IsVisibleInTree()).ToList();
        foreach (var (one, other) in slips.SelectMany((s, i) => slips.Skip(i + 1).Select(o => (s, o))))
        {
            Require(Geometry2D.IntersectPolygons(Outline(one), Outline(other)).Count == 0, $"{one.Name} lies over {other.Name} in {_locale}");
        }

        GD.Print($"[test-drive] type {view.Name} {_locale}: {slips.Min(s => s.TextType)}, question {HandView.QuestionType}, board {Named<Control>("Board").Size}");

        foreach (var label in view.FindChildren("*", owned: false).OfType<Label>().Where(l => l.ClipText && l.Text.Length > 0 && l.IsVisibleInTree()))
        {
            var type = label.GetThemeFontSize("font_size");
            Require(type >= 17, $"\"{label.Text}\" is set too small in {_locale}: {type}");
        }

        static Vector2[] Outline(HandSlip slip)
        {
            var box = new Rect2(Vector2.Zero, slip.Size).Grow(-3);
            var at = slip.GetGlobalTransform();
            return [at * box.Position, at * new Vector2(box.End.X, box.Position.Y), at * box.End, at * new Vector2(box.Position.X, box.End.Y)];
        }
    }

    private async Task Pad(params JoyButton[] buttons)
    {
        foreach (var button in buttons)
        {
            Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = true });
            Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = false });
            await Frames(3);
        }
    }

    /// <summary>A click in the middle of a control, let through the drive's hover shield as <see cref="TryLever"/> does.</summary>
    private async Task Click(Control on)
    {
        var at = on.GetGlobalRect().GetCenter();
        var shield = (Control)GetTree().Root.FindChild("MouseShield", owned: false);
        shield.MouseFilter = Control.MouseFilterEnum.Ignore;
        GetViewport().PushInput(DriveMouseGuard.Mark(new InputEventMouseMotion { Position = at, GlobalPosition = at }), true);
        foreach (var pressed in new[] { true, false })
        {
            GetViewport().PushInput(DriveMouseGuard.Mark(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = pressed }), true);
        }

        shield.MouseFilter = Control.MouseFilterEnum.Pass;
        await Frames(3);
    }
}
