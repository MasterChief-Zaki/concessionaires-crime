using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// A row for each card with three marks to choose from, under the object they work: the scales of Take One Away or the
/// pull-down sheet of The Three Sheets. One press marks a card; the object answers once all are marked.
/// </summary>
public abstract partial class MarksView : BoardHandView
{
    private const float HeadHeight = 56;
    private const float LeadHeight = 34;
    private const float MostStep = 104;
    private const float CellGap = 6;

    private readonly List<(string Part, HandSlip Slip, List<MarkCell> Cells)> _rows = [];
    private readonly List<Label> _heads = [];
    private readonly Label _lead = Caption();
    private readonly HandSlip _about = new() { Name = "About", Passive = true };
    private readonly string _prefix;

    protected MarksView(HandPlay play, string prefix)
        : base(play)
    {
        _prefix = prefix;
        Handle = new HandGadget($"ui.{prefix}.work_name") { Name = "Handle" };
    }

    public override Control FirstControl =>
        Play.Settled ? Handle : Open.FirstOrDefault(r => Play.PlaceOf(r.Part) is null).Cells?[0] ?? Open.First().Cells[0];

    protected HandGadget Handle { get; }

    protected HandSlip About => _about;

    protected float Area => Board.Size.X - SideWidth - Gap;

    /// <summary>The sign of a mark: 0 a cross, 1 a half moon, 2 a ring.</summary>
    protected virtual int SignOf(string mark) => Marks.ToList().IndexOf(mark);

    /// <summary>The space the object has above the rows.</summary>
    protected abstract float Top { get; }

    /// <summary>What the three columns are read after, such as "Without it..."; null where their heads say it all.</summary>
    protected virtual string? LeadKey => null;

    /// <summary>The space the rows keep from the edges of the area.</summary>
    protected virtual float Margin => 0;

    protected IReadOnlyList<string> Marks => ((MarksMechanic)Play.Mechanic).Marks;

    /// <summary>The bounds of every card's row on the board, with its mark.</summary>
    protected IEnumerable<(Rect2 Box, string? Mark)> Rows =>
        _rows.Select(r => (new Rect2(Mirror(Margin, Area - 2 * Margin, Board.Size.X, Rtl), r.Slip.Position.Y, Area - 2 * Margin, r.Slip.Size.Y), Play.PlaceOf(r.Part)));

    private IEnumerable<(string Part, HandSlip Slip, List<MarkCell> Cells)> Open =>
        _rows.Where(r => Play.Mechanic.Fixed(Play.Hand).All(f => f.Part != r.Part));

    protected override void Build()
    {
        Board.Draw += DrawObject;
        Board.Draw += DrawLead;
        Board.AddChild(_about);
        _about.Show("about", Play.Hand.About!, held: false, pegged: false);
        foreach (var mark in Marks)
        {
            var head = Caption();
            head.Text = Tr($"ui.{_prefix}.{mark}");
            _heads.Add(head);
            Board.AddChild(head);
        }

        _lead.Name = "Lead";
        _lead.Text = LeadKey is null ? string.Empty : Tr(LeadKey);
        _lead.Visible = LeadKey is not null;
        Board.AddChild(_lead);
        foreach (var part in Play.Hand.Parts)
        {
            var given = Play.Mechanic.Fixed(Play.Hand).Any(f => f.Part == part.Id);
            var slip = new HandSlip { Name = "Card_" + part.Id, Passive = true };
            Board.AddChild(slip);
            var cells = new List<MarkCell>();
            foreach (var mark in Marks)
            {
                var cell = new MarkCell(Marks.ToList().IndexOf(mark), SignOf(mark), given) { Name = $"Mark_{part.Id}_{mark}" };
                cell.Pressed += () => Mark(part.Id, mark);
                cell.FocusEntered += () => ShowClue(part.Id);
                cells.Add(cell);
                Board.AddChild(cell);
            }

            _rows.Add((part.Id, slip, cells));
        }

        Handle.Pressed += WorkObject;
        Handle.Drawing = DrawHandle;
        Board.AddChild(Handle);
    }

