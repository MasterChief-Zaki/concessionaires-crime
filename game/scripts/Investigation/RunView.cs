using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Localization;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// The Run: the cards on the table, the book lift with a shelf for each step, the crimson peg and the crank. Choose a
/// card, choose a shelf; peg the card you doubt most; turn the crank. The lift climbs or sinks, and says no more.
/// </summary>
public partial class RunView : BoardHandView
{
    private const float MostStep = 116;
    private const float CardGap = 7;
    private const float LiftTravel = 48;
    private const float NumberWidth = 32;
    private const float Frame = 9;

    private readonly List<HandSlip> _table = [];
    private readonly List<HandSlip> _shelves = [];
    private readonly Control _lift = new() { Name = "Lift", MouseFilter = MouseFilterEnum.Ignore };
    private readonly HandGadget _crank = new("ui.run.crank") { Name = "Crank" };

    public RunView(HandPlay play)
        : base(play)
    {
        Name = "RunView";
    }

    public override Control FirstControl => Play.Settled ? _crank : _table.FirstOrDefault(s => s.Part is not null) ?? _table[0];

    protected override Control PegTarget => _shelves[0];

    private float CardStep => Mathf.Min((BoardHeight + CardGap) / _table.Count, MostStep);

    private float ShelfStep => Mathf.Min((BoardHeight - LiftTravel - 2 * Frame) / Play.Places.Count, MostStep);

    private float TableWidth => (Board.Size.X - SideWidth - NumberWidth - 3 * Gap) / 2;

    private Vector2 LiftSize => new(Board.Size.X - TableWidth - SideWidth - NumberWidth - 3 * Gap, Play.Places.Count * ShelfStep + 2 * Frame);

    protected override void Build()
    {
        Board.Draw += DrawShaft;
        Board.AddChild(_lift);
        _lift.Draw += DrawLift;
        foreach (var part in Play.Hand.Parts)
        {
            var slip = new HandSlip { Name = "Card_" + part.Id };
            slip.Pressed += () => ChooseOnTable(part.Id);
            slip.FocusEntered += () => ShowClue(part.Id);
            _table.Add(slip);
            Board.AddChild(slip);
        }

        foreach (var place in Play.Places)
        {
            var shelf = new HandSlip { Name = "Shelf_" + place, Place = place };
            shelf.Pressed += () => ChooseShelf(place);
            shelf.FocusEntered += () => ShowClue(Play.PartAt(place));
            _shelves.Add(shelf);
            _lift.AddChild(shelf);
        }

        _crank.Pressed += WorkObject;
        _crank.Drawing = DrawCrank;
        Board.AddChild(_crank);
    }

    protected override void Arrange(float width)
    {
        var top = (BoardHeight - (_table.Count * CardStep - CardGap)) / 2;
        for (var i = 0; i < _table.Count; i++)
        {
            Set(_table[i], 0, top + i * CardStep, TableWidth, CardStep - CardGap);
        }

        _lift.Size = LiftSize;
        for (var i = 0; i < _shelves.Count; i++)
        {
            _shelves[i].Size = new Vector2(LiftSize.X - 2 * Frame, ShelfStep - 6);
            _shelves[i].Position = new Vector2(Frame, Frame + i * ShelfStep);
        }

        SetGadgets(_crank);
        OneSize(([.. _table, .. _shelves], [.. Play.Cards.Select(p => p.Text)]));

        // Arrows and the pad's cross stay on the board: cards, shelves, then the peg over the crank.
        for (var i = 0; i < _table.Count; i++)
        {
            Link(_table[i], _table.ElementAtOrDefault(i - 1), _table.ElementAtOrDefault(i + 1), _table[i], _shelves[Math.Min(i, _shelves.Count - 1)]);
        }

        for (var i = 0; i < _shelves.Count; i++)
        {
            Link(_shelves[i], _shelves.ElementAtOrDefault(i - 1), _shelves.ElementAtOrDefault(i + 1), _table[i], i < 2 ? Peg : _crank);
        }

        Link(Peg, null, _crank, _shelves[0], Peg);
        Link(_crank, Peg, null, _shelves[Math.Min(3, _shelves.Count - 1)], _crank);
    }

    protected override void Lay()
    {
        for (var i = 0; i < _table.Count; i++)
        {
            var part = Play.Hand.Parts[i].Id;
            Show(_table[i], Play.PlaceOf(part) is null ? part : null);
        }

        foreach (var shelf in _shelves)
        {
            Show(shelf, Play.PartAt(shelf.Place!));
        }
    }

    protected override (string Key, bool Red) Status() =>
        Play.Settled ? ("ui.run.settled", true)
        : PegInHand ? ("ui.hand.peg_hint", true)
        : Held is not null ? ("ui.run.place", false)
        : Missed ? ("ui.run.not_settled", true)
        : !Play.IsComplete ? (Play.Hand.Stray is null ? "ui.run.start_easier" : "ui.run.start", Early)
        : Play.Peg is null ? ("ui.hand.peg_hint", Early)
        : ("ui.run.turn", false);

