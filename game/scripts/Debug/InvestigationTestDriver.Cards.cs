using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>The other card puzzles for <c>--hand-only</c> and <c>--play-hands</c>: any hand, by mouse, keys and pad.</summary>
public partial class InvestigationTestDriver
{
    private enum By
    {
        Mouse,
        Keys,
        Pad,
    }

    /// <summary>Three misses and a settled hand for the puzzles whose object is worked, leaving the answer box focused.</summary>
    private async Task PlayCards()
    {
        var desk = _scene.Desk!;
        var session = _scene.Session!;
        var camera = _scene.CloseUp.Camera.GlobalTransform;
        var evidence = session.Evidence.Count;
        var (answer, view) = await TurnToCards();
        var play = desk.Hand(_handSlot)!;
        var name = play.Hand.Mechanic;
        await Shot(name + "_unsolved");

        // Too early: the handle is latched, whatever is pressed.
        await Click(Handle(play));
        Require(play.Failures == 0 && !play.Settled, $"{name} worked before every card had its place");

        var right = Right(play);
        var wrong = play.Mechanic.Arrangements(play.Hand).Where(a => play.Mechanic.IsComplete(play.Hand, a) && !play.Mechanic.Accepts(play.Hand, a))
            .OrderBy(a => Apart(a, right)).Take(3).ToList();
        for (var i = 0; i < wrong.Count; i++)
        {
            var by = (By)i;
            await Lay(play, wrong[i], by);
            Require(play.CanWork, $"{by} left {name} latched");
            await Press(Handle(play), by);
            Require(play.Failures == i + 1, $"{by} did not play a wrong hand of {name}");
            Require(!UiTheme.ReducedMotion || view.Travel <= -1, "the object moved in spite of Reduced motion");
            await Seconds(0.9);
            Require(view.Travel < 0, $"{name} did not answer the wrong hand");
            var clue = play.Cards.Single(c => c.Id == play.ClueOf).Clue;
            Require(Named<Label>("Clue") is { } shown && shown.IsVisibleInTree() && shown.Text.Contains(clue, StringComparison.Ordinal), $"{name} did not show the clue of {play.ClueOf}");
            Require(Named<Control>("Easier").IsVisibleInTree() == (i == 2), $"{name} offers the easier hand at the wrong time ({i + 1})");
            CheckCards(view);
            await Shot(i == 0 ? name + "_clue" : $"{name}_miss{i + 1}");
        }

        if (_takeEasier)
        {
            desk.SaveDraft(_handSlot, "mm");
            await Click(Named<Control>("Easier"));
            play = desk.Hand(_handSlot)!;
            view = OnPaper<BoardHandView>();
            Require(session.Progress(_handSlot) is { Version: PuzzleVersion.Remedial, Attempts: 0 } && view.IsVisibleInTree(), "the easier hand was not laid out");
            Require(answer.Text == "mm", "taking the easier hand lost the draft");
            right = Right(play);
        }

        await Lay(play, right, By.Mouse);
        await Press(Handle(play), By.Pad);
        await Seconds(1.4);
        Require(play.Settled && view.Travel > 0.99f, $"the right hand of {name} did not settle");
        Require(!session.Progress(_handSlot).Solved && session.Progress(_handSlot).Attempts == 0 && session.Evidence.Count == evidence,
            $"{name} opened the evidence without a written answer");
        CheckCards(view);
        await Shot(name + "_settled");
        Require(_scene.CloseUp.Camera.GlobalTransform == camera, "the cards moved the view");
        await Click(answer);
        Require(answer.HasFocus() && view.IsVisibleInTree(), "the answer box did not open beside the cards");
        answer.Text = string.Empty;
    }