    protected override void Arrange(float width)
    {
        var heads = Top + (LeadKey is null ? 0 : LeadHeight);
        var step = Mathf.Min((BoardHeight - heads - HeadHeight - Margin) / _rows.Count, MostStep);
        var inner = Area - 2 * Margin;
        var card = inner * 0.5f;
        var cell = (inner - card) / Marks.Count;
        for (var i = 0; i < _heads.Count; i++)
        {
            Set(_heads[i], Margin + card + i * cell + CellGap, heads, cell - CellGap, HeadHeight);
        }

        MachinePart.FitTogether(_heads.Select(h => (h, new Rect2(h.Position, h.Size))).ToList(), HandView.QuestionType - 2);
        Set(_lead, Margin + card + CellGap, Top, inner - card - CellGap, LeadHeight - 4);
        MachinePart.FitText(_lead, new Rect2(_lead.Position, _lead.Size), HandView.QuestionType);

        for (var row = 0; row < _rows.Count; row++)
        {
            var y = heads + HeadHeight + row * step;
            Set(_rows[row].Slip, Margin, y, card, step - CellGap);
            for (var i = 0; i < Marks.Count; i++)
            {
                Set(_rows[row].Cells[i], Margin + card + i * cell + CellGap, y, cell - CellGap, step - CellGap);
            }
        }

        SetGadgets(Handle);
        PlaceAbout();
        OneSize(([.. _rows.Select(r => r.Slip)], [.. Play.Cards.Select(c => c.Text)]), ([_about], [Play.Hand.About!]));
        var open = Open.ToList();
        for (var row = 0; row < open.Count; row++)
        {
            for (var i = 0; i < Marks.Count; i++)
            {
                var cells = open[row].Cells;
                Link(cells[i], open.ElementAtOrDefault(row - 1).Cells?[i], row + 1 < open.Count ? open[row + 1].Cells[i] : Handle,
                    cells[Math.Max(0, i - 1)], i + 1 < cells.Count ? cells[i + 1] : Handle);
            }
        }

        Link(Handle, null, null, open[open.Count / 2].Cells[^1], Handle);
    }

    /// <summary>A line under the lead, over all three columns: it belongs to each of them.</summary>
    private void DrawLead()
    {
        if (LeadKey is not null)
        {
            var y = _lead.Position.Y + _lead.Size.Y;
            Board.DrawLine(new Vector2(_lead.Position.X + 6, y), new Vector2(_lead.Position.X + _lead.Size.X - 6, y), UiTheme.Palette("ink"), 2);
        }
    }

    /// <summary>Puts the outcome's card where the object holds it.</summary>
    protected abstract void PlaceAbout();

    protected abstract void DrawObject();

    protected abstract void DrawHandle(HandGadget on);

    protected override void Lay()
    {
        foreach (var (part, slip, cells) in _rows)
        {
            Show(slip, part);
            for (var i = 0; i < cells.Count; i++)
            {
                cells[i].Chosen = Play.PlaceOf(part) == Marks[i];
            }
        }
    }

    protected override (string Key, bool Red) Status() =>
        Play.Settled ? ($"ui.{_prefix}.settled", true)
        : Missed ? ($"ui.{_prefix}.not_settled", true)
        : !Play.IsComplete ? ($"ui.{_prefix}.start", Early)
        : ($"ui.{_prefix}.work", false);

    protected override void Moved()
    {
        PlaceAbout();
        Handle.QueueRedraw();
        base.Moved();
    }

    private static Label Caption()
    {
        var label = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            ClipText = true, // else its least height is that of a column one letter wide
            AutoTranslateMode = AutoTranslateModeEnum.Disabled, // it is measured, so it must hold what it shows
            MouseFilter = MouseFilterEnum.Ignore,
            ThemeTypeVariation = "OptionLabel",
        };
        label.AddThemeColorOverride("font_color", UiTheme.Palette("ink"));
        return label;
    }

    private void Mark(string part, string mark)
    {
        if (Play.Settled || Play.PlaceOf(part) == mark)
        {
            return;
        }

        var wasOpen = Play.PlaceOf(part) is null;
        Put(part, mark);
        if (Play.IsComplete)
        {
            Handle.GrabFocus();
        }
        else if (wasOpen)
        {
            FirstControl.GrabFocus();
        }
    }
}

