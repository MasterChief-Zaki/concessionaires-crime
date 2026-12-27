using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// Two Taps and a Drain: a bowl with upright walls, the taps over it, the drain's two holes under it, and a scale beside
/// it for the player's mark. Once the water has settled both streams run on, which is what there is to see.
/// </summary>
public partial class TapsView : MachineView
{
    private const float BowlLeft = 24;
    private const float BowlWidth = 420;
    private const float TapsHeight = 152;
    private const float Rim = 172;
    private const float DrainHeight = 132;
    private const float TapWidth = 176;
    private const float ScaleLeft = BowlLeft + BowlWidth + 22;
    private const float ScaleWidth = 92;
    private const float Side = ScaleLeft + ScaleWidth + 34;
    private const float PerCup = 2.2f;

    /// <summary>The bowl's water, a period petrol blue. Waves and arrows say the same without it.</summary>
    internal static readonly Color Water = new(0.27f, 0.46f, 0.50f);

    private readonly List<MachinePart> _taps = [];
    private readonly Dictionary<string, Label> _readings = [];
    private readonly MachinePart _drain = new() { Name = "Drain" };
    private MachineScale _scale = null!;
    private double _flow;

    public TapsView(MachinePlay play)
        : base(play, "ui.taps.run", "ui.taps.empty")
    {
        Name = "TapsView";
    }

    public override Control FirstControl => Play.Settled ? Handle : _taps[0];

    protected override float Duration => 3.6f;

    private float Bottom => BoardHeight - DrainHeight;

    private float PerMark => (Bottom - Rim - 26) / TapsMechanic.MostMarks;

    private int CupsIn => TapsMechanic.Inflow(Play.Arrangement);

    private float Level => (float)TapsMechanic.LevelAt(Play.Arrangement, Progress);

    private double CupsOut => TapsMechanic.Outflow(Play.Arrangement, Level);

    private bool BothHoles => Play.PlaceOf(TapsMechanic.Drain) == TapsMechanic.BothHoles;

    /// <summary>The streams move for as long as they run; with reduced motion they stand still, and their arrows tell the way.</summary>
    public override void _Process(double delta)
    {
        if (Progress > 0 && !UiTheme.ReducedMotion && IsVisibleInTree())
        {
            _flow += delta;
            Repaint();
        }
    }

    protected override void Build()
    {
        foreach (var tap in Machine.Machine.Settings(Play.Hand).Where(s => s.Id != TapsMechanic.Drain))
        {
            var part = new MachinePart { Name = "Tap_" + tap.Id, Drawing = on => DrawTap(on, tap.Id) };
            part.Pressed += () => Turn(tap);
            _taps.Add(part);
            Board.AddChild(part);
        }

        _scale = new MachineScale(Machine.Machine.Marks(Play.Hand)[0].Values, () => Play.PlaceOf(TapsMechanic.Level)) { Name = "Scale", Drawing = DrawScale };
        _scale.Chosen += level =>
        {
            Play.Put(TapsMechanic.Level, level);
            Changed();
        };
        Board.AddChild(_scale);

        _drain.Drawing = DrawDrain;
        if (Machine.Machine.Settings(Play.Hand).FirstOrDefault(s => s.Id == TapsMechanic.Drain) is { } drain)
        {
            _drain.Pressed += () => Turn(drain);
        }

        Board.AddChild(_drain);
        if (Play.Hand.Easier)
        {
            // The easier machine has one hole, which is always open: something to look at, not to press.
            _drain.FocusMode = FocusModeEnum.None;
            _drain.MouseFilter = MouseFilterEnum.Ignore;
        }

        foreach (var name in new[] { "In", "Level", "Out" })
        {
            var reading = new Label
            {
                Name = "Reading_" + name,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                ClipText = true,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                AutoTranslateMode = AutoTranslateModeEnum.Disabled,
                MouseFilter = MouseFilterEnum.Ignore,
                ThemeTypeVariation = "OptionLabel",
            };
            reading.AddThemeColorOverride("font_color", UiTheme.Palette("ink"));
            _readings.Add(name, reading);
            Board.AddChild(reading);
        }

        Handle.Drawing = DrawHandle;
    }

    protected override string Status(bool early) => Tr(
        !Play.CanWork ? "ui.taps.start"
        : Progress <= 0 ? "ui.taps.ready"
        : CupsIn == 0 ? "ui.taps.dry"
        : Progress < 1 ? "ui.taps.filling" : "ui.taps.still");

