using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// The One-Way Water: a ring of glass tube with an open cup at the top and a rubber bulb at the foot, a valve on either
/// side of it, and a bead in the right-hand tube. The ring is an object and is never mirrored; only what is written
/// beside it changes sides in Arabic. Numbered dots stay where the bead stood after every squeeze.
/// </summary>
public partial class ValvesView : MachineView
{
    private const float RingWidth = 590;
    private const float ArmInset = 52;
    private const float Top = 96;
    private const float TubeHalf = 21;
    private const float ValveWidth = 156;
    private const float ValveHeight = 144;
    private const float CupHalf = 62;
    private const float Side = RingWidth + 28;

    private readonly Dictionary<string, MachinePart> _valves = [];
    private readonly Dictionary<string, MachinePart> _marks = [];
    private readonly Label _question = new()
    {
        Name = "Question",
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        ClipText = true,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        AutoTranslateMode = AutoTranslateModeEnum.Disabled,
        MouseFilter = MouseFilterEnum.Ignore,
        ThemeTypeVariation = "OptionLabel",
    };

    public ValvesView(MachinePlay play)
        : base(play, "ui.valves.squeeze", "ui.valves.again")
    {
        Name = "ValvesView";
    }

    public override Control FirstControl => Play.Settled ? Handle : _valves.Values.First();

    protected override float Duration => 4.2f;

    /// <summary>Every squeeze takes the same time.</summary>
    protected override Tween.TransitionType Pace => Tween.TransitionType.Linear;

    private float Foot => BoardHeight - 118;

    private float RingLeft => Mirror(0, RingWidth);

    private float Middle => RingLeft + RingWidth / 2;

    /// <summary>How many strokes have been made. The still pictures show the first squeeze, the first letting go and the end.</summary>
    private double Strokes => !UiTheme.ReducedMotion ? Progress * ValvesMechanic.Strokes
        : Progress <= 0.34f ? Progress * 1.5
        : Progress <= 0.67f ? 0.5 + (Progress - 1 / 3f) * 1.5
        : Progress >= 1 ? ValvesMechanic.Strokes : 1 + (Progress - 2 / 3f) * 6;

    private PumpState State => ValvesMechanic.At(Play.Arrangement, Strokes);

    private bool Squeezing => Progress is > 0 and < 1 && Strokes % 1 is > 0 and <= 0.5001;

    /// <summary>The way of the water up the right-hand tube to the cup, from beside its valve.</summary>
    private Vector2[] RightTube => [new(Middle + 202, Foot), new(RingLeft + RingWidth - ArmInset, Foot), new(RingLeft + RingWidth - ArmInset, Top), new(Middle + CupHalf, Top)];

    /// <summary>And from the cup down the left-hand tube, which is its mirror image.</summary>
    private Vector2[] LeftTube => [.. RightTube.Select(p => new Vector2(2 * Middle - p.X, p.Y)).Reverse()];

    private float BeadStart => Length(RightTube) * 0.47f;

    private float PerBulb => (Mathf.Min(BeadStart, Length(RightTube) - BeadStart) - 24) / ValvesMechanic.Strokes;

    protected override void Build()
    {
        foreach (var valve in new[] { ValvesMechanic.Left, ValvesMechanic.Right })
        {
            var setting = Machine.Machine.Settings(Play.Hand).FirstOrDefault(s => s.Id == valve);
            var part = new MachinePart { Name = "Valve_" + valve, Drawing = on => DrawValve(on, valve) };
            if (setting is null)
            {
                // The easier machine has plain glass here: something to look at, not to press.
                part.FocusMode = FocusModeEnum.None;
                part.MouseFilter = MouseFilterEnum.Ignore;
            }
            else
            {
                part.Pressed += () => Turn(setting);
                _valves.Add(valve, part);
            }

            Board.AddChild(part);
        }

        _question.AddThemeColorOverride("font_color", UiTheme.Palette("ink"));
        Board.AddChild(_question);
        foreach (var journey in Machine.Machine.Marks(Play.Hand)[0].Values)
        {
            var mark = new MachinePart { Name = "Mark_" + journey, Drawing = on => DrawMark(on, journey) };
            mark.Pressed += () => Forecast(journey);
            _marks.Add(journey, mark);
            Board.AddChild(mark);
        }

        Handle.Drawing = DrawHandle;
    }