/// <summary>One mark on a card's row. Each mark has its own sign, drawn faint until it is chosen.</summary>
public sealed partial class MarkCell : BaseButton
{
    private readonly int _mark;
    private readonly int _sign;
    private readonly bool _given;
    private bool _chosen;

    public MarkCell(int mark, int sign, bool given)
    {
        _mark = mark;
        _sign = sign;
        _given = given;
    }

    public MarkCell()
        : this(0, 0, false)
    {
    }

    public bool Chosen
    {
        get => _chosen;
        set
        {
            _chosen = value;
            QueueRedraw();
        }
    }

    public override void _Ready()
    {
        FocusMode = _given ? FocusModeEnum.None : FocusModeEnum.All;
        MouseFilter = _given ? MouseFilterEnum.Ignore : MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;
        FocusEntered += QueueRedraw;
        FocusExited += QueueRedraw;
    }

    public override void _Draw()
    {
        var ink = UiTheme.Palette("ink");
        var red = UiTheme.Palette("accent");
        var paper = UiTheme.Palette("card").Lerp(UiTheme.Palette("text"), 0.7f);
        var box = new Rect2(Vector2.Zero, Size).Grow(-3);
        var middle = box.GetCenter();
        var fill = _mark switch { 0 => red, 1 => UiTheme.Palette("card").Darkened(0.35f), _ => paper };
        if (Chosen)
        {
            DrawRect(box, fill);
            DrawRect(box, ink, false, _given ? 6 : 3);
        }
        else
        {
            DrawRect(box, ink with { A = IsHovered() ? 0.14f : 0.05f });
            DrawRect(box, ink with { A = 0.35f }, false, 1.5f);
        }

        var sign = !Chosen ? ink with { A = 0.35f } : _mark == 2 ? ink : paper;
        var r = Mathf.Min(box.Size.Y * 0.24f, 17);
        switch (_sign)
        {
            case 0:
                DrawLine(middle - new Vector2(r, r), middle + new Vector2(r, r), sign, 5, true);
                DrawLine(middle + new Vector2(-r, r), middle + new Vector2(r, -r), sign, 5, true);
                break;
            case 1:
                DrawColoredPolygon([.. Enumerable.Range(0, 13).Select(i => middle + new Vector2(0, r / 2) + Vector2.Left.Rotated(Mathf.Pi * i / 12) * (r + 3))], sign);
                break;
            default:
                DrawArc(middle, r, 0, Mathf.Tau, 28, sign, 5, true);
                break;
        }

        if (HasFocus())
        {
            DrawRect(box.Grow(-5), Chosen && _mark == 0 ? paper : red, false, 2);
            DrawColoredPolygon([box.Position, box.Position + new Vector2(17, 0), box.Position + new Vector2(0, 17)], Chosen && _mark == 0 ? paper : red);
        }
    }
}

/// <summary>Take One Away: the outcome hangs from the beam against its causes. Released, the beam floats level or dips.</summary>
public partial class RemoveView : MarksView
{
    private const float Arm = 236;
    private const float Waiting = 0.07f;
    private const float Dipped = 0.17f;
    private const float PivotY = 46;
    private const float Hang = 12;

    public RemoveView(HandPlay play)
        : base(play, "remove")
    {
        Name = "RemoveView";
    }

    protected override float Top => 138;

    protected override string LeadKey => "ui.remove.without";

    private float Angle => Travel >= 0 ? Mathf.Lerp(Waiting, 0, Travel) : Mathf.Lerp(Waiting, Dipped, -Travel);

    private Vector2 Pivot => new(Mirror(Area / 2, 0, Board.Size.X, Rtl), PivotY);