    protected override void Update()
    {
        _scale.Locked = Play.Settled;
        foreach (var tap in _taps)
        {
            tap.SetText(Number(int.Parse(Play.PlaceOf(tap.Name.ToString()["Tap_".Length..])!, CultureInfo.InvariantCulture)));
        }

        _drain.SetText(Tr(BothHoles ? "ui.taps.two" : "ui.taps.one"));
        _readings["In"].Text = Put("ui.taps.in", Progress > 0 ? Number(CupsIn) : "—");
        _readings["Out"].Text = Put("ui.taps.out", Progress > 0 ? Number(Shown(CupsOut)) : "—");
        _readings["Level"].Text = Put("ui.machine.mark", Play.PlaceOf(TapsMechanic.Level) is { } mark ? Number(int.Parse(mark, CultureInfo.InvariantCulture)) : "—")
            + "\n" + Put("ui.taps.level", Progress >= 1 ? Number(TapsMechanic.Settles(Play.Arrangement)) : "—");

        string Put(string key, string value) => Tr(key).Replace("{0}", value, StringComparison.Ordinal);
    }

    protected override void Arrange()
    {
        var single = _taps.Count == 1;
        for (var i = 0; i < _taps.Count; i++)
        {
            Lay(_taps[i], single ? BowlLeft + (BowlWidth - TapWidth) / 2 : i == 0 ? BowlLeft + 14 : BowlLeft + BowlWidth - TapWidth - 14, 0, TapWidth, TapsHeight);
            _taps[i].SetRoom(new Rect2(TapWidth - 54, 52, 44, 44), QuestionType + 4);
        }

        _scale.Measure = (Bottom - Rim + 12, PerMark);
        Lay(_scale, ScaleLeft, Rim - 12, ScaleWidth, Bottom - Rim + 30);
        Lay(_drain, BowlLeft, Bottom + 18, BowlWidth, DrainHeight - 20);
        _drain.SetRoom(new Rect2(176, 8, BowlWidth - 186, DrainHeight - 36), QuestionType);

        var wide = Board.Size.X - Side;
        var middle = (Rim + Bottom) / 2;
        MachinePart.FitTogether(
            [
                (_readings["In"], new Rect2(Mirror(Side, wide), 16, wide, 74)),
                (_readings["Level"], new Rect2(Mirror(Side, wide), Rim - 6, wide, middle - Rim - 6)),
                (_readings["Out"], new Rect2(Mirror(Side, wide), Bottom + 4, wide, 74)),
            ],
            QuestionType + 2);
        Lay(Handle, Side + (wide - 220) / 2, middle + 2, 220, 136);
        Handle.SetRoom(new Rect2(8, 86, 204, 44), QuestionType);

        // The taps in a row, the drain under them, the scale beside both and the handle last.
        for (var i = 0; i < _taps.Count; i++)
        {
            Link(_taps[i], _taps[i], single ? _taps[i] : _drain, i == 0 ? _taps[i] : _taps[i - 1], i + 1 < _taps.Count ? _taps[i + 1] : _scale);
        }

        Link(_drain, _taps[0], null, _drain, _scale);
        Link(_scale, _scale, _scale, _taps[^1], Handle);
        Link(Handle, Handle, null, _scale, Handle);
    }

    protected override void Paint()
    {
        var ink = UiTheme.Palette("ink");
        var left = Mirror(BowlLeft, BowlWidth);
        var bowl = new Rect2(left, Rim, BowlWidth, Bottom - Rim);
        Board.DrawRect(bowl, UiTheme.Palette("text") with { A = 0.6f });

        var surface = Bottom - Level * PerMark;
        if (Progress > 0)
        {
            foreach (var tap in _taps)
            {
                DrawStream(Board, tap.Position.X + SpoutX(tap), TapsHeight - 6, Mathf.Min(surface, Bottom), Cups(tap));
            }
        }

        if (Level > 0.02f)
        {
            Board.DrawRect(new Rect2(left, surface, BowlWidth, Bottom - surface), Water);
            var shift = UiTheme.ReducedMotion ? 0 : (float)_flow * 1.6f;
            for (var line = 0; line < 2 && surface + line * 16 + 6 < Bottom; line++)
            {
                var wave = Enumerable.Range(0, 43).Select(i => new Vector2(left + i * BowlWidth / 42, surface + line * 16 + 2.4f * Mathf.Sin(i * 0.75f + shift + line))).ToArray();
                Board.DrawPolyline(wave, line == 0 ? ink : UiTheme.Palette("text") with { A = 0.7f }, line == 0 ? 3 : 2, true);
            }
        }

        // The bowl: enamel with a rolled rim, over everything the water does.
        Vector2[] wall = [new(left, Rim), new(left, Bottom), new(left + BowlWidth, Bottom), new(left + BowlWidth, Rim)];
        for (var i = 0; i + 1 < wall.Length; i++)
        {
            Board.DrawLine(wall[i], wall[i + 1], ink, 11);
        }

        Board.DrawCircle(wall[1], 5.5f, ink, true, -1, true);
        Board.DrawCircle(wall[2], 5.5f, ink, true, -1, true);
        Board.DrawCircle(wall[0], 11, ink, true, -1, true);
        Board.DrawCircle(wall[3], 11, ink, true, -1, true);

        if (Play.PlaceOf(TapsMechanic.Level) is { } mark)
        {
            var y = Bottom - float.Parse(mark, CultureInfo.InvariantCulture) * PerMark;
            Board.DrawDashedLine(new Vector2(left + 8, y), new Vector2(left + BowlWidth - 8, y), UiTheme.Palette("accent"), 4, 11);
        }

        // As many cups under each number as run by in a minute.
        var wide = Board.Size.X - Side;
        DrawCups(Mirror(Side + wide / 2), 118, Progress > 0 ? CupsIn : 0);
        DrawCups(Mirror(Side + wide / 2), Bottom + 106, Progress > 0 ? Shown(CupsOut) : 0);
    }

