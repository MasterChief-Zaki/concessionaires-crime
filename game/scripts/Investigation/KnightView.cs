using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Audio;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// The Knight's Errand: the forecast of his colour, the board on which the player makes him jump, the row of counters
/// that fills with every jump, the errand home in three, and the tag that says it cannot be done.
/// </summary>
public partial class KnightView : MachineView
{
    private const float Frame = 8;
    private const float Gap = 22;

    private static readonly Color Green = new("4a6350");

    /// <summary>The knight's head, facing left, in a box of one.</summary>
    private static readonly Vector2[] Head =
    [
        new(0.26f, 0.92f), new(0.80f, 0.92f), new(0.80f, 0.82f), new(0.74f, 0.74f), new(0.77f, 0.55f), new(0.73f, 0.36f), new(0.63f, 0.22f),
        new(0.52f, 0.17f), new(0.48f, 0.06f), new(0.41f, 0.17f), new(0.32f, 0.26f), new(0.25f, 0.38f), new(0.14f, 0.52f), new(0.15f, 0.62f),
        new(0.23f, 0.66f), new(0.33f, 0.58f), new(0.46f, 0.56f), new(0.43f, 0.66f), new(0.33f, 0.76f), new(0.29f, 0.82f), new(0.26f, 0.82f),
    ];

    private readonly KnightPlay _play;
    private readonly Dictionary<BoardSquare, MachinePart> _squares = [];
    private readonly Dictionary<(string Mark, string Colour), MachinePart> _marks = [];
    private readonly List<Label> _rows = [];
    private readonly MachinePart _tag = new() { Name = "Tag" };
    private readonly Control _men = new() { Name = "Knight", MouseFilter = MouseFilterEnum.Ignore };
    private readonly Label _question = Caption();
    private readonly Label _errand = Caption();
    private Tween? _jump;
    private float _air = 1;
    private bool _astray;

    public KnightView(KnightPlay play)
        : base(play, "ui.knight.again", "ui.knight.again")
    {
        Name = "KnightView";
        _play = play;
    }

    public override Control FirstControl => Play.CanWork ? _squares[_play.Knight] : _marks.First().Value;

    private float Cell => Mathf.Min((BoardHeight - 2 * Frame) / KnightMechanic.BoardSize, 100);

    private float BoardSide => KnightMechanic.BoardSize * Cell + 2 * Frame;

    /// <summary>Where the row of counters stands, down the side.</summary>
    private float Counters => BoardHeight * 0.53f;

    private IReadOnlyList<MachineMark> Asked => Machine.Machine.Marks(Play.Hand);

    /// <summary>Whether the next walk is the errand: the jumps of the forecast have been made.</summary>
    private bool ErrandNext => _play is { HasRun: true, OnErrand: false } && (_play.WalkDone || _play.Path.Count == 1);

    protected override void Build()
    {
        Board.AddChild(_question);
        Board.AddChild(_errand);
        for (var row = 0; row < KnightMechanic.BoardSize; row++)
        {
            for (var column = 0; column < KnightMechanic.BoardSize; column++)
            {
                var square = new BoardSquare(row, column);
                var part = new MachinePart { Name = $"Square_{row}_{column}", Drawing = on => DrawSquare(on, square) };
                part.Pressed += () => Jump(square);
                _squares.Add(square, part);
                Board.AddChild(part);
            }
        }

        foreach (var mark in Asked)
        {
            var row = Caption();
            _rows.Add(row);
            Board.AddChild(row);
            foreach (var colour in mark.Values)
            {
                var part = new MachinePart { Name = $"Mark_{mark.Id}_{colour}", Drawing = on => DrawMark(on, mark.Id, colour) };
                part.Pressed += () => Forecast(mark.Id, colour);
                _marks.Add((mark.Id, colour), part);
                Board.AddChild(part);
            }
        }

        Handle.Drawing = DrawAgain;
        _tag.Drawing = DrawTag;
        _tag.Pressed += TurnTag;
        Board.AddChild(_tag);
        _men.Draw += DrawKnight;
        Board.AddChild(_men);
    }

    public override void TakeOver(HandView before)
    {
        base.TakeOver(before);
        _astray = before is KnightView { _astray: true };
    }

    public override void PlayEnding()
    {
        _jump?.Kill();
        _air = 1;
        base.PlayEnding();
    }

    protected override string Status(bool early) =>
        _astray && !_play.WalkDone ? Tr("ui.knight.how")
        : !Play.CanWork ? Tr("ui.knight.start")
        : _play.OnErrand ? Tr(_play.WalkDone ? "ui.knight.errand_done" : "ui.knight.errand_go")
        : _play.WalkDone ? Tr("ui.knight.shown")
        : Tr("ui.knight.jump").Replace("{0}", Number(_play.Jumps), System.StringComparison.Ordinal);