    protected override string Status(bool early) => Tr(
        !Play.CanWork ? "ui.valves.start"
        : Progress <= 0 ? "ui.valves.ready"
        : !Exits ? "ui.valves.shut"
        : !Entries && Strokes > 0.5 ? "ui.valves.flat"
        : Progress >= 1 ? "ui.valves.end"
        : Squeezing ? "ui.valves.push" : "ui.valves.fill");

    protected override void Update()
    {
        _question.Text = Tr("ui.valves.where");
        foreach (var (valve, part) in _valves)
        {
            part.SetText(Tr("ui.valves." + Play.PlaceOf(valve)));
        }

        if (_valves.Count == 1 && Board.GetNodeOrNull<MachinePart>("Valve_" + ValvesMechanic.Left) is { } plain)
        {
            plain.SetText(Tr("ui.valves.out"));
        }

        foreach (var (journey, mark) in _marks)
        {
            mark.SetText(Tr("ui.valves.goes_" + journey));
        }
    }

    protected override void Arrange()
    {
        foreach (var valve in new[] { ValvesMechanic.Left, ValvesMechanic.Right })
        {
            var part = Board.GetNode<MachinePart>("Valve_" + valve);
            part.Size = new Vector2(ValveWidth, ValveHeight);
            part.Position = new Vector2(Middle + (valve == ValvesMechanic.Left ? -152 : 152) - ValveWidth / 2, Foot - 36);
            part.SetRoom(new Rect2(1, 66, ValveWidth - 2, ValveHeight - 68), QuestionType);
        }

        MachinePart.FitTogether([.. Board.GetChildren().OfType<MachinePart>().Where(p => p.Name.ToString().StartsWith("Valve_", StringComparison.Ordinal))], QuestionType);

        var wide = Board.Size.X - Side;
        const float gap = 8;
        MachinePart.FitText(_question, new Rect2(Mirror(Side, wide), 0, wide, 62), QuestionType + 2);
        var tall = Mathf.Min(84, (BoardHeight - 62 - 150) / _marks.Count - gap);
        var y = 66f;
        foreach (var mark in _marks.Values)
        {
            Lay(mark, Side, y, wide, tall);
            mark.SetRoom(new Rect2(58, 4, wide - 68, tall - 8), QuestionType);
            y += tall + gap;
        }

        MachinePart.FitTogether([.. _marks.Values], QuestionType);
        Lay(Handle, Side + (wide - 230) / 2, y + 6, 230, Mathf.Min(144, BoardHeight - y - 8));
        Handle.SetRoom(new Rect2(8, Handle.Size.Y - 62, 214, 56), QuestionType);

        // The ring is not mirrored, but it stands on the other side of the marks in Arabic.
        var valves = _valves.OrderBy(v => (v.Key == ValvesMechanic.Right) != Rtl).Select(v => v.Value).ToList();
        for (var i = 0; i < valves.Count; i++)
        {
            Link(valves[i], valves[i], valves[i], i == 0 ? valves[i] : valves[i - 1], i + 1 < valves.Count ? valves[i + 1] : _marks.Values.First());
        }

        var marks = _marks.Values.ToList();
        for (var i = 0; i < marks.Count; i++)
        {
            Link(marks[i], i == 0 ? marks[i] : marks[i - 1], i + 1 < marks.Count ? marks[i + 1] : Handle, valves[^1], marks[i]);
        }

        Link(Handle, marks[^1], null, valves[^1], Handle);
    }