    /// <summary>Whole cups only: the drain counts as many as the taps when the water has settled, and not before.</summary>
    private static int Shown(double cups) => (int)Math.Floor(cups + 1e-6);

    private int Cups(MachinePart tap) => int.Parse(Play.PlaceOf(tap.Name.ToString()["Tap_".Length..])!, CultureInfo.InvariantCulture);

    private float SpoutX(MachinePart tap) => Rtl ? tap.Size.X - 60 : 60;

    /// <summary>The next value, and after the last the first again.</summary>
    private void Turn(MachineMark setting)
    {
        if (!Play.Settled)
        {
            var values = setting.Values.ToList();
            Play.Put(setting.Id, values[(values.IndexOf(Play.PlaceOf(setting.Id)!) + 1) % values.Count]);
            Changed();
        }
    }

    /// <summary>Falling water, wider the more of it there is, with arrows that run along with it.</summary>
    private void DrawStream(CanvasItem on, float x, float top, float bottom, double cups)
    {
        if (cups < 0.1 || bottom - top < 4)
        {
            return;
        }

        var half = 2 + PerCup * (float)cups / 2;
        on.DrawRect(new Rect2(x - half, top, half * 2, bottom - top), Water);
        var arm = Mathf.Max(half, 7);
        for (var y = top + 4 + (UiTheme.ReducedMotion ? 0 : (float)(_flow * 90 % 34)); y + arm < bottom; y += 34)
        {
            on.DrawPolyline([new Vector2(x - arm, y), new Vector2(x, y + arm * 0.8f), new Vector2(x + arm, y)], UiTheme.Palette("ink"), 3, true);
        }
    }

    private void DrawCups(float centre, float y, int count)
    {
        var ink = UiTheme.Palette("ink");
        for (var i = 0; i < count; i++)
        {
            var x = centre + (i - (count - 1) / 2f) * 38;
            Board.DrawColoredPolygon([new(x - 12, y - 11), new(x + 12, y - 11), new(x + 8, y + 11), new(x - 8, y + 11)], Water);
            Board.DrawPolyline([new(x - 12, y - 11), new(x - 8, y + 11), new(x + 8, y + 11), new(x + 12, y - 11), new(x - 12, y - 11)], ink, 2.5f, true);
            Board.DrawArc(new Vector2(x + 12, y - 2), 6, -Mathf.Pi / 2, Mathf.Pi / 2, 10, ink, 2.5f, true);
        }
    }

    /// <summary>A brass tap from the side: its wheel turned further the more it lets out, and the cups a minute on a tag.</summary>
    private void DrawTap(MachinePart on, string id)
    {
        var ink = UiTheme.Palette("ink");
        var x = SpoutX(on);
        var away = Rtl ? -1 : 1;
        var brass = UiTheme.Palette("card").Darkened(0.28f);
        Pipe([new(x + 112 * away, 74), new(x, 74), new(x, 142)], 22);
        Pipe([new(x + 34 * away, 74), new(x + 34 * away, 34)], 12);
        on.DrawLine(new Vector2(x - 17, 143), new Vector2(x + 17, 143), ink, 7);
        on.DrawLine(new Vector2(x + 112 * away, 46), new Vector2(x + 112 * away, 102), ink, 8);

        var hub = new Vector2(x + 34 * away, 28);
        var turn = int.Parse(Play.PlaceOf(id)!, CultureInfo.InvariantCulture) * Mathf.Pi / 8;
        for (var spoke = 0; spoke < 2; spoke++)
        {
            var along = Vector2.FromAngle(turn + spoke * Mathf.Pi / 2);
            on.DrawLine(hub - along * 21, hub + along * 21, UiTheme.Palette("accent"), 9, true);
            on.DrawCircle(hub - along * 21, 6, UiTheme.Palette("accent"), true, -1, true);
            on.DrawCircle(hub + along * 21, 6, UiTheme.Palette("accent"), true, -1, true);
        }

        on.DrawCircle(hub, 6, ink, true, -1, true);

        // The tag, over the pipe that comes out of the wall.
        var tag = new Rect2(Rtl ? 10 : on.Size.X - 54, 52, 44, 44);
        on.DrawRect(tag, UiTheme.Palette("text"));
        on.DrawRect(tag, ink, false, on.IsHovered() ? 5 : 3);

        void Pipe(Vector2[] path, float width)
        {
            on.DrawPolyline(path, ink, width + 6, true);
            on.DrawCircle(path[1], (width + 6) / 2, ink, true, -1, true);
            on.DrawPolyline(path, brass, width, true);
            on.DrawCircle(path[1], width / 2, brass, true, -1, true);
        }
    }