    protected override string HandleKey() => ErrandNext ? "ui.knight.errand" : "ui.knight.again";

    protected override void Update()
    {
        _question.Text = Tr("ui.knight.question");
        _errand.Text = Tr("ui.knight.errand_question");
        for (var i = 0; i < _rows.Count; i++)
        {
            _rows[i].Text = Tr("ui.knight.after").Replace("{0}", Number(int.Parse(Asked[i].Id, System.Globalization.CultureInfo.InvariantCulture)), System.StringComparison.Ordinal);
        }

        foreach (var ((_, colour), part) in _marks)
        {
            part.SetText(Tr("ui.knight." + colour));
        }

        _tag.SetText(Tr("ui.knight.tag"), _play.TagHangs ? "text" : "ink");
    }

    protected override void Arrange()
    {
        var top = (BoardHeight - BoardSide) / 2;
        foreach (var (square, part) in _squares)
        {
            // The board stays as it is built in either direction; only its side of the paper changes.
            part.Size = new Vector2(Cell, Cell);
            part.Position = new Vector2(Mirror(0, BoardSide) + Frame + square.Column * Cell, top + Frame + square.Row * Cell);
        }

        var x = BoardSide + Gap;
        var width = Board.Size.X - x;
        var height = _rows.Count > 1 ? 52f : 76f;
        var captions = new List<(Label, Rect2)> { (_question, Room(x, 0, width, 64)), (_errand, Room(x, BoardHeight * 0.64f, width, 60)) };
        for (var i = 0; i < _rows.Count; i++)
        {
            var y = 68 + i * (height + 4);
            captions.Add((_rows[i], Room(x, y, 96, height)));
            for (var c = 0; c < 2; c++)
            {
                var part = _marks[(Asked[i].Id, Asked[i].Values[c])];
                var wide = (width - 102) / 2;
                Lay(part, x + 100 + c * (wide + 2), y, wide, height);
                part.SetRoom(new Rect2(48, 4, wide - 56, height - 8), QuestionType);
            }
        }

        MachinePart.FitTogether(captions, QuestionType);
        Lay(Handle, x, BoardHeight - 142, width, 66);
        Handle.SetRoom(new Rect2(58, 4, width - 68, 58), QuestionType);
        Lay(_tag, x, BoardHeight - 68, width, 66);
        _tag.SetRoom(new Rect2(54, 9, width - 74, 48), QuestionType);
        MachinePart.FitTogether([.. _marks.Values, Handle, _tag], QuestionType);
        _men.Size = Board.Size;
        _men.Position = Vector2.Zero;
        LinkParts();
    }

    protected override void Paint()
    {
        var ink = UiTheme.Palette("ink");
        var box = new Rect2(Mirror(0, BoardSide), (BoardHeight - BoardSide) / 2, BoardSide, BoardSide);
        Board.DrawRect(box.Grow(-Frame / 2), ink, false, Frame);

        // The counters: one for the start and one for each jump, filled as he makes them.
        var x = BoardSide + Gap;
        var step = (Board.Size.X - x) / (_play.Jumps + 1);
        var font = UiTheme.Shared.GetFont("font", "OptionLabel");
        for (var i = 0; i <= _play.Jumps; i++)
        {
            var at = new Vector2(Mirror(x + (i + 0.5f) * step), Counters);
            if (i < _play.Path.Count)
            {
                DrawCounter(Board, at, 20, _play.Path[i].IsIvory);
            }
            else
            {
                Board.DrawArc(at, 19, 0, Mathf.Tau, 14, ink with { A = 0.35f }, 2, true);
            }

            Board.DrawString(font, at + new Vector2(-step / 2, 46), Number(i), HorizontalAlignment.Center, step, 22, ink);
            if (!_play.OnErrand && Play.PlaceOf(i.ToString(System.Globalization.CultureInfo.InvariantCulture)) is { } colour)
            {
                // The forecast stands over its counter.
                Board.DrawArc(at, 25, 0, Mathf.Tau, 32, UiTheme.Palette("accent"), 3, true);
                DrawCounter(Board, at + new Vector2(0, -42), 10, colour == KnightMechanic.Ivory);
            }
        }
    }

    /// <summary>Restarts the walk, or sends him home once the forecast's jumps are made.</summary>
    protected override void Press()
    {
        if (Play.Settled)
        {
            return;
        }

        if (!Play.CanWork)
        {
            Refuse();
            return;
        }

        if (ErrandNext)
        {
            _play.SendHome();
        }
        else
        {
            _play.Restart();
        }

        _astray = false;
        _jump?.Kill();
        _air = 1;
        Sound(HandlingSound.Metal);
        Rest();
        _squares[_play.Knight].GrabFocus();
    }