    protected override void Moved()
    {
        var slack = BoardHeight - LiftSize.Y;
        _lift.Position = new Vector2(Mirror(TableWidth + Gap + NumberWidth, LiftSize.X, Board.Size.X, Rtl), slack / 2 * (1 - Travel));
        _lift.QueueRedraw();
        _crank.QueueRedraw();
        base.Moved();
    }

    protected override void FocusOnward()
    {
        Control next = !Play.IsComplete ? _table.First(s => s.Part is not null) : Play.Peg is null ? Peg : _crank;
        next.GrabFocus();
    }

    private HandSlip OnTable(string part) => _table[Play.Hand.Parts.ToList().FindIndex(p => p.Id == part)];

    private void ChooseOnTable(string part)
    {
        if (Play.Settled)
        {
            return;
        }

        if (Play.PlaceOf(part) is not null)
        {
            // Its place on the table is empty: whatever is in hand from a shelf goes back there.
            if (Held is { } back && Play.PlaceOf(back) is not null)
            {
                Put(back, null);
                OnTable(back).GrabFocus();
            }

            return;
        }

        ChooseCard(part);
        if (Held == part)
        {
            (_shelves.FirstOrDefault(s => s.Part is null) ?? _shelves[0]).GrabFocus();
        }
    }

    private void ChooseShelf(string place)
    {
        if (Play.Settled)
        {
            return;
        }

        if (Held is { } card && !PegInHand)
        {
            if (Play.PlaceOf(card) == place)
            {
                Held = null;
                Refresh();
                return;
            }

            Put(card, place);
            FocusOnward();
        }
        else if (Play.PartAt(place) is { } lying)
        {
            ChooseCard(lying);
        }
    }

    private void DrawShaft()
    {
        var ink = UiTheme.Palette("ink");
        var lift = new Rect2(_lift.Position, LiftSize);
        var middle = lift.GetCenter().X;
        Board.DrawRect(new Rect2(lift.Position.X - 4, 0, lift.Size.X + 8, BoardHeight), ink with { A = 0.1f });

        // The gallery's sill, which the lift comes level with, and the rope.
        Board.DrawLine(new Vector2(lift.Position.X - 12, 1), new Vector2(lift.End.X + 12, 1), ink, 4);
        Board.DrawLine(new Vector2(middle, 0), new Vector2(middle, lift.Position.Y), ink, 4);
        if (Missed || Play.Settled)
        {
            // Which way it went, in the end of the shaft it left: an arrow up below it, or an arrow down beside the rope.
            DrawArrow(Board, new Vector2(Play.Settled ? middle : middle + 34, Play.Settled ? BoardHeight - 28 : 33), Play.Settled ? -1 : 1);
        }

        var font = UiTheme.Shared.GetFont("font", "OptionLabel");
        for (var i = 0; i < _shelves.Count; i++)
        {
            var x = Mirror(TableWidth + Gap, NumberWidth, Board.Size.X, Rtl);
            var baseline = lift.Position.Y + Frame + (i + 0.5f) * ShelfStep + 7;
            Board.DrawString(font, new Vector2(x, baseline), NumberFormat.Integer(i + 1, SettingsService.Instance.CurrentLocale), HorizontalAlignment.Center, NumberWidth - 6, 25, ink);
        }
    }

    private void DrawLift()
    {
        var ink = UiTheme.Palette("ink");
        _lift.DrawRect(new Rect2(Vector2.Zero, _lift.Size), UiTheme.Palette("card").Darkened(0.12f));
        for (var i = 1; i < _shelves.Count; i++)
        {
            var y = Frame + i * ShelfStep - 3;
            _lift.DrawLine(new Vector2(0, y), new Vector2(_lift.Size.X, y), ink, 4);
        }

        _lift.DrawRect(new Rect2(Vector2.Zero, _lift.Size).Grow(-3), ink, false, 6);
    }

    private void DrawCrank(HandGadget on)
    {
        var ink = UiTheme.Palette("ink");
        var hub = new Vector2(on.Size.X / 2, 50);
        var arm = Vector2.Right.Rotated(Travel * Mathf.Tau - 0.5f) * 32;
        on.DrawCircle(hub, 28, UiTheme.Palette("card").Darkened(0.12f), true, -1, true);
        on.DrawCircle(hub, 28, ink, false, 4, true);
        on.DrawLine(hub, hub + arm, ink, 8, true);
        on.DrawCircle(hub, 7, ink, true, -1, true);
        on.DrawCircle(hub + arm, 9, Play.CanWork || Play.Settled ? UiTheme.Palette("accent") : ink, true, -1, true);
        DrawLatch(on, hub);
    }
}