    /// <summary>Two long thin pipes under the bowl; a plug with a ring shuts the second.</summary>
    private void DrawDrain(MachinePart on)
    {
        var ink = UiTheme.Palette("ink");
        for (var hole = 0; hole < (Play.Hand.Easier ? 1 : 2); hole++)
        {
            var x = 50 + hole * 74f;
            x = Rtl ? on.Size.X - x : x;
            var open = hole == 0 || BothHoles;
            on.DrawRect(new Rect2(x - 10, -14, 20, 62), UiTheme.Palette("text"));
            if (open && Progress > 0 && Level > 0.02f)
            {
                DrawStream(on, x, -12, on.Size.Y, CupsOut / (BothHoles ? 2 : 1));
            }

            on.DrawLine(new Vector2(x - 13, -14), new Vector2(x - 13, 48), ink, 5);
            on.DrawLine(new Vector2(x + 13, -14), new Vector2(x + 13, 48), ink, 5);
            if (!open)
            {
                on.DrawRect(new Rect2(x - 17, 42, 34, 14), UiTheme.Palette("accent"));
                on.DrawArc(new Vector2(x, 66), 9, 0, Mathf.Tau, 20, ink, 3, true);
            }
        }

        if (on.IsHovered() && on.MouseFilter != MouseFilterEnum.Ignore)
        {
            on.DrawRect(new Rect2(Vector2.Zero, on.Size).Grow(-3), ink, false, 2);
        }
    }

    /// <summary>The marks from the bowl's floor up: the player's is a red pointer, the water's own height a black bar.</summary>
    private void DrawScale(MachinePart on)
    {
        var ink = UiTheme.Palette("ink");
        var inner = Rtl ? on.Size.X - 4 : 4f;
        var inward = Rtl ? -1 : 1;
        var font = UiTheme.Shared.GetFont("font", "OptionLabel");
        var box = new Rect2(2, 2, on.Size.X - 4, on.Size.Y - 4);
        on.DrawRect(box, UiTheme.Palette("card").Lerp(UiTheme.Palette("text"), on.IsHovered() ? 0.9f : 0.5f));
        on.DrawRect(box, ink, false, 2);
        foreach (var value in _scale.Values)
        {
            var y = _scale.YOf(value);
            on.DrawLine(new Vector2(inner, y), new Vector2(inner + inward * 18, y), ink, 3);
            on.DrawString(font, new Vector2(inner + inward * 42 - 18, y + 9), Number(int.Parse(value, CultureInfo.InvariantCulture)), HorizontalAlignment.Center, 36, 26, ink);
        }

        if (Progress > 0)
        {
            on.DrawLine(new Vector2(inner + inward * 9, _scale.YOf(0f)), new Vector2(inner + inward * 9, _scale.YOf(Level)), ink, 9);
        }

        if (Play.PlaceOf(TapsMechanic.Level) is { } mark)
        {
            MachineScale.DrawPointer(on, on.Size.X - inner, _scale.YOf(mark), -inward);
        }
    }

    /// <summary>The stopcock before both taps: its lever lies across the pipe until the water runs.</summary>
    private void DrawHandle(MachinePart on)
    {
        var ink = UiTheme.Palette("ink");
        var hub = new Vector2(on.Size.X / 2, 46);
        on.DrawLine(hub + new Vector2(-78, 0), hub + new Vector2(78, 0), ink, 24);
        on.DrawLine(hub + new Vector2(-78, 0), hub + new Vector2(78, 0), Progress > 0 ? Water : UiTheme.Palette("text"), 14);
        on.DrawCircle(hub, 19, ink, true, -1, true);
        var along = Vector2.Up.Rotated(Mathf.Min(1, Progress * 6) * Mathf.Pi / 2);
        on.DrawLine(hub - along * 10, hub + along * 38, UiTheme.Palette(Play.CanWork || Play.Settled ? "accent" : "ink"), 13, true);
        DrawLatch(on, hub + new Vector2(0, -20));
    }
}