    protected override void Paint()
    {
        var ink = UiTheme.Palette("ink");
        var state = State;

        // The cup takes up what the bulb gives out, and gives it back.
        var cup = new Rect2(Middle - CupHalf, 16, CupHalf * 2, Top + TubeHalf + 8 - 16);
        Board.DrawRect(cup, UiTheme.Palette("text") with { A = 0.6f });

        Vector2[] bottom = [LeftTube[^1], RightTube[0]];
        foreach (var tube in new[] { LeftTube, RightTube, bottom })
        {
            Stroke(tube, TubeHalf + 4, ink);
        }

        foreach (var tube in new[] { LeftTube, RightTube, bottom })
        {
            Stroke(tube, TubeHalf, TapsView.Water);
        }

        var surface = Mathf.Lerp(Top - TubeHalf - 6, 34, 1 - (float)state.Bulb);
        Board.DrawRect(new Rect2(cup.Position.X, surface, cup.Size.X, cup.End.Y - surface), TapsView.Water);
        Board.DrawLine(new Vector2(cup.Position.X, surface), new Vector2(cup.End.X, surface), ink, 2.5f);
        Cup(cup, ink);

        // Streaks in the water: they go as it goes, in either tube.
        Streaks(RightTube, (float)state.Bead * PerBulb);
        Streaks(LeftTube, (float)state.LeftWater * PerBulb);

        // The arrow is painted on the glass, on both tubes.
        var level = (Top + Foot) / 2;
        PaintArrow(new Vector2(RingLeft + RingWidth - ArmInset + 40, level), -1);
        PaintArrow(new Vector2(RingLeft + ArmInset - 40, level), 1);

        DrawTrail();
        var bead = Along(RightTube, BeadStart + (float)state.Bead * PerBulb);
        Board.DrawCircle(bead, 16, UiTheme.Palette("text"), true, -1, true);
        Board.DrawArc(bead, 16, 0, Mathf.Tau, 32, ink, 4, true);
        Board.DrawCircle(bead, 5, UiTheme.Palette("accent"), true, -1, true);

        DrawBulb((float)state.Bulb);

        void Stroke(Vector2[] path, float half, Color colour)
        {
            for (var i = 0; i + 1 < path.Length; i++)
            {
                Board.DrawLine(path[i], path[i + 1], colour, half * 2);
            }

            foreach (var corner in path.Skip(1).SkipLast(1))
            {
                Board.DrawCircle(corner, half, colour, true, -1, true);
            }
        }

        void Cup(Rect2 box, Color colour)
        {
            // Open at the top, and with a gap where each tube comes in.
            foreach (var x in new[] { box.Position.X, box.End.X })
            {
                Board.DrawLine(new Vector2(x, box.Position.Y - 6), new Vector2(x, Top - TubeHalf), colour, 5);
                Board.DrawLine(new Vector2(x, Top + TubeHalf), new Vector2(x, box.End.Y), colour, 5);
            }

            Board.DrawLine(new Vector2(box.Position.X - 2.5f, box.End.Y), new Vector2(box.End.X + 2.5f, box.End.Y), colour, 5);
        }
    }

    private bool Exits => ValvesMechanic.LetsOut(Play.Arrangement, ValvesMechanic.Left) || ValvesMechanic.LetsOut(Play.Arrangement, ValvesMechanic.Right);

    private bool Entries => ValvesMechanic.LetsIn(Play.Arrangement, ValvesMechanic.Left) || ValvesMechanic.LetsIn(Play.Arrangement, ValvesMechanic.Right);

    private static float Length(Vector2[] path) => path.Zip(path.Skip(1), (a, b) => a.DistanceTo(b)).Sum();

    private static Vector2 Along(Vector2[] path, float distance)
    {
        for (var i = 0; i + 1 < path.Length; i++)
        {
            var piece = path[i].DistanceTo(path[i + 1]);
            if (distance <= piece || i + 2 == path.Length)
            {
                return path[i].MoveToward(path[i + 1], distance);
            }

            distance -= piece;
        }

        return path[^1];
    }

    private void Streaks(Vector2[] tube, float moved)
    {
        const float apart = 46;
        var whole = Length(tube);
        for (var at = Mathf.PosMod(moved, apart); at < whole; at += apart)
        {
            var from = Along(tube, Mathf.Max(0, at - 7));
            var to = Along(tube, at + 7);
            Board.DrawLine(from, to, UiTheme.Palette("text") with { A = 0.55f }, 3, true);
        }
    }

    private void PaintArrow(Vector2 middle, int down)
    {
        var red = UiTheme.Palette("accent");
        var tip = middle + new Vector2(0, 36 * down);
        Board.DrawLine(middle - new Vector2(0, 36 * down), tip - new Vector2(0, 14 * down), red, 7);
        Board.DrawColoredPolygon([tip, tip + new Vector2(-14, -22 * down), tip + new Vector2(14, -22 * down)], red);
    }