    /// <summary>The beam's end that carries the outcome, in reading direction the first.</summary>
    private Vector2 OutcomeEnd => Pivot + (Rtl ? Vector2.Right.Rotated(Angle) : Vector2.Left.Rotated(-Angle)) * Arm;

    protected override void PlaceAbout()
    {
        var size = new Vector2(336, 70);
        About.Size = size;
        About.Position = OutcomeEnd + new Vector2(-size.X / 2, Hang);
    }

    protected override void DrawObject()
    {
        var ink = UiTheme.Palette("ink");
        var wood = UiTheme.Palette("card").Darkened(0.3f);
        var foot = new Vector2(Pivot.X, Top - 8);
        Board.DrawLine(Pivot, foot, ink, 11);
        Board.DrawLine(foot - new Vector2(56, 0), foot + new Vector2(56, 0), ink, 9);
        var other = Pivot * 2 - OutcomeEnd;
        Board.DrawLine(OutcomeEnd, other, ink, 9, true);

        // A weight for every cause on the other pan.
        var pan = other + new Vector2(0, Hang + 36);
        Board.DrawLine(other, pan - new Vector2(78, 0), ink, 2, true);
        Board.DrawLine(other, pan + new Vector2(78, 0), ink, 2, true);
        var count = Play.Hand.Parts.Count;
        for (var i = 0; i < count; i++)
        {
            var at = pan + new Vector2((i - (count - 1) / 2f) * 25, -2);
            Board.DrawArc(at - new Vector2(0, 21), 4, 0, Mathf.Tau, 12, ink, 2, true);
            Board.DrawColoredPolygon([at + new Vector2(-10, 0), at + new Vector2(-7, -18), at + new Vector2(7, -18), at + new Vector2(10, 0)], wood);
            Board.DrawPolyline([at + new Vector2(-10, 0), at + new Vector2(-7, -18), at + new Vector2(7, -18), at + new Vector2(10, 0)], ink, 2, true);
        }

        Board.DrawLine(pan - new Vector2(82, 0), pan + new Vector2(82, 0), ink, 6);
        Board.DrawLine(OutcomeEnd, OutcomeEnd + new Vector2(0, Hang + 3), ink, 3);
        Board.DrawCircle(Pivot, 10, UiTheme.Palette("accent"), true, -1, true);
        Board.DrawCircle(Pivot, 10, ink, false, 3, true);
        if (Play.Settled)
        {
            // Two marks in line: the beam stands level.
            foreach (var side in new[] { -1, 1 })
            {
                Board.DrawLine(Pivot + new Vector2(side * 24, -22), Pivot + new Vector2(side * 52, -22), UiTheme.Palette("accent"), 5);
            }
        }
        else if (Missed)
        {
            DrawArrow(Board, new Vector2(Pivot.X + (Rtl ? 40 : -40), Top - 22), 1);
        }
    }

    /// <summary>The catch under the beam: a hook that swings away.</summary>
    protected override void DrawHandle(HandGadget on)
    {
        var ink = UiTheme.Palette("ink");
        var hub = new Vector2(on.Size.X / 2, 58);
        var ready = Play.CanWork || Play.Settled;
        var arm = Vector2.Up.Rotated(Mathf.Abs(Travel) * 1.1f) * 40;
        on.DrawLine(hub, hub + arm, ink, 9, true);
        on.DrawCircle(hub + arm, 9, ready ? UiTheme.Palette("accent") : ink, true, -1, true);
        on.DrawCircle(hub, 12, UiTheme.Palette("card").Darkened(0.12f), true, -1, true);
        on.DrawCircle(hub, 12, ink, false, 4, true);
        DrawLatch(on, hub - new Vector2(0, 34));
    }
}

/// <summary>The Three Sheets: the cards hang on the old sheet. Drawn down, the new one lets show what lasted, or rolls back up.</summary>
public partial class SheetsView : MarksView
{
    private const float Roller = 22;

    private readonly Control _next = new() { Name = "NextSheet", MouseFilter = MouseFilterEnum.Ignore };

