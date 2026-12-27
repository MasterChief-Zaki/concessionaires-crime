using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// In Your Own Words: the player's own accepted sentences on the table, and a panel in as many pieces as it takes
/// cards. There is nothing to work: an accepted answer joins the pieces into one painted panel; one that falls short
/// pushes them apart and names a card that still has something to say.
/// </summary>
public partial class OwnView : BoardHandView
{
    private const float Apart = 16;
    private const float Pushed = 30;
    private const float PaintWidth = 128;
    private const float CardGap = 10;

    private readonly List<HandSlip> _table = [];
    private readonly List<(Control Piece, HandSlip Slip)> _panel = [];
    private readonly LineEdit _line = new()
    {
        Name = "OwnLine",
        MaxLength = PuzzleHand.MaxText,
        PlaceholderText = "ui.own.line",
        Visible = false,
    };

    private readonly Label _how = new()
    {
        Name = "OwnHow",
        Text = "ui.own.open",
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        HorizontalAlignment = HorizontalAlignment.Center,
        MouseFilter = MouseFilterEnum.Ignore,
        Visible = false,
    };

    private string? _writing;

    public OwnView(HandPlay play)
        : base(play)
    {
        Name = "OwnView";
    }

    public override Control FirstControl => _table.FirstOrDefault(s => s.Part is not null) ?? _panel[0].Slip;

    private float TableWidth => (Board.Size.X - 2 * Gap) * 0.42f;

    private Vector2 PieceSize => new(Board.Size.X - TableWidth - 4 * Gap, (BoardHeight - 2 * Pushed) / _panel.Count);

    public override void _Ready()
    {
        base._Ready();
        _line.AddThemeFontOverride("font", UiTheme.Shared.GetFont("font", "OptionLabel"));
        _line.AddThemeFontSizeOverride("font_size", UiTheme.Shared.GetFontSize("font_size", "OptionLabel"));
        _line.AddThemeColorOverride("font_color", UiTheme.Palette("ink"));
        _line.AddThemeColorOverride("font_placeholder_color", UiTheme.Palette("ink") with { A = 0.55f });
        _line.AddThemeColorOverride("caret_color", UiTheme.Palette("ink"));
        foreach (var state in new[] { "normal", "focus" })
        {
            _line.AddThemeStyleboxOverride(state, PanelKit.Slip(16, 6));
        }

        PanelType.Reading(_how, -1);
        _how.AddThemeColorOverride("font_color", UiTheme.Palette("ink"));
        Foot.AddChild(_how);
        Foot.AddChild(_line);
        Foot.MoveChild(_how, 0);
        Foot.MoveChild(_line, 1);
        Offer(null);
        _line.TextChanged += Write;
        _line.TextSubmitted += _ => BackToCard();
        _line.GuiInput += e =>
        {
            // A field being written in keeps the arrows for its caret, but it has only one line.
            if (e.IsActionPressed("ui_up"))
            {
                BackToCard();
                _line.AcceptEvent();
            }
        };
    }

    public override void AnswerFellShort()
    {
        Missed = true;
        Refresh();
        MoveAfresh(-1);
    }