    /// <summary>Where the bead began, and where it stood after each squeeze made so far, numbered beside the tube.</summary>
    private void DrawTrail()
    {
        var ink = UiTheme.Palette("ink");
        var font = UiTheme.Shared.GetFont("font", "OptionLabel");
        var stood = Enumerable.Range(0, ValvesMechanic.Strokes + 1).Where(s => s == 0 || (Progress > 0 && Strokes >= s - 1e-4))
            .GroupBy(s => Mathf.RoundToInt((float)ValvesMechanic.At(Play.Arrangement, s).Bead * PerBulb));
        foreach (var place in stood)
        {
            var at = BeadStart + place.Key;
            var on = Along(RightTube, at);
            var along = (Along(RightTube, at + 2) - Along(RightTube, at - 2)).Normalized();
            var side = new Vector2(along.Y, -along.X);
            if (RightTube.Skip(1).SkipLast(1).Any(corner => corner.DistanceTo(on) < TubeHalf + 14))
            {
                // In a corner the inner side lies under the other piece of tube.
                side = -side;
            }

            Board.DrawLine(on + side * (TubeHalf + 4), on + side * (TubeHalf + 16), ink, 4, true);
            var text = string.Join(" ", place.Select(Number));
            var upright = Mathf.Abs(side.X) > 0.5f;
            var room = upright ? new Vector2(side.X < 0 ? -124 : 4, 9) : new Vector2(-60, side.Y > 0 ? 28 : -8);
            Board.DrawString(font, on + side * (TubeHalf + 20) + room, text, !upright ? HorizontalAlignment.Center : side.X < 0 ? HorizontalAlignment.Right : HorizontalAlignment.Left, 120, 24, ink);
        }
    }

    /// <summary>The bulb between its two plates, which close on it as it is squeezed.</summary>
    private void DrawBulb(float full)
    {
        var ink = UiTheme.Palette("ink");
        var red = UiTheme.Palette("accent");
        var centre = new Vector2(Middle, Foot);
        var half = new Vector2(Mathf.Lerp(74, 62, full), Mathf.Lerp(TubeHalf + 5, 58, full));
        var rim = Enumerable.Range(0, 40).Select(i => centre + new Vector2(Mathf.Cos(i * Mathf.Tau / 40) * half.X, Mathf.Sin(i * Mathf.Tau / 40) * half.Y)).ToArray();
        Board.DrawColoredPolygon(rim, red);
        Board.DrawPolyline([.. rim, rim[0]], ink, 5, true);
        Board.DrawArc(centre + new Vector2(-6, 4), half.Y * 0.62f, Mathf.Pi * 1.05f, Mathf.Pi * 1.45f, 12, UiTheme.Palette("text") with { A = 0.7f }, 4, true);
        foreach (var side in new[] { -1, 1 })
        {
            var y = centre.Y + side * (half.Y + 9);
            Board.DrawLine(new Vector2(centre.X - 46, y), new Vector2(centre.X + 46, y), ink, 9);
            if (Squeezing && Exits)
            {
                Board.DrawColoredPolygon([new(centre.X, y + side * 7), new(centre.X - 13, y + side * 25), new(centre.X + 13, y + side * 25)], ink);
            }
        }
    }

    /// <summary>
    /// A valve as in a vein: two leaves whose tips point the way it opens. They part while water passes and close behind
    /// it. Without a valve the glass is plain.
    /// </summary>
    private void DrawValve(MachinePart on, string valve)
    {
        var ink = UiTheme.Palette("ink");
        var centre = new Vector2(on.Size.X / 2, 36);
        const float half = 47;
        var box = new Rect2(centre.X - half, centre.Y - TubeHalf - 11, half * 2, (TubeHalf + 11) * 2);
        on.DrawRect(box, ink);
        on.DrawRect(box.Grow(-4), TapsView.Water.Lightened(on.IsHovered() ? 0.45f : 0.3f));
        on.DrawRect(new Rect2(box.Position.X - 1, centre.Y - TubeHalf, 6, TubeHalf * 2), TapsView.Water);
        on.DrawRect(new Rect2(box.End.X - 5, centre.Y - TubeHalf, 6, TubeHalf * 2), TapsView.Water);
        var way = Play.PlaceOf(valve) ?? ValvesMechanic.Out;
        if (way == ValvesMechanic.Out)
        {
            on.DrawDashedLine(new Vector2(box.Position.X + 10, centre.Y), new Vector2(box.End.X - 10, centre.Y), UiTheme.Palette("text"), 3, 8);
            return;
        }

        // The bottom of the ring runs from left to right along the arrow, on both sides of the bulb.
        var to = way == ValvesMechanic.Forward ? 1 : -1;
        var gap = Passes(valve) ? 13f : 0.5f;
        foreach (var side in new[] { -1, 1 })
        {
            Vector2[] leaf = [centre + new Vector2(-26 * to, side * (TubeHalf + 7)), centre + new Vector2(2 * to, side * (TubeHalf - 5 + gap * 0.3f)), centre + new Vector2(27 * to, side * gap)];
            on.DrawPolyline(leaf, ink, 8, true);
            on.DrawPolyline(leaf, UiTheme.Palette("text"), 3, true);
        }
    }

