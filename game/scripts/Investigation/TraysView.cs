using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// The Two Trays: two cards lie in each tray, the open ones straddle the gap between them. Choose a card, choose a
/// tray; peg the card you doubt most; shut the lids. They come down flush or ride up, and say no more.
/// </summary>
public partial class TraysView : BoardHandView
{
    private const float LidRoom = 40;
    private const float ShownHeight = 50;
    private const float RowGap = 6;
    private const float Rim = 8;
    private const float OpenLid = 0.11f;
    private const float RidingLid = 0.05f;

    private readonly Dictionary<string, HandGadget> _trays = [];
    private readonly List<(HandSlip Slip, HandShown Card)> _shown = [];
    private readonly List<HandSlip> _cards = [];
    private readonly HandGadget _lid = new("ui.trays.lid") { Name = "Lid" };
    private Tween? _slide;

    public TraysView(HandPlay play)
        : base(play)
    {
        Name = "TraysView";
    }

    public override Control FirstControl => Play.Settled ? _lid : _cards.FirstOrDefault(c => Play.PlaceOf(c.Part!) is null) ?? _cards[0];

    private float Area => Board.Size.X - SideWidth - Gap;

    private float TrayWidth => Area * 0.43f;

    private float CardHeight => (BoardHeight - CardsTop - Rim - RowGap * _cards.Count) / _cards.Count;

    private static float CardsTop => LidRoom + 2 * (ShownHeight + RowGap) + RowGap;

    protected override void Build()
    {
        foreach (var tray in Play.Places)
        {
            var box = new HandGadget { Name = "Tray_" + tray, Drawing = on => DrawTray(on, tray) };
            box.Pressed += () => ChooseTray(tray);
            _trays[tray] = box;
            Board.AddChild(box);
        }

        foreach (var card in Play.Hand.Shown!)
        {
            var slip = new HandSlip { Name = "Shown_" + _shown.Count, Passive = true };
            _shown.Add((slip, card));
            Board.AddChild(slip);
            slip.Show("shown", card.Text, held: false, pegged: false);
        }

        foreach (var part in Play.Hand.Parts)
        {
            var slip = new HandSlip { Name = "Card_" + part.Id };
            slip.Pressed += () => Choose(part.Id);
            slip.FocusEntered += () => ShowClue(part.Id);
            _cards.Add(slip);
            Board.AddChild(slip);
            Show(slip, part.Id);
        }

        _lid.Pressed += WorkObject;
        _lid.Drawing = DrawHandle;
        Board.AddChild(_lid);
    }

    protected override void Arrange(float width)
    {
        foreach (var (tray, box) in _trays)
        {
            Set(box, TrayX(tray), LidRoom, TrayWidth, BoardHeight - LidRoom);
            var shown = _shown.Where(s => s.Card.Tray == tray).ToList();
            for (var i = 0; i < shown.Count; i++)
            {
                Set(shown[i].Slip, TrayX(tray) + Rim, LidRoom + RowGap + i * (ShownHeight + RowGap), TrayWidth - 2 * Rim, ShownHeight);
            }
        }

        _slide?.Kill();
        for (var i = 0; i < _cards.Count; i++)
        {
            Set(_cards[i], CardX(_cards[i]), CardY(i), TrayWidth - 2 * Rim, CardHeight);
        }

        Set(Peg, width - SideWidth, 70, SideWidth, 132);
        Set(_lid, width - SideWidth, 236, SideWidth, 132);
        OneSize([.. _cards], [.. Play.Cards.Select(c => c.Text)]);
        OneSize([.. _shown.Select(s => s.Slip)], [.. _shown.Select(s => s.Card.Text)]);
        var type = Mathf.Min(_cards[0].TypeSize!.Value, _shown[0].Slip.TypeSize!.Value);
        foreach (var slip in _cards.Concat(_shown.Select(s => s.Slip)))
        {
            slip.TypeSize = type;
        }

        var (first, second) = (_trays[TraysMechanic.First], _trays[TraysMechanic.Second]);
        for (var i = 0; i < _cards.Count; i++)
        {
            Link(_cards[i], _cards.ElementAtOrDefault(i - 1), _cards.ElementAtOrDefault(i + 1), first, second);
        }

        Link(first, null, _cards[0], first, second);
        Link(second, null, _cards[0], first, Peg);
        Link(Peg, null, _lid, second, Peg);
        Link(_lid, Peg, null, _cards[^1], _lid);
    }

    protected override void Lay()
    {
        foreach (var slip in _cards)
        {
            Show(slip, slip.Part);
        }

        Slide();
    }

    protected override (string Key, bool Red) Status() =>
        Play.Settled ? ("ui.trays.settled", true)
        : PegInHand ? ("ui.hand.peg_hint", true)
        : Held is not null ? ("ui.trays.place", false)
        : Missed ? ("ui.trays.not_settled", true)
        : !Play.IsComplete ? ("ui.trays.start", Early)
        : Play.Peg is null ? ("ui.hand.peg_hint", Early)
        : ("ui.trays.work", false);

