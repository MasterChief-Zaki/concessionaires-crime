using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Audio;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Localization;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// The Run: the cards on the table, the book lift with a shelf for each step, the crimson peg and the crank. Choose a
/// card, choose a shelf; peg the card you doubt most; turn the crank. The lift climbs or sinks, and says no more.
/// Laid out by hand and mirrored for Arabic, so the lift can travel in its shaft.
/// </summary>
public partial class RunView : HandView
{
    private const float BoardHeight = 476;
    private const float CardHeight = 72;
    private const float CardStep = 79;
    private const float ShelfStep = 78;
    private const float SideWidth = 104;
    private const float NumberWidth = 32;
    private const float Gap = 16;
    private const float Frame = 9;

    private readonly List<HandSlip> _table = [];
    private readonly List<HandSlip> _shelves = [];
    private readonly Control _board = new() { Name = "Board", CustomMinimumSize = new Vector2(0, BoardHeight), MouseFilter = MouseFilterEnum.Ignore };
    private readonly Control _lift = new() { Name = "Lift", MouseFilter = MouseFilterEnum.Ignore };
    private readonly Gadget _peg = new("ui.hand.peg") { Name = "Peg" };
    private readonly Gadget _crank = new("ui.run.crank") { Name = "Crank" };
    private readonly Label _status = new()
    {
        Name = "HandStatus",
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        CustomMinimumSize = new Vector2(0, 76),
        VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center,
        AutoTranslateMode = AutoTranslateModeEnum.Disabled,
        MouseFilter = MouseFilterEnum.Ignore,
    };

    private readonly Label _clue = new()
    {
        Name = "Clue",
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        AutoTranslateMode = AutoTranslateModeEnum.Disabled,
        TextDirection = TextDirection.Auto,
        MouseFilter = MouseFilterEnum.Ignore,
    };

    private readonly PanelContainer _slip = new() { Name = "ClueSlip", MouseFilter = MouseFilterEnum.Ignore };
    private readonly CardButton _easier = new("ui.hand.easier") { Name = "Easier", SizeFlagsHorizontal = SizeFlags.ShrinkCenter, Visible = false };

    private Tween? _motion;
    private string? _held;
    private bool _pegInHand;
    private bool _missed;
    private bool _early;
    private float _travel;
    private float _turn;

    public RunView(HandPlay play)
        : base(play)
    {
        Name = "RunView";
        _missed = play.ClueOf is not null;
    }

    public override Control FirstControl => Play.Settled ? _crank : _table.FirstOrDefault(s => s.Part is not null) ?? _table[0];

    /// <summary>Where the lift stands in its shaft: 0 where it waits, 1 at the gallery, -1 sunk.</summary>
    internal float Travel => _travel;

    private Vector2 LiftSize => new(_board.Size.X - TableWidth - SideWidth - NumberWidth - 3 * Gap, Play.Places.Count * ShelfStep + 2 * Frame);

    private float TableWidth => (_board.Size.X - SideWidth - NumberWidth - 3 * Gap) / 2;

    private float Slack => BoardHeight - LiftSize.Y;

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", 6);
        PanelType.Reading(_status, -2);
        AddChild(_status);
        AddChild(_board);
        _board.Draw += DrawShaft;
        _board.Resized += Arrange;
        _board.AddChild(_lift);
        _lift.Draw += DrawLift;
        foreach (var part in Play.Hand.Parts)
        {
            var slip = new HandSlip { Name = "Card_" + part.Id };
            slip.Pressed += () => ChooseOnTable(part.Id);
            slip.FocusEntered += () => ShowClue(part.Id);
            _table.Add(slip);
            _board.AddChild(slip);
        }

        foreach (var place in Play.Places)
        {
            var shelf = new HandSlip { Name = "Shelf_" + place, Place = place };
            shelf.Pressed += () => ChooseShelf(place);
            shelf.FocusEntered += () => ShowClue(Play.PartAt(place));
            _shelves.Add(shelf);
            _lift.AddChild(shelf);
        }

        _board.AddChild(_peg);
        _board.AddChild(_crank);
        _peg.Pressed += TakePeg;
        _crank.Pressed += Turn;
        _peg.Drawing = DrawPegRest;
        _crank.Drawing = DrawCrank;

        AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        _slip.AddThemeStyleboxOverride("panel", PanelKit.Slip(16, 8));
        PanelType.Reading(_clue, -3);
        _clue.AddThemeColorOverride("font_color", UiTheme.Palette("ink"));
        _slip.AddChild(_clue);
        AddChild(_slip);
        AddChild(_easier);
        _easier.Pressed += TakeEasier;
        _travel = Play.Settled ? 1 : _missed ? -1 : 0;
        Refresh();
        Arrange();
    }

    public override void PlayEnding()
    {
        _held = null;
        _pegInHand = _missed = _early = false;
        Play.ShowRight();
        Refresh();
        Move(1);
    }

    private static float Mirror(float x, float width, float whole, bool rtl) => rtl ? whole - x - width : x;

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
            if (_held is { } back && Play.PlaceOf(back) is not null)
            {
                Put(back, null);
                OnTable(back).GrabFocus();
            }

            return;
        }

        ChooseCard(part);
        if (_held == part)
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

        if (_held is { } card && !_pegInHand)
        {
            if (Play.PlaceOf(card) == place)
            {
                _held = null;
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

    /// <summary>The peg goes on the card, or the card is taken in hand, or let go again.</summary>
    private void ChooseCard(string part)
    {
        Sound(HandlingSound.Paper);
        if (_pegInHand)
        {
            _pegInHand = false;
            Play.PutPeg(part);
            Refresh();
            if (Play.CanWork)
            {
                _crank.GrabFocus();
            }

            return;
        }

        _held = _held == part ? null : part;
        Refresh();
    }

    private void Put(string part, string? place)
    {
        Sound(HandlingSound.Paper);
        _held = null;
        _missed = _early = false;
        Play.Put(part, place);
        Refresh();
        Move(0);
    }

    /// <summary>The next thing to do takes the focus, so keys and pad need no walk back across the board.</summary>
    private void FocusOnward()
    {
        Control next = !Play.IsComplete ? _table.First(s => s.Part is not null) : Play.Peg is null ? _peg : _crank;
        next.GrabFocus();
    }

    private void TakePeg()
    {
        if (Play.Settled)
        {
            return;
        }

        Sound(HandlingSound.Metal);
        _held = null;
        _pegInHand = !_pegInHand;
        Refresh();
        if (_pegInHand)
        {
            _shelves[0].GrabFocus();
        }
    }

    private void Turn()
    {
        if (Play.Settled)
        {
            return;
        }

        _held = null;
        _pegInHand = false;
        if (!Play.CanWork)
        {
            // Latched: the line above says, in red, what is still missing.
            _early = true;
            Refresh();
            return;
        }

        Sound(HandlingSound.Metal);
        var settled = Play.Work();
        _missed = !settled;
        Refresh();
        Move(settled ? 1 : -1);
        if (settled)
        {
            UiSounds.Stamp();
        }
        else
        {
            Sound(HandlingSound.Lid);
        }
    }

    private void Move(float to)
    {
        _motion?.Kill();
        if (Mathf.IsEqualApprox(_travel, to))
        {
            return;
        }

        if (UiTheme.ReducedMotion || !IsInsideTree())
        {
            SetTravel(to);
            return;
        }

        _motion = CreateTween();
        _motion.TweenMethod(Callable.From<float>(SetTravel), _travel, to, to > 0 ? 1.1 : 0.6)
            .SetTrans(to < 0 ? Tween.TransitionType.Bounce : Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
    }

    private void SetTravel(float travel)
    {
        _turn += (travel - _travel) * Mathf.Tau;
        _travel = travel;
        PlaceLift();
        _crank.QueueRedraw();
    }

    private void Refresh()
    {
        foreach (var slip in _table)
        {
            var part = Play.Hand.Parts[_table.IndexOf(slip)];
            Lay(slip, Play.PlaceOf(part.Id) is null ? part.Id : null);
        }

        foreach (var shelf in _shelves)
        {
            Lay(shelf, Play.PartAt(shelf.Place!));
        }

        var (key, red) = Play.Settled ? ("ui.run.settled", true)
            : _pegInHand ? ("ui.hand.peg_hint", true)
            : _held is not null ? ("ui.run.place", false)
            : _missed ? ("ui.run.not_settled", true)
            : !Play.IsComplete ? (Play.Hand.Stray is null ? "ui.run.start_easier" : "ui.run.start", _early)
            : Play.Peg is null ? ("ui.hand.peg_hint", _early)
            : ("ui.run.turn", false);
        _status.Text = Tr(key);
        _status.AddThemeColorOverride("font_color", UiTheme.Palette(red ? "accent" : "ink"));
        ShowClue(Play.ClueOf);
        _easier.Visible = Play.OffersEasier;
        _peg.QueueRedraw();
        _crank.QueueRedraw();

        void Lay(HandSlip slip, string? part) =>
            slip.Show(part, part is null ? string.Empty : Play.Hand.TextOf(part), part is not null && part == _held, part is not null && part == Play.Peg && !_pegInHand);
    }

    /// <summary>A clue once read stays on its card: it shows again whenever that card has the focus.</summary>
    private void ShowClue(string? part)
    {
        var card = Play.Hand.Parts.FirstOrDefault(p => p.Id == part && Play.Clues.Contains(p.Clue))
            ?? Play.Hand.Parts.FirstOrDefault(p => p.Id == Play.ClueOf);
        _slip.Visible = card is not null;
        _clue.Text = card is null ? string.Empty : $"{card.Text}\n{card.Clue}";
    }

    private void Arrange()
    {
        var whole = _board.Size.X;
        if (whole <= 0)
        {
            return;
        }

        var rtl = IsLayoutRtl();
        var top = (BoardHeight - (_table.Count * CardStep - (CardStep - CardHeight))) / 2;
        for (var i = 0; i < _table.Count; i++)
        {
            _table[i].Size = new Vector2(TableWidth, CardHeight);
            _table[i].Position = new Vector2(Mirror(0, TableWidth, whole, rtl), top + i * CardStep);
        }

        _lift.Size = LiftSize;
        for (var i = 0; i < _shelves.Count; i++)
        {
            _shelves[i].Size = new Vector2(LiftSize.X - 2 * Frame, ShelfStep - 6);
            _shelves[i].Position = new Vector2(Frame, Frame + i * ShelfStep);
        }

        foreach (var (gadget, y) in new[] { (_peg, 70f), (_crank, 236f) })
        {
            gadget.Size = new Vector2(SideWidth, 132);
            gadget.Position = new Vector2(Mirror(whole - SideWidth, SideWidth, whole, rtl), y);
        }

        PlaceLift();
        LinkFocus(rtl);
    }

    private void PlaceLift()
    {
        var x = TableWidth + Gap + NumberWidth;
        _lift.Position = new Vector2(Mirror(x, LiftSize.X, _board.Size.X, IsLayoutRtl()), Slack / 2 * (1 - _travel));
        _board.QueueRedraw();
        _lift.QueueRedraw();
    }

    /// <summary>Arrows and the pad's cross stay on the board: cards, shelves, then the peg over the crank.</summary>
    private void LinkFocus(bool rtl)
    {
        for (var i = 0; i < _table.Count; i++)
        {
            Link(_table[i], _table[Math.Max(0, i - 1)], i + 1 < _table.Count ? _table[i + 1] : null, _table[i], _shelves[Math.Min(i, _shelves.Count - 1)]);
        }

        for (var i = 0; i < _shelves.Count; i++)
        {
            Link(_shelves[i], _shelves[Math.Max(0, i - 1)], i + 1 < _shelves.Count ? _shelves[i + 1] : null, _table[i], i < 2 ? _peg : _crank);
        }

        Link(_peg, _peg, _crank, _shelves[0], _peg);
        Link(_crank, _peg, null, _shelves[Math.Min(3, _shelves.Count - 1)], _crank);

        void Link(Control from, Control up, Control? down, Control before, Control after)
        {
            from.FocusNeighborTop = from.GetPathTo(up);
            from.FocusNeighborBottom = down is null ? new NodePath() : from.GetPathTo(down);
            from.FocusNeighborLeft = from.GetPathTo(rtl ? after : before);
            from.FocusNeighborRight = from.GetPathTo(rtl ? before : after);
        }
    }

    private void DrawShaft()
    {
        var ink = UiTheme.Palette("ink");
        var rtl = IsLayoutRtl();
        var lift = new Rect2(_lift.Position, LiftSize);
        var middle = lift.GetCenter().X;
        _board.DrawRect(new Rect2(lift.Position.X - 4, 0, lift.Size.X + 8, BoardHeight), ink with { A = 0.1f });

        // The gallery's sill, which the lift comes level with, and the rope.
        _board.DrawLine(new Vector2(lift.Position.X - 12, 1), new Vector2(lift.End.X + 12, 1), ink, 4);
        _board.DrawLine(new Vector2(middle, 0), new Vector2(middle, lift.Position.Y), ink, 4);
        if (_missed || Play.Settled)
        {
            // Which way it went, in the end of the shaft it left: an arrow up below it, or an arrow down beside the rope.
            var up = Play.Settled ? -1 : 1;
            var tip = new Vector2(Play.Settled ? middle : middle + 34, Play.Settled ? BoardHeight - 28 : 33);
            _board.DrawColoredPolygon([tip, tip + new Vector2(-15, -20 * up), tip + new Vector2(15, -20 * up)], UiTheme.Palette("accent"));
        }

        var font = UiTheme.Shared.GetFont("font", "OptionLabel");
        for (var i = 0; i < _shelves.Count; i++)
        {
            var x = Mirror(TableWidth + Gap, NumberWidth, _board.Size.X, rtl);
            var baseline = lift.Position.Y + Frame + (i + 0.5f) * ShelfStep + 7;
            _board.DrawString(font, new Vector2(x, baseline), NumberFormat.Integer(i + 1, SettingsService.Instance.CurrentLocale), HorizontalAlignment.Center, NumberWidth - 6, 25, ink);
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

    /// <summary>The peg in its rest; an empty ring while it sits on a card; held high while it is in hand.</summary>
    private void DrawPegRest(Gadget on)
    {
        var centre = new Vector2(on.Size.X / 2, 34);
        if (_pegInHand || Play.Peg is null)
        {
            HandSlip.DrawPeg(on, centre + (_pegInHand ? new Vector2(0, -8) : Vector2.Zero), 1.5f);
        }
        else
        {
            on.DrawArc(centre + new Vector2(0, 14), 11, 0, Mathf.Tau, 24, UiTheme.Palette("ink"), 3, true);
        }
    }

    private void DrawCrank(Gadget on)
    {
        var ink = UiTheme.Palette("ink");
        var red = UiTheme.Palette("accent");
        var ready = Play.CanWork || Play.Settled;
        var hub = new Vector2(on.Size.X / 2, 50);
        var arm = Vector2.Right.Rotated(_turn - 0.5f) * 32;
        on.DrawCircle(hub, 28, UiTheme.Palette("card").Darkened(0.12f), true, -1, true);
        on.DrawCircle(hub, 28, ink, false, 4, true);
        on.DrawLine(hub, hub + arm, ink, 8, true);
        on.DrawCircle(hub, 7, ink, true, -1, true);
        on.DrawCircle(hub + arm, 9, ready ? red : ink, true, -1, true);
        if (!ready)
        {
            // The latch across the wheel until every shelf is filled and a card is pegged.
            on.DrawLine(hub + new Vector2(-32, 18), hub + new Vector2(32, 18), ink, 7);
        }
    }

    /// <summary>The peg's rest or the crank: a drawing over its name.</summary>
    private sealed partial class Gadget : BaseButton
    {
        private readonly string _key;

        public Gadget(string key)
        {
            _key = key;
        }

        public Gadget()
            : this(string.Empty)
        {
        }

        public Action<Gadget>? Drawing { get; set; }

        public override void _Ready()
        {
            FocusMode = FocusModeEnum.All;
            MouseDefaultCursorShape = CursorShape.PointingHand;
            FocusEntered += QueueRedraw;
            FocusExited += QueueRedraw;
            var name = new Label
            {
                Text = _key,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            PanelType.Reading(name, -5);
            AddChild(name);
            name.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            name.OffsetBottom = -8;
        }

        public override void _Draw()
        {
            if (HasFocus())
            {
                var red = UiTheme.Palette("accent");
                DrawRect(new Rect2(Vector2.Zero, Size).Grow(-2), red, false, 3);
                DrawColoredPolygon([Vector2.Zero, new Vector2(17, 0), new Vector2(0, 17)], red);
            }

            Drawing?.Invoke(this);
        }
    }
}