    private static Label Caption()
    {
        var label = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            ClipText = true,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            TextDirection = TextDirection.Auto,
            MouseFilter = MouseFilterEnum.Ignore,
            ThemeTypeVariation = "OptionLabel",
        };
        label.AddThemeColorOverride("font_color", UiTheme.Palette("ink"));
        return label;
    }

    /// <summary>A counter: ivory is a plain ring, green is filled and has a lozenge in it.</summary>
    private static void DrawCounter(CanvasItem on, Vector2 at, float radius, bool ivory)
    {
        on.DrawCircle(at, radius, ivory ? UiTheme.Palette("text") : Green, true, -1, true);
        on.DrawArc(at, radius, 0, Mathf.Tau, 32, UiTheme.Palette("ink"), 3, true);
        if (!ivory)
        {
            DrawLozenge(on, at, radius * 0.5f);
        }
    }

    private static void DrawLozenge(CanvasItem on, Vector2 at, float size) => on.DrawColoredPolygon(
        [at + new Vector2(0, -size), at + new Vector2(size, 0), at + new Vector2(0, size), at + new Vector2(-size, 0)], UiTheme.Palette("text"));

    private Rect2 Room(float x, float y, float width, float height) => new(Mirror(x, width), y, width, height);

    private Vector2 Centre(BoardSquare square) => _squares[square].Position + new Vector2(Cell, Cell) / 2;

    private void Forecast(string mark, string colour)
    {
        if (!Play.Settled)
        {
            _astray = false;
            Play.Put(mark, colour);
            Changed();
            if (Play.CanWork)
            {
                _squares[_play.Knight].GrabFocus();
            }
        }
    }

    private void TurnTag()
    {
        _play.TurnTag();
        Sound(HandlingSound.Paper);
        Refresh();
    }

    private void Jump(BoardSquare to)
    {
        if (Play.Settled || _play.WalkDone)
        {
            return;
        }

        if (!Play.CanWork)
        {
            Refuse();
            return;
        }

        _astray = !_play.Jump(to);
        Rest();
        if (_astray)
        {
            return;
        }

        Sound(HandlingSound.Lid);
        _jump?.Kill();
        _air = 1;
        if (!UiTheme.ReducedMotion)
        {
            _air = 0;
            _jump = CreateTween();
            _jump.TweenMethod(Callable.From<float>(a =>
            {
                _air = a;
                _men.QueueRedraw();
            }), 0f, 1f, 0.38).SetTrans(Tween.TransitionType.Sine);
        }

        if (_play.WalkDone)
        {
            Handle.GrabFocus();
        }
    }

    private void DrawSquare(MachinePart on, BoardSquare square)
    {
        var box = new Rect2(Vector2.Zero, on.Size);
        on.DrawRect(box, square.IsIvory ? UiTheme.Palette("text") : Green);
        if (!square.IsIvory)
        {
            DrawLozenge(on, new Vector2(12, 12), 6);
        }

        if (square == KnightMechanic.Home)
        {
            // His home: a frame of its own.
            on.DrawRect(box.Grow(-8), UiTheme.Palette("ink"), false, 2);
        }

        if (_play.Legal.Contains(square))
        {
            // Where he may jump: a ring with a dot, larger under the mouse.
            var centre = on.Size / 2;
            on.DrawCircle(centre, on.IsHovered() ? 25 : 20, UiTheme.Palette("text"), true, -1, true);
            on.DrawArc(centre, on.IsHovered() ? 25 : 20, 0, Mathf.Tau, 32, UiTheme.Palette("accent"), 4, true);
            on.DrawCircle(centre, 6, UiTheme.Palette("accent"), true, -1, true);
        }
    }

    private void DrawKnight()
    {
        var red = UiTheme.Palette("accent");
        for (var i = 1; i < _play.Path.Count; i++)
        {
            var (from, to) = (Centre(_play.Path[i - 1]), Centre(_play.Path[i]));
            to = i == _play.Path.Count - 1 ? from.Lerp(to, _air) : to;
            _men.DrawLine(from, to, red, 5, true);
            _men.DrawCircle(from, 8, red, true, -1, true);
        }

        var at = Centre(_play.Knight);
        if (_play.Path.Count > 1 && _air < 1)
        {
            at = Centre(_play.Path[^2]).Lerp(at, _air) + Vector2.Up * Mathf.Sin(_air * Mathf.Pi) * 46;
        }

        var corner = at - new Vector2(Cell, Cell) * 0.46f;
        var shape = Head.Select(p => corner + p * Cell * 0.92f).ToArray();
        _men.DrawColoredPolygon(shape, UiTheme.Palette("ink"));
        _men.DrawPolyline([.. shape, shape[0]], UiTheme.Palette("text"), 2.5f, true);
        _men.DrawCircle(corner + new Vector2(0.38f, 0.38f) * Cell * 0.92f, 3, UiTheme.Palette("text"), true, -1, true);
    }

    private void DrawMark(MachinePart on, string mark, string colour)
    {
        var chosen = Play.PlaceOf(mark) == colour;
        var box = new Rect2(Vector2.Zero, on.Size).Grow(-4);
        on.DrawRect(box, UiTheme.Palette("card").Lerp(UiTheme.Palette("text"), on.IsHovered() || chosen ? 0.9f : 0.4f));
        on.DrawRect(box, UiTheme.Palette(chosen ? "accent" : "ink"), false, chosen ? 5 : 2);
        DrawCounter(on, new Vector2(Rtl ? on.Size.X - 29 : 29, on.Size.Y / 2), 15, colour == KnightMechanic.Ivory);
    }

    /// <summary>An arrow that turns back to where it began.</summary>
    private void DrawAgain(MachinePart on)
    {
        var ink = UiTheme.Palette("ink");
        var ready = !Play.Settled && Play.CanWork && (ErrandNext || _play.Path.Count > 1);
        on.DrawRect(new Rect2(Vector2.Zero, on.Size).Grow(-4), ready ? ink : ink with { A = 0.4f }, false, 2);
        var at = new Vector2(Rtl ? on.Size.X - 34 : 34, on.Size.Y / 2);
        var colour = ready ? UiTheme.Palette("accent") : ink with { A = 0.5f };
        on.DrawArc(at, 13, -Mathf.Pi * 0.35f, Mathf.Pi * 1.35f, 24, colour, 4, true);
        on.DrawColoredPolygon([at + new Vector2(-16, -16), at + new Vector2(2, -15), at + new Vector2(-9, -2)], colour);
    }

    /// <summary>The tag: solid on its nail when it hangs, an outline while it lies ready.</summary>
    private void DrawTag(MachinePart on)
    {
        var ink = UiTheme.Palette("ink");
        var middle = on.Size.Y / 2;
        Vector2 At(float x, float y) => new(Rtl ? on.Size.X - x : x, y);
        Vector2[] shape = [At(8, middle), At(34, 7), At(on.Size.X - 8, 7), At(on.Size.X - 8, on.Size.Y - 7), At(34, on.Size.Y - 7)];
        on.DrawColoredPolygon(shape, _play.TagHangs ? UiTheme.Palette("accent") : UiTheme.Palette("card").Darkened(0.08f));
        on.DrawPolyline([.. shape, shape[0]], ink, _play.TagHangs ? 4 : 2, true);
        on.DrawCircle(At(32, middle), 7, UiTheme.Palette("card"), true, -1, true);
        on.DrawCircle(At(32, middle), 7, ink, false, 2, true);
        if (_play.TagHangs)
        {
            // The nail through its eye.
            on.DrawCircle(At(32, middle), 4, ink, true, -1, true);
            on.DrawLine(At(32, middle), At(32, 1), ink, 3, true);
        }
    }

    /// <summary>The board is a grid; beyond its side lie the marks, the button and the tag.</summary>
    private void LinkParts()
    {
        const int last = KnightMechanic.BoardSize - 1;
        var marks = Asked.Select(m => m.Values.Select(v => _marks[(m.Id, v)]).ToArray()).ToArray();
        foreach (var (square, part) in _squares)
        {
            // The board is not mirrored, so its sides are named as they lie.
            var aside = square.Row == last ? _tag : square.Row == last - 1 ? Handle : marks[Mathf.Min(square.Row, marks.Length - 1)][0];
            Control Beside(int column) => column is < 0 or > last ? aside : _squares[square with { Column = column }];
            var (left, right) = (Beside(square.Column - 1), Beside(square.Column + 1));
            left = square.Column == 0 && !Rtl ? part : left;
            right = square.Column == last && Rtl ? part : right;
            Link(part, _squares[square with { Row = Mathf.Max(0, square.Row - 1) }], _squares[square with { Row = Mathf.Min(last, square.Row + 1) }], Rtl ? right : left, Rtl ? left : right);
        }

        MachinePart Edge(int row) => _squares[new BoardSquare(row, Rtl ? 0 : last)];
        for (var i = 0; i < marks.Length; i++)
        {
            for (var c = 0; c < 2; c++)
            {
                Link(marks[i][c], marks[Mathf.Max(0, i - 1)][c], i + 1 < marks.Length ? marks[i + 1][c] : Handle, c == 0 ? Edge(i) : marks[i][0], marks[i][1]);
            }
        }

        Link(Handle, marks[^1][0], _tag, Edge(last - 1), Handle);
        Link(_tag, Handle, null, Edge(last), _tag);
    }
}
