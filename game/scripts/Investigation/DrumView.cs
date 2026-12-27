using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// The Pin Drum, unrolled: a row for every flag, with a hole at each numbered step and under it what the flag did in
/// each of two turns. The player pins the last flag by its dashed pattern, marks what the second turn will do, and
/// cranks. A flag that is up is a solid block over its line, one that is down a hollow block under it, so that a turn
/// upside down looks upside down.
/// </summary>
public partial class DrumView : MachineView
{
    private const float FirstStep = 164;
    private const float StepsEnd = 640;
    private const float Right = 664;
    private const float Head = 44;
    private const float RowHeight = 152;
    private const float RowGap = 8;
    private const float HoleHeight = 44;
    private const float TraceHeight = 36;
    private const float HandleHeight = 122;

    private readonly List<MachinePart> _holes = [];
    private readonly List<MachinePart> _marks = [];
    private readonly List<Label> _turns = [];
    private readonly Label _second = MachineDraw.Caption("Second");

    public DrumView(MachinePlay play)
        : base(play, "ui.drum.crank", "ui.knight.again")
    {
        Name = "DrumView";
    }

    public override Control FirstControl => Play.Settled ? Handle : _holes[0];

    /// <summary>Two turns, slow enough to follow each pin.</summary>
    protected override float Duration => StepCount * 2 * 0.36f;

    protected override Tween.TransitionType Pace => Tween.TransitionType.Linear;

    private IReadOnlyList<string> Flags => DrumMechanic.Flags(Play.Hand);

    private int StepCount => DrumMechanic.Pattern(Play.Hand).Count;

    private float Cell => (StepsEnd - FirstStep) / StepCount;

    private float Top => Mathf.Max(0, (BoardHeight - Head - Flags.Count * (RowHeight + RowGap) - HandleHeight) / 2);

    /// <summary>How many steps have passed in both turns. The still pictures stop at the end of the first turn and in the middle of the second.</summary>
    private float Passed => StepCount * (UiTheme.ReducedMotion && Progress is > 0 and < 1 ? (Progress < 0.5f ? 1f : 1.5f) : 2 * Progress);

    protected override void Build()
    {
        for (var step = 1; step <= StepCount; step++)
        {
            var hole = DrumMechanic.Hole(step);
            var part = new MachinePart { Name = "Hole_" + hole, Drawing = on => DrawHole(on, hole) };
            part.Pressed += () => TurnPin(hole);
            _holes.Add(part);
            Board.AddChild(part);
        }

        foreach (var flag in Flags)
        {
            foreach (var value in new[] { DrumMechanic.Again, DrumMechanic.Over })
            {
                var part = new MachinePart { Name = $"{flag}_{value}", Drawing = on => MachineDraw.Choice(on, Play.PlaceOf(flag) == value) };
                part.Pressed += () => Forecast(flag, value);
                _marks.Add(part);
                Board.AddChild(part);
            }

            for (var turn = 1; turn <= 2; turn++)
            {
                var label = MachineDraw.Caption($"Turn{turn}_{flag}");
                _turns.Add(label);
                Board.AddChild(label);
            }
        }

        Board.AddChild(_second);
        Handle.Drawing = DrawHandle;
    }

    protected override string Status(bool early) => Tr(
        !Play.CanWork ? "ui.drum.start"
        : Progress <= 0 ? "ui.drum.ready"
        : Progress < 1 ? "ui.drum.turning" : "ui.drum.shown");

    protected override void Update()
    {
        _second.Text = Tr("ui.drum.second");
        for (var i = 0; i < _marks.Count; i++)
        {
            _marks[i].SetText(Tr(i % 2 == 0 ? "ui.drum.again" : "ui.drum.over"));
        }

        for (var i = 0; i < _turns.Count; i++)
        {
            _turns[i].Text = Tr("ui.drum.turn").Replace("{0}", Number(i % 2 + 1), StringComparison.Ordinal);
        }
    }

    protected override void Arrange()
    {
        for (var i = 0; i < _holes.Count; i++)
        {
            Lay(_holes[i], FirstStep + i * Cell, RowTop(Flags.Count - 1), Cell, HoleHeight);
        }

        var captions = new List<(Label, Rect2)> { (_second, Room(Right, Top - 2, Board.Size.X - Right, Head + 4)) };
        for (var row = 0; row < Flags.Count; row++)
        {
            for (var i = 0; i < 2; i++)
            {
                var mark = _marks[row * 2 + i];
                Lay(mark, Right, RowTop(row) + 8 + i * 68, Board.Size.X - Right, 62);
                MachineDraw.RoomBesideRing(mark);
                captions.Add((_turns[row * 2 + i], Room(54, Trace(row, i) - 6, FirstStep - 62, TraceHeight + 12)));
            }
        }

        MachinePart.FitTogether(captions, QuestionType);
        MachinePart.FitTogether(_marks, QuestionType);
        Lay(Handle, (Board.Size.X - 280) / 2, BoardHeight - Top - HandleHeight + 2, 280, HandleHeight - 2);
        Handle.SetRoom(new Rect2(6, 76, 268, 40), QuestionType);
        LinkParts();
    }