    /// <summary>In Your Own Words has nothing to work: cards that do not help and an answer that falls short, then cards that do.</summary>
    private async Task PlayOwnWords()
    {
        var session = _scene.Session!;
        var evidence = session.Evidence.Count;
        var (answer, view) = await TurnToCards();
        var play = _scene.Desk!.Hand(_handSlot)!;
        await Shot("own_unsolved");
        if (play.Hand.Open.Count > 0)
        {
            // An idea still open takes a line of the player's own.
            var open = play.Hand.Open[0];
            Require(Named<Control>("OwnHow").IsVisibleInTree() || Named<Control>("OwnLine").IsVisibleInTree(), "nothing says how to write on an open card");
            await Click(Named<Control>("Card_" + open));
            await Click(Named<Control>("OwnLine"));
            await KeyPresses.Type(this, "mm");
            Require(play.TextOf(open).EndsWith(": mm", StringComparison.Ordinal), "the line was not written on the card");
            await Shot("own_line");
            await KeyPresses.Send(this, "enter");
            Require(GetViewport().GuiGetFocusOwner() is HandSlip { Part: null }, "Enter did not lead back to the panel");
            await Click(Named<Control>("Card_" + open));
        }

        var useful = play.Hand.Uses!;
        var cards = play.Cards.Select(c => c.Id).OrderBy(id => useful.Contains(id) ? 1 : 0).ToList();
        for (var i = 0; i < play.Places.Count; i++)
        {
            await Press(Slip("Card_" + cards[i]), By.Keys);
            await Press(Slip("Shelf_" + play.Places[i]), i == 0 ? By.Mouse : By.Pad);
            Require(play.PlaceOf(cards[i]) == play.Places[i], $"{cards[i]} was not laid in the panel");
        }

        Require(!play.CanWork && !play.Settled, "the panel answered without a written answer");
        CheckCards(view);
        await Click(answer);
        answer.Text = string.Empty;
        await KeyPresses.Type(this, "mm");
        await KeyPresses.Send(this, "ctrl+enter");
        await WaitFor(() => session.Progress(_handSlot).Attempts == 1 && OnPaper<BoardHandView>().Travel < 0, Patience, "the panel did not come apart when the answer fell short");
        await Seconds(0.8);

        // The answer may have turned the slot to its easier hand.
        view = OnPaper<BoardHandView>();
        play = _scene.Desk!.Hand(_handSlot)!;
        useful = play.Hand.Uses!;
        Require(!session.Progress(_handSlot).Solved && session.Evidence.Count == evidence, "an answer that fell short opened the evidence");
        Require(view.IsVisibleInTree(), "the cards were turned away when the answer fell short");
        Require(play.ClueOf is { } named && useful.Contains(named) && play.PlaceOf(named) is null, $"the panel did not name a card left out ({play.ClueOf})");
        Require(Named<Label>("Clue") is { Text.Length: > 0 } clue && clue.IsVisibleInTree(), "the named card does not show");
        CheckCards(view);
        await Shot("own_clue");
        await Click(answer);
        answer.Text = string.Empty;
    }

    /// <summary>X turns the paper and leaves the answer sheet open.</summary>
    private async Task<(TextEdit Answer, BoardHandView View)> TurnToCards()
    {
        var answer = (TextEdit)GetViewport().GuiGetFocusOwner();
        await KeyPresses.Type(this, "mm");
        await KeyPresses.Send(this, "padx");
        var view = OnPaper<BoardHandView>();
        Require(view.IsVisibleInTree() && view.FirstControl.HasFocus(), "X did not bring up the cards");
        Require(answer.IsVisibleInTree() && answer.Editable && answer.Text == "mm", "the answer sheet did not stay open");
        Require(Named<Label>("QuestionText").Text == _scene.Desk!.Hand(_handSlot)!.Hand.Turn, "the question is not the hand's turn");
        CheckCards(view);
        answer.Text = string.Empty;
        return (answer, view);
    }

    private static HandArrangement Right(HandPlay play) =>
        play.Mechanic.Arrangements(play.Hand).First(a => play.Mechanic.Accepts(play.Hand, a));

    private static int Apart(HandArrangement a, HandArrangement b) =>
        a.Places.Keys.Union(b.Places.Keys).Count(k => a.Places.GetValueOrDefault(k) != b.Places.GetValueOrDefault(k));