    protected override void Moved()
    {
        foreach (var box in _trays.Values)
        {
            box.QueueRedraw();
        }

        _lid.QueueRedraw();
        base.Moved();
    }

    protected override void FocusOnward()
    {
        Control next = !Play.IsComplete ? FirstControl : Play.Peg is null ? Peg : _lid;
        next.GrabFocus();
    }

    private float TrayX(string tray) => tray == TraysMechanic.First ? 0 : Area - TrayWidth;

    /// <summary>In its tray, or across the gap between them.</summary>
    private float CardX(HandSlip slip) => (Play.PlaceOf(slip.Part!) is { } tray ? TrayX(tray) : (Area - TrayWidth) / 2) + Rim;

    private float CardY(int index) => CardsTop + index * (CardHeight + RowGap);

    private void Choose(string part)
    {
        if (Play.Settled)
        {
            return;
        }

        // A card that lies in a tray covers it: with another card in hand, a press on it means its tray.
        if (Held is { } card && card != part && !PegInHand && Play.PlaceOf(part) is { } under && under != Play.PlaceOf(card))
        {
            ChooseTray(under);
            return;
        }

        ChooseCard(part);
        if (Held == part)
        {
            _trays[Play.PlaceOf(part) == TraysMechanic.First ? TraysMechanic.Second : TraysMechanic.First].GrabFocus();
        }
    }

    private void ChooseTray(string tray)
    {
        if (Play.Settled || Held is not { } card)
        {
            return;
        }

        Put(card, tray);
        FocusOnward();
    }

    /// <summary>The cards glide to where they lie now; with Reduced motion they are simply there.</summary>
    private void Slide()
    {
        if (Board.Size.X <= 0)
        {
            return;
        }

        _slide?.Kill();
        _slide = null;
        for (var i = 0; i < _cards.Count; i++)
        {
            var to = new Vector2(Mirror(CardX(_cards[i]), _cards[i].Size.X, Board.Size.X, Rtl), CardY(i));
            if (_cards[i].Position.IsEqualApprox(to))
            {
                continue;
            }

            if (UiTheme.ReducedMotion || !IsVisibleInTree())
            {
                _cards[i].Position = to;
                continue;
            }

            _slide ??= CreateTween().SetParallel();
            _slide.TweenProperty(_cards[i], "position", to, 0.22).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        }
    }

    /// <summary>The open box, and its lid on a hinge at the outer edge. The knobs differ, so each tray has a shape of its own.</summary>
    private void DrawTray(HandGadget on, string tray)
    {
        var ink = UiTheme.Palette("ink");
        var box = new Rect2(Vector2.Zero, on.Size);
        var chosen = Held is not null && (on.HasFocus() || on.IsHovered());
        on.DrawRect(box, UiTheme.Palette("card").Darkened(chosen ? 0.2f : 0.12f));
        on.DrawPolyline([new Vector2(3, 0), new Vector2(3, box.End.Y - 3), new Vector2(box.End.X - 3, box.End.Y - 3), new Vector2(box.End.X - 3, 0)], ink, 6);

        var left = (tray == TraysMechanic.First) != Rtl;
        var angle = Travel >= 0 ? Mathf.Lerp(OpenLid, 0, Travel) : Mathf.Lerp(OpenLid, RidingLid, -Travel);
        var hinge = new Vector2(left ? 0 : box.End.X, -1);
        var along = left ? Vector2.Right.Rotated(-angle) : Vector2.Left.Rotated(angle);
        var over = new Vector2(0, -1);
        on.DrawLine(hinge, hinge + along * box.Size.X, ink, 7, true);
        var knob = hinge + along * (box.Size.X * 0.5f) + over * 9;
        if (tray == TraysMechanic.First)
        {
            on.DrawCircle(knob, 8, ink, true, -1, true);
        }
        else
        {
            on.DrawRect(new Rect2(knob - new Vector2(8, 7), new Vector2(16, 14)), ink);
        }

        if (Missed && !Play.Settled)
        {
            DrawArrow(on, hinge + along * (box.Size.X * 0.86f) + over * 25, -1);
        }
    }

    /// <summary>The lids' common handle: a bar pushed down on a post.</summary>
    private void DrawHandle(HandGadget on)
    {
        var ink = UiTheme.Palette("ink");
        var ready = Play.CanWork || Play.Settled;
        var x = on.Size.X / 2;
        var top = Mathf.Lerp(20, 44, Mathf.Abs(Travel));
        on.DrawRect(new Rect2(x - 30, 70, 60, 12), ink);
        on.DrawLine(new Vector2(x, top), new Vector2(x, 72), ink, 9);
        on.DrawLine(new Vector2(x - 24, top), new Vector2(x + 24, top), ready ? UiTheme.Palette("accent") : ink, 13);
        DrawLatch(on, new Vector2(x, 38));
    }
}