    protected override void Paint()
    {
        var ink = UiTheme.Palette("ink");
        var card = UiTheme.Palette("card");
        var red = UiTheme.Palette("accent");
        var font = UiTheme.Shared.GetFont("font", "OptionLabel");

        // The drum's rim carries the numbers of the steps.
        var rim = new Rect2(Mirror(FirstStep - 12, StepsEnd - FirstStep + 24), Top, StepsEnd - FirstStep + 24, Head - 8);
        Board.DrawRect(rim, ink);
        for (var step = 0; step < StepCount; step++)
        {
            Board.DrawString(font, new Vector2(Mirror(X(step), Cell), Top + 27), Number(step + 1), HorizontalAlignment.Center, Cell, 24, UiTheme.Palette("text"));
        }

        for (var row = 0; row < Flags.Count; row++)
        {
            var flag = Flags[row];
            var top = RowTop(row);
            var paper = new Rect2(Mirror(0, StepsEnd + 12), top, StepsEnd + 12, RowHeight);
            Board.DrawRect(paper, UiTheme.Palette("text").Lerp(card, 0.45f));
            for (var step = 1; step < StepCount; step++)
            {
                Board.DrawLine(new Vector2(Mirror(X(step)), top + 4), new Vector2(Mirror(X(step)), top + RowHeight - 4), ink with { A = 0.16f }, 2);
            }

            Board.DrawRect(paper, ink, false, flag == DrumMechanic.Own ? 5 : 2);
            var pins = DrumMechanic.Pins(Play.Hand, flag, Play.Arrangement);
            if (flag != DrumMechanic.Own)
            {
                for (var step = 1; step <= StepCount; step++)
                {
                    PaintHole(Board, new Vector2(Mirror(X(step - 0.5f)), top + HoleHeight / 2), pins.Contains(step), 1);
                }
            }

            var (first, second) = DrumMechanic.Turns(Play.Hand, flag, Play.Arrangement);
            if (flag == DrumMechanic.Own)
            {
                PaintPattern(Trace(row, 0), DrumMechanic.Pattern(Play.Hand));
            }

            PaintTrace(Trace(row, 0), first, Passed);
            PaintTrace(Trace(row, 1), second, Passed - StepCount);
            var done = Mathf.Min(Mathf.FloorToInt(Passed + 0.001f), 2 * StepCount);
            PaintFlag(new Vector2(Mirror(20), top + 14), done > 0 && (done <= StepCount ? first[done - 1] : second[done - StepCount - 1]));

            // Where the drum stands: a red line through the pins and the turn that is being made.
            if (Progress is > 0 and < 1)
            {
                var late = Passed > StepCount;
                var x = Mirror(X(Passed - (late ? StepCount : 0)));
                Board.DrawLine(new Vector2(x, top + 2), new Vector2(x, top + HoleHeight), red, 4);
                Board.DrawLine(new Vector2(x, Trace(row, late ? 1 : 0)), new Vector2(x, Trace(row, late ? 1 : 0) + TraceHeight), red, 4);
            }
        }
    }

    private float X(float step) => FirstStep + step * Cell;

    private float RowTop(int row) => Top + Head + row * (RowHeight + RowGap);

    private float Trace(int row, int turn) => RowTop(row) + HoleHeight + 6 + turn * (TraceHeight + 16);

    private Rect2 Room(float x, float y, float width, float height) => new(Mirror(x, width), y, width, height);

    private void TurnPin(string hole)
    {
        if (!Play.Settled)
        {
            Play.Put(hole, Play.PlaceOf(hole) == DrumMechanic.Pin ? DrumMechanic.None : DrumMechanic.Pin);
            Changed();
        }
    }

    private void Forecast(string flag, string value)
    {
        if (!Play.Settled)
        {
            Play.Put(flag, value);
            Changed();
        }
    }

    private void LinkParts()
    {
        for (var i = 0; i < _holes.Count; i++)
        {
            Link(_holes[i], null, Handle, i > 0 ? _holes[i - 1] : null, i + 1 < _holes.Count ? _holes[i + 1] : _marks[^2]);
        }

        for (var i = 0; i < _marks.Count; i++)
        {
            Link(_marks[i], i > 0 ? _marks[i - 1] : null, i + 1 < _marks.Count ? _marks[i + 1] : Handle, _holes[^1], null);
        }

        Link(Handle, _holes[0], null, _holes[0], _marks[^1]);
    }

