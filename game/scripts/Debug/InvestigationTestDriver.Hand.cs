using System;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Core.Case;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// <c>--hand-only</c> plays The Run of the Game Development case, <c>--hand-only=SLOT</c> the hand of that slot and
/// <c>--hand-sample=ID</c> the puzzle laid in by that switch: misses by mouse, keys and pad, a clue, the easier hand on
/// offer, then settled, which must not open the evidence, and the written answer, which must. Each
/// <c>--hand-repeat=LOCALE</c> plays it again in that language and takes the easier hand. <c>--play-hands</c> does the
/// same with every hand of the case in the whole drive.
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
        FindHand();
        await SolveSlot(_handSlot, first: true);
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
            _handSlot = named[slot.Length..];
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