    public SheetsView(HandPlay play)
        : base(play, "sheets")
    {
        Name = "SheetsView";
    }

    protected override float Top => 100;

    /// <summary>Here the last mark is the cross: what is gone is struck out, what was kept is ringed.</summary>
    protected override int SignOf(string mark) => 2 - base.SignOf(mark);

    protected override float Margin => 14;

    /// <summary>How far down the new sheet hangs: all the way when settled; on a miss it starts and is gone again.</summary>
    private float Drawn => Travel >= 0 ? Travel : 0.3f * Mathf.Sin(Mathf.Pi * -Travel);

    protected override void Build()
    {
        base.Build();
        Board.AddChild(_next);
        _next.Draw += DrawNext;
    }

    protected override void PlaceAbout()
    {
        _next.Size = Board.Size;
        _next.Position = Vector2.Zero;
        _next.QueueRedraw();
        Set(About, Area * 0.2f, Roller + 8, Area * 0.6f, 64);
    }

    protected override void DrawObject()
    {
        var ink = UiTheme.Palette("ink");
        var sheet = Sheet;
        Board.DrawRect(sheet, UiTheme.Palette("card").Darkened(0.06f));
        Board.DrawRect(sheet, ink, false, 3);
    }

    private Rect2 Sheet => new(Mirror(4, Area - 8, Board.Size.X, Rtl), Roller / 2, Area - 8, BoardHeight - Roller / 2 - 2);

    private void DrawNext()
    {
        var ink = UiTheme.Palette("ink");
        var red = UiTheme.Palette("accent");
        var sheet = Sheet;
        var edge = sheet.Position.Y + sheet.Size.Y * Drawn;
        if (Drawn > 0.01f)
        {
            var paper = UiTheme.Palette("text") with { A = 0.86f };
            var from = sheet.Position.Y;
            foreach (var (box, mark) in Rows.OrderBy(r => r.Box.Position.Y))
            {
                if (mark == Marks[0])
                {
                    // What lasted shows through.
                    Cover(from, box.Position.Y - 2);
                    from = box.End.Y + 2;
                }
            }

            Cover(from, sheet.End.Y);
            _next.DrawLine(new Vector2(sheet.Position.X, edge), new Vector2(sheet.End.X, edge), ink, 8);
            _next.DrawCircle(new Vector2(sheet.GetCenter().X, edge), 9, red, true, -1, true);

            void Cover(float top, float bottom)
            {
                bottom = Mathf.Min(bottom, edge);
                if (bottom > top)
                {
                    _next.DrawRect(new Rect2(sheet.Position.X, top, sheet.Size.X, bottom - top), paper);
                }
            }
        }

        // The roller; the new sheet is rolled thick on it until it hangs.
        var thick = Mathf.Lerp(Roller, 14, Drawn);
        _next.DrawRect(new Rect2(sheet.Position.X - 4, Roller / 2 - thick / 2, sheet.Size.X + 8, thick), ink);
        _next.DrawCircle(new Vector2(sheet.Position.X, Roller / 2), 11, red, true, -1, true);
        _next.DrawCircle(new Vector2(sheet.End.X, Roller / 2), 11, red, true, -1, true);
        if (Missed && !Play.Settled)
        {
            DrawArrow(_next, new Vector2(Mirror(Area * 0.1f, 0, Board.Size.X, Rtl), Roller + 12), -1);
        }
    }

    /// <summary>The cord and its ring.</summary>
    protected override void DrawHandle(HandGadget on)
    {
        var ink = UiTheme.Palette("ink");
        var x = on.Size.X / 2;
        var y = Mathf.Lerp(48, 66, Drawn);
        on.DrawLine(new Vector2(x, 6), new Vector2(x, y - 13), ink, 4);
        on.DrawArc(new Vector2(x, y), 13, 0, Mathf.Tau, 28, Play.CanWork || Play.Settled ? UiTheme.Palette("accent") : ink, 6, true);
        DrawLatch(on, new Vector2(x, 14));
    }
}