    protected override void Build()
    {
        foreach (var part in Play.Hand.Parts)
        {
            var slip = new HandSlip { Name = "Card_" + part.Id, Pencilled = Play.Hand.Open.Contains(part.Id) };
            slip.Pressed += () => ChooseOnTable(part.Id);
            slip.FocusEntered += () => Offer(part.Id);
            _table.Add(slip);
            Board.AddChild(slip);
        }

        foreach (var place in Play.Places)
        {
            var piece = new Control { Name = "Piece_" + place, ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
            var slip = new HandSlip { Name = "Shelf_" + place, Place = place };
            slip.Pressed += () => ChoosePlace(place);
            slip.FocusEntered += () => Offer(slip.Part);
            piece.AddChild(slip);
            var index = _panel.Count;
            piece.Draw += () => DrawPiece(piece, index);
            _panel.Add((piece, slip));
            Board.AddChild(piece);
        }
    }

    protected override void Arrange(float width)
    {
        var step = Mathf.Min((BoardHeight + CardGap) / _table.Count, 130);
        for (var i = 0; i < _table.Count; i++)
        {
            Set(_table[i], 0, i * step, TableWidth, step - CardGap);
        }

        var size = PieceSize;
        foreach (var (piece, slip) in _panel)
        {
            piece.Size = size;
            slip.Size = new Vector2(size.X - PaintWidth - 20, size.Y - 20);
            slip.Position = new Vector2(Mirror(PaintWidth + 10, slip.Size.X, size.X, Rtl), 10);
        }

        FitCards();
        for (var i = 0; i < _table.Count; i++)
        {
            Link(_table[i], _table.ElementAtOrDefault(i - 1), _table.ElementAtOrDefault(i + 1), _table[i], _panel[Mathf.Min(i, _panel.Count - 1)].Slip);
        }

        for (var i = 0; i < _panel.Count; i++)
        {
            Link(_panel[i].Slip, _panel.ElementAtOrDefault(i - 1).Slip, _panel.ElementAtOrDefault(i + 1).Slip, _table[i], _panel[i].Slip);
        }
    }

    protected override void Lay()
    {
        for (var i = 0; i < _table.Count; i++)
        {
            var part = Play.Hand.Parts[i].Id;
            Show(_table[i], Play.PlaceOf(part) is null ? part : null);
        }

        foreach (var (_, slip) in _panel)
        {
            slip.Pencilled = Play.PartAt(slip.Place!) is { } lying && Play.Hand.Open.Contains(lying);
            Show(slip, Play.PartAt(slip.Place!));
        }
    }

    protected override (string Key, bool Red) Status() =>
        Play.Settled ? ("ui.own.joined", true)
        : Held is not null ? ("ui.own.place", false)
        : Missed ? (Play.ClueOf is null ? "ui.own.apart" : "ui.own.apart_card", true)
        : !Play.IsComplete ? (_panel.Count > 2 ? "ui.own.start" : "ui.own.start_two", false)
        : ("ui.own.write", false);

    /// <summary>The pieces: apart at rest, joined when settled, pushed out of line when the answer fell short.</summary>
    protected override void Moved()
    {
        var size = PieceSize;
        var gap = Travel >= 0 ? Mathf.Lerp(Apart, 0, Travel) : Mathf.Lerp(Apart, Pushed, -Travel);
        var aside = Travel >= 0 ? Mathf.Lerp(8, 0, Travel) : Mathf.Lerp(8, 2 * Gap, -Travel);
        var top = (BoardHeight - _panel.Count * size.Y - (_panel.Count - 1) * gap) / 2;
        for (var i = 0; i < _panel.Count; i++)
        {
            var x = TableWidth + 2 * Gap + (i % 2 == 0 ? 0 : aside);
            _panel[i].Piece.Position = new Vector2(Mirror(x, size.X, Board.Size.X, Rtl), top + i * (size.Y + gap));
            _panel[i].Piece.QueueRedraw();
        }

        base.Moved();
    }

    protected override void FocusOnward()
    {
        if (!Play.IsComplete)
        {
            FirstControl.GrabFocus();
        }
    }

    /// <summary>The player's sentences have no clue of their own; what shows here is the card a miss named.</summary>
    protected override void ShowClue(string? part) => base.ShowClue(Play.ClueOf);

    protected override float FootHeight(float width) => Mathf.Max(
        base.FootHeight(width) + (Play.Hand.Open.Count > 0 ? _line.GetCombinedMinimumSize().Y : 0),
        Play.Hand.Open.Count > 0 ? SlipHeight(_how, [Tr(_how.Text)], width) : 0);

    /// <summary>
    /// A card of an idea still open shows its title and a pencil: with the focus on it, or with the card in hand, the
    /// player may write a line of their own on it.
    /// </summary>
    private void Offer(string? part)
    {
        _writing = new[] { part, Held }.FirstOrDefault(p => p is not null && Play.Hand.Open.Contains(p) && !Play.Settled);
        _line.Visible = _writing is not null;
        _how.Visible = _writing is null && Play.Hand.Open.Count > 0 && Play.ClueOf is null && !Play.Settled;
        _line.Text = _writing is not null ? Play.Lines.GetValueOrDefault(_writing, string.Empty) : string.Empty;
        if (part is not null && _table.Find(s => s.Part == part) is { } card)
        {
            // The outward arrow leads from an open card to its line, and Up leads back.
            var aside = _writing is null ? card : (Control)_line;
            Link(card, _table.ElementAtOrDefault(_table.IndexOf(card) - 1), _table.ElementAtOrDefault(_table.IndexOf(card) + 1),
                aside, _panel[Mathf.Min(_table.IndexOf(card), _panel.Count - 1)].Slip);
            Link(_line, card, null, _line, _line);
        }

        // From the panel the way down leads to the line of the card in hand.
        var last = _panel[^1].Slip;
        last.FocusNeighborBottom = _writing is null ? new NodePath() : last.GetPathTo(_line);
    }

    private void Write(string text)
    {
        if (_writing is not null)
        {
            Play.Write(_writing, text);
            Lay();
            FitCards();
        }
    }

    /// <summary>Back to the board: to the place waiting for the card in hand, or to the card itself.</summary>
    private void BackToCard() =>
        (Held is not null ? _panel.Select(p => p.Slip).FirstOrDefault(s => s.Part is null)
            : _table.Concat(_panel.Select(p => p.Slip)).FirstOrDefault(s => s.Part is not null && s.Part == _writing))?.GrabFocus();

    private void FitCards() => OneSize(([.. _table, .. _panel.Select(p => p.Slip)], [.. Play.Cards.Select(c => Play.TextOf(c.Id))]));

    private void ChooseOnTable(string part)
    {
        if (Play.Settled)
        {
            return;
        }

        if (Play.PlaceOf(part) is not null)
        {
            if (Held is { } back && Play.PlaceOf(back) is not null)
            {
                Put(back, null);
            }

            return;
        }

        ChooseCard(part);
        if (Held == part)
        {
            (_panel.Select(p => p.Slip).FirstOrDefault(s => s.Part is null) ?? _panel[0].Slip).GrabFocus();
        }
    }

    private void ChoosePlace(string place)
    {
        if (Play.Settled)
        {
            return;
        }

        if (Held is { } card && Play.PlaceOf(card) != place)
        {
            Put(card, place);
            Offer(card);
            FocusOnward();
        }
        else if (Play.PartAt(place) is { } lying)
        {
            ChooseCard(lying);
        }
    }

    /// <summary>One piece of the painting, a palm by the water under the sun: a pale drawing until the panel joins, then in full colour.</summary>
    private void DrawPiece(Control piece, int index)
    {
        var ink = UiTheme.Palette("ink");
        var red = UiTheme.Palette("accent");
        var whole = PieceSize.Y * _panel.Count;
        var left = Mirror(0, PaintWidth, piece.Size.X, Rtl);
        var full = Mathf.Lerp(0.3f, 1, Mathf.Max(0, Travel));
        piece.DrawRect(new Rect2(Vector2.Zero, piece.Size), UiTheme.Palette("card").Darkened(0.12f));

        // Drawn whole on every piece, moved up by the pieces above it; the piece clips the rest.
        piece.DrawSetTransform(new Vector2(left, -index * PieceSize.Y));
        piece.DrawRect(new Rect2(0, 0, PaintWidth, whole), UiTheme.Palette("text"));
        piece.DrawCircle(new Vector2(36, 44), 24, red with { A = full }, true, -1, true);
        var crown = new Vector2(78, whole * 0.3f);
        var foot = new Vector2(62, whole * 0.86f);
        piece.DrawRect(new Rect2(0, whole * 0.86f, PaintWidth, whole * 0.14f), ink with { A = full });
        for (var i = 0; i < 3; i++)
        {
            var y = whole * 0.9f + i * 14;
            piece.DrawLine(new Vector2(12 + i * 14, y), new Vector2(74 + i * 14, y), UiTheme.Palette("text") with { A = full }, 3);
        }

        piece.DrawPolyline([crown, crown.Lerp(foot, 0.5f) + new Vector2(9, 0), foot], ink with { A = full }, 11, true);
        for (var i = 0; i < 7; i++)
        {
            var out_ = Vector2.Left.Rotated(Mathf.Pi * i / 6);
            var tip = crown + out_ * 46 + new Vector2(0, 24);
            piece.DrawPolyline([crown, crown + out_ * 30 + new Vector2(0, -6), tip], ink with { A = full }, 6, true);
        }

        foreach (var side in new[] { -1, 1 })
        {
            piece.DrawCircle(crown + new Vector2(side * 8, 14), 6, red with { A = full }, true, -1, true);
        }

        piece.DrawSetTransform(Vector2.Zero);
        piece.DrawRect(new Rect2(left, 0, PaintWidth, piece.Size.Y), ink, false, 3);
        piece.DrawRect(new Rect2(Vector2.Zero, piece.Size).Grow(-2), ink, false, 5);
    }
}