    /// <summary>Whether water goes through a valve just now.</summary>
    private bool Passes(string valve)
    {
        if (Progress is <= 0 or >= 1)
        {
            return false;
        }

        var (now, soon) = (ValvesMechanic.At(Play.Arrangement, Strokes - 0.01), ValvesMechanic.At(Play.Arrangement, Strokes));
        return Math.Abs(valve == ValvesMechanic.Right ? soon.Bead - now.Bead : soon.LeftWater - now.LeftWater) > 1e-6;
    }

    private void Turn(MachineMark setting)
    {
        if (!Play.Settled)
        {
            var values = setting.Values.ToList();
            Play.Put(setting.Id, values[(values.IndexOf(Play.PlaceOf(setting.Id)!) + 1) % values.Count]);
            Changed();
        }
    }

    private void Forecast(string journey)
    {
        if (!Play.Settled)
        {
            Play.Put(ValvesMechanic.Bead, journey);
            Changed();
        }
    }

    /// <summary>A forecast: the bead with the way it goes, as the arrow beside its own tube shows it.</summary>
    private void DrawMark(MachinePart on, string journey)
    {
        var chosen = Play.PlaceOf(ValvesMechanic.Bead) == journey;
        var ink = UiTheme.Palette("ink");
        var box = new Rect2(Vector2.Zero, on.Size).Grow(-3);
        on.DrawRect(box, UiTheme.Palette("card").Lerp(UiTheme.Palette("text"), on.IsHovered() || chosen ? 0.9f : 0.4f));
        on.DrawRect(box, UiTheme.Palette(chosen ? "accent" : "ink"), false, chosen ? 5 : 2);
        var at = new Vector2(Rtl ? on.Size.X - 32 : 32, on.Size.Y / 2);
        var reach = Mathf.Min(26, on.Size.Y / 2 - 8);
        if (journey != ValvesMechanic.Stops)
        {
            foreach (var way in new[] { -1, 1 }.Where(w => journey == ValvesMechanic.Rocks || w == (journey == ValvesMechanic.Forward ? -1 : 1)))
            {
                var tip = at + new Vector2(0, way * reach);
                on.DrawLine(at, tip - new Vector2(0, way * 6), ink, 4);
                on.DrawColoredPolygon([tip, tip + new Vector2(-9, -11 * way), tip + new Vector2(9, -11 * way)], ink);
            }
        }
        else
        {
            foreach (var way in new[] { -1, 1 })
            {
                on.DrawLine(at + new Vector2(-14, way * 17), at + new Vector2(14, way * 17), ink, 5);
            }
        }

        on.DrawCircle(at, 9, UiTheme.Palette("text"), true, -1, true);
        on.DrawArc(at, 9, 0, Mathf.Tau, 24, ink, 3, true);
    }

    /// <summary>A hand-press: two plates and what is between them.</summary>
    private void DrawHandle(MachinePart on)
    {
        var ink = UiTheme.Palette("ink");
        var middle = new Vector2(on.Size.X / 2, (on.Size.Y - 62) / 2 + 6);
        var half = Squeezing ? 9 : 17;
        on.DrawRect(new Rect2(middle.X - 26, middle.Y - half, 52, half * 2), UiTheme.Palette(Play.CanWork || Play.Settled ? "accent" : "ink"));
        on.DrawLine(middle + new Vector2(-44, -half - 5), middle + new Vector2(44, -half - 5), ink, 8);
        on.DrawLine(middle + new Vector2(-44, half + 5), middle + new Vector2(44, half + 5), ink, 8);
        if (!Play.CanWork && !Play.Settled)
        {
            // The latch: a hasp over both plates.
            on.DrawLine(middle + new Vector2(0, -half - 14), middle + new Vector2(0, half + 14), UiTheme.Palette("text"), 7);
        }
    }
}