    /// <summary>What a flag has done in the first <paramref name="passed"/> steps of a turn.</summary>
    private void PaintTrace(float y, IReadOnlyList<bool> up, float passed)
    {
        var ink = UiTheme.Palette("ink");
        var middle = y + TraceHeight / 2;
        Board.DrawLine(new Vector2(Mirror(X(0)), middle), new Vector2(Mirror(X(StepCount)), middle), ink with { A = 0.35f }, 2);
        for (int step = 0, end; step < StepCount && step < passed; step = end)
        {
            // One block for as long as the flag stays as it is.
            end = step + 1;
            while (end < StepCount && up[end] == up[step])
            {
                end++;
            }

            var width = Cell * (Mathf.Min(passed, end) - step);
            var block = new Rect2(Mirror(X(step), width), up[step] ? y : middle, width, TraceHeight / 2);
            Board.DrawRect(block, up[step] ? ink : UiTheme.Palette("text"));
            if (!up[step])
            {
                Board.DrawRect(block.Grow(-1.5f), ink, false, 3);
            }
        }
    }

    /// <summary>The pattern to pin, dashed in red round where the blocks should come.</summary>
    private void PaintPattern(float y, IReadOnlyList<bool> up)
    {
        var red = UiTheme.Palette("accent");
        var middle = y + TraceHeight / 2;
        float Level(bool raised) => raised ? y - 3 : y + TraceHeight + 3;
        for (var step = 0; step < up.Count; step++)
        {
            var (from, to) = (Mirror(X(step)), Mirror(X(step + 1)));
            Board.DrawDashedLine(new Vector2(from, Level(up[step])), new Vector2(to, Level(up[step])), red, 4, 8);
            if (step == 0 ? up[0] : up[step] != up[step - 1])
            {
                Board.DrawDashedLine(new Vector2(from, step == 0 ? middle : Level(!up[step])), new Vector2(from, Level(up[step])), red, 4, 8);
            }
        }
    }

    /// <summary>The flag itself, as it stands now.</summary>
    private void PaintFlag(Vector2 head, bool up)
    {
        var ink = UiTheme.Palette("ink");
        var outward = Rtl ? -1 : 1;
        const float mast = RowHeight - 28;
        Board.DrawLine(head, head + new Vector2(0, mast), ink, 6);
        Board.DrawCircle(head, 6, ink, true, -1, true);
        var at = head + new Vector2(3 * outward, up ? 8 : mast - 38);
        Vector2[] cloth = [at, at + new Vector2(38 * outward, 15), at + new Vector2(0, 32)];
        if (up)
        {
            Board.DrawColoredPolygon(cloth, UiTheme.Palette("accent"));
        }

        Board.DrawPolyline([.. cloth, cloth[0]], up ? UiTheme.Palette("accent") : ink, 3, true);
    }

    private void DrawHole(MachinePart on, string hole)
    {
        if (on.IsHovered())
        {
            on.DrawRect(new Rect2(Vector2.Zero, on.Size).Grow(-2), UiTheme.Palette("text"));
        }

        PaintHole(on, on.Size / 2, Play.PlaceOf(hole) == DrumMechanic.Pin, 1.15f);
    }

    /// <summary>An empty hole is a ring; a pin fills it with a red head.</summary>
    private static void PaintHole(CanvasItem on, Vector2 at, bool pinned, float scale)
    {
        var ink = UiTheme.Palette("ink");
        if (pinned)
        {
            on.DrawCircle(at, 14 * scale, ink, true, -1, true);
            on.DrawCircle(at, 10 * scale, UiTheme.Palette("accent"), true, -1, true);
            on.DrawCircle(at + new Vector2(-3, -3) * scale, 3 * scale, UiTheme.Palette("text"), true, -1, true);
        }
        else
        {
            on.DrawArc(at, 9 * scale, 0, Mathf.Tau, 26, ink, 2.5f, true);
        }
    }

    /// <summary>The crank at the end of the drum: two full turns.</summary>
    private void DrawHandle(MachinePart on)
    {
        var ink = UiTheme.Palette("ink");
        var hub = new Vector2(on.Size.X / 2 - 20, 40);
        var grip = hub + Vector2.FromAngle(-0.7f + (UiTheme.ReducedMotion ? 0 : Progress * 2 * Mathf.Tau)) * new Vector2(42, 24);
        on.DrawCircle(hub, 17, ink, true, -1, true);
        on.DrawLine(hub, grip, ink, 9, true);
        on.DrawLine(grip, grip + new Vector2(26, 0), UiTheme.Palette(Play.CanWork || Play.Settled ? "accent" : "ink"), 17, true);
        on.DrawCircle(hub, 6, UiTheme.Palette("card"), true, -1, true);
        DrawLatch(on, hub);
    }
}