    private Control Handle(HandPlay play) => Named<Control>(play.Mechanic switch
    {
        TraysMechanic => "Lid",
        SlatsMechanic => "Release",
        _ => "Handle",
    });

    /// <summary>Brings the cards as they lie to <paramref name="wanted"/>, through the controls alone.</summary>
    private async Task Lay(HandPlay play, HandArrangement wanted, By by)
    {
        if (play.Mechanic is SlatsMechanic)
        {
            var repair = wanted.Places.Single(p => p.Value == SlatsMechanic.Hung).Key;
            var slat = wanted.Places.Single(p => p.Value == SlatsMechanic.Out).Key;
            if (play.PlaceOf(repair) != SlatsMechanic.Hung || play.PlaceOf(slat) != SlatsMechanic.Out)
            {
                await Press(play.PartAt(SlatsMechanic.Hung) == repair ? Slip("Slat_" + play.PartAt(SlatsMechanic.Out)) : Slip("Repair_" + repair), by);
                await Press(Slip("Slat_" + slat), by);
            }

            foreach (var part in play.Hand.Parts.Where(p => p.Id != slat))
            {
                if ((play.PlaceOf(part.Id) == SlatsMechanic.Falling) != (wanted.Places.GetValueOrDefault(part.Id) == SlatsMechanic.Falling))
                {
                    await Press(Slip("Slat_" + part.Id), by);
                }
            }
        }
        else
        {
            foreach (var (part, place) in wanted.Places.Where(p => play.PlaceOf(p.Key) != p.Value).ToList())
            {
                if (play.Mechanic is MarksMechanic)
                {
                    await Press(Named<Control>($"Mark_{part}_{place}"), by);
                }
                else
                {
                    await Press(Slip("Card_" + part), by);
                    await Press(Named<Control>("Tray_" + place), by);
                }
            }
        }

        foreach (var (part, place) in wanted.Places)
        {
            Require(play.PlaceOf(part) == place, $"{by} did not put {part} on {place}");
        }

        if (play.Mechanic.UsesPeg && play.Peg is null)
        {
            await Press(Named<Control>("Peg"), by);
            await Press(Slip("Card_" + wanted.Places.Keys.First()), by);
            Require(play.Peg is not null, $"{by} did not peg a card");
        }
    }

    /// <summary>Presses a control: a click, or the way there with the arrows or the cross, and Enter or A.</summary>
    private async Task Press(Control on, By by)
    {
        if (by == By.Mouse)
        {
            await Click(on);
            return;
        }

        foreach (var side in Way(GetViewport().GuiGetFocusOwner(), on))
        {
            if (by == By.Keys)
            {
                await KeyPresses.Send(this, side switch { Side.Left => "left", Side.Right => "right", Side.Top => "up", _ => "down" });
            }
            else
            {
                await Pad(side switch { Side.Left => JoyButton.DpadLeft, Side.Right => JoyButton.DpadRight, Side.Top => JoyButton.DpadUp, _ => JoyButton.DpadDown });
            }
        }

        Require(on.HasFocus(), $"{by} did not reach {on.Name}");
        if (by == By.Keys)
        {
            await KeyPresses.Send(this, "enter");
        }
        else
        {
            await Pad(JoyButton.A);
        }
    }

    /// <summary>The shortest way over the focus links, so a control no key can reach fails the drive.</summary>
    private static List<Side> Way(Control from, Control to)
    {
        var ways = new Dictionary<Control, List<Side>> { [from] = [] };
        var next = new Queue<Control>([from]);
        while (next.TryDequeue(out var at))
        {
            if (at == to)
            {
                return ways[at];
            }

            foreach (var side in Enum.GetValues<Side>())
            {
                if (at.FindValidFocusNeighbor(side) is { } neighbour && ways.TryAdd(neighbour, [.. ways[at], side]))
                {
                    next.Enqueue(neighbour);
                }
            }
        }

        throw new DriveFailure($"no keys lead from {from.Name} to {to.Name}");
    }
}
