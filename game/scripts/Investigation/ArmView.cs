using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Tutorial;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// The Long Arm: a beam with a heavy load at one end and a push at the other. The player chooses the pivot's place,
/// marks on the rule at each end how far it will go, and presses.
/// </summary>
public partial class ArmView : MachineView
{
    private const float Inset = 156;
    private const float Level = 196;
    private const float Ground = 318;
    private const float RuleWidth = 100;
    private const float RuleHeight = 326;
    private const float RulePad = 26;

    private readonly Dictionary<string, MachinePart> _rules = [];
    private readonly Dictionary<string, Label> _readings = [];
    private readonly List<MachinePart> _pivots = [];

    public ArmView(MachinePlay play)
        : base(play, "ui.lever.push", "ui.lever.reset")
    {
        Name = "ArmView";
    }

    public override Control FirstControl => Play.Settled ? Handle : _pivots.First(p => p.Name == "Pivot_" + Play.PlaceOf(ArmMechanic.Pivot));

    private static LeverModel Model => ArmMechanic.Model;

    private float PerCm => (Board.Size.X - 2 * Inset) / Model.LengthCm;

    /// <summary>The rules are drawn larger than the beam, so that their marks lie well apart for the mouse.</summary>
    private float RulePerCm => (RuleHeight - 2 * RulePad) / Machine.Machine.Marks(Play.Hand)[0].Values.Max(v => float.Parse(v, CultureInfo.InvariantCulture));

    private LeverReading Reading => ArmMechanic.Read(Play.Arrangement);

    protected override void Build()
    {
        foreach (var end in new[] { ArmMechanic.Load, ArmMechanic.Push })
        {
            var rule = new MachinePart { Name = "Rule_" + end, Drawing = on => DrawRule(on, end) };
            rule.GuiInput += input => Measure(rule, end, input);
            _rules.Add(end, rule);
            Board.AddChild(rule);
            var reading = new Label
            {
                Name = "Reading_" + end,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                ClipText = true,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                AutoTranslateMode = AutoTranslateModeEnum.Disabled,
                MouseFilter = MouseFilterEnum.Ignore,
                ThemeTypeVariation = "OptionLabel",
            };
            reading.AddThemeColorOverride("font_color", UiTheme.Palette("ink"));
            _readings.Add(end, reading);
            Board.AddChild(reading);
        }

        foreach (var place in Machine.Machine.Settings(Play.Hand)[0].Values)
        {
            var pivot = new MachinePart { Name = "Pivot_" + place, Drawing = on => DrawNotch(on, place) };
            pivot.Pressed += () => MovePivot(place);
            _pivots.Add(pivot);
            Board.AddChild(pivot);
        }

        Handle.Drawing = DrawHandle;
    }

    protected override string Status(bool early) => Tr(
        !Play.CanWork ? "ui.arm.start"
        : Progress < 1 ? "ui.arm.ready"
        : Reading.LoadTravel > 0 ? "ui.arm.rises" : "ui.arm.stays");

    protected override void Update()
    {
        foreach (var (end, label) in _readings)
        {
            var mark = Tr("ui.machine.mark").Replace("{0}", Play.PlaceOf(end) is { } marked ? Cm(marked) : "—", StringComparison.Ordinal);
            var moved = Tr("ui.machine.moved").Replace("{0}", Progress >= 1 ? Cm(Machine.Shown[end]) : "—", StringComparison.Ordinal);
            label.Text = $"{Tr(end == ArmMechanic.Load ? "ui.arm.load" : "ui.arm.push")}\n{mark}\n{moved}";
        }

        foreach (var pivot in _pivots)
        {
            pivot.SetText(Cm(pivot.Name.ToString()["Pivot_".Length..]));
        }
    }

    protected override void Arrange()
    {
        Lay(_rules[ArmMechanic.Load], 0, 0, RuleWidth, RuleHeight);
        Lay(_rules[ArmMechanic.Push], Board.Size.X - RuleWidth, 0, RuleWidth, RuleHeight);
        foreach (var pivot in _pivots)
        {
            var cm = int.Parse(pivot.Name.ToString()["Pivot_".Length..], CultureInfo.InvariantCulture);
            Lay(pivot, Inset + cm * PerCm - 54, Ground + 8, 108, 66);
            pivot.SetRoom(new Rect2(2, 18, 104, 44), QuestionType);
        }

        MachinePart.FitTogether(_pivots, QuestionType);

        const float top = Ground + 88;
        var tall = BoardHeight - top;
        var wide = (Board.Size.X - 150) / 2 - 8;
        MachinePart.FitTogether(
            [(_readings[ArmMechanic.Load], new Rect2(Mirror(0, wide), top, wide, tall)), (_readings[ArmMechanic.Push], new Rect2(Mirror(Board.Size.X - wide, wide), top, wide, tall))],
            QuestionType + 2);
        Lay(Handle, (Board.Size.X - 150) / 2, top + (tall - 128) / 2, 150, 128);
        Handle.SetRoom(new Rect2(6, 80, 138, 42), QuestionType);

        // One line of stops from end to end, with the handle under them.
        var (load, push) = (_rules[ArmMechanic.Load], _rules[ArmMechanic.Push]);
        Link(load, load, load, load, _pivots[0]);
        for (var i = 0; i < _pivots.Count; i++)
        {
            Link(_pivots[i], _pivots[i], Handle, i == 0 ? load : _pivots[i - 1], i + 1 < _pivots.Count ? _pivots[i + 1] : push);
        }

        Link(push, push, push, _pivots[^1], Handle);
        Link(Handle, (Control)FirstPivot(), null, load, push);

        MachinePart FirstPivot() => _pivots.First(p => p.Name == "Pivot_" + Play.PlaceOf(ArmMechanic.Pivot));
    }

    protected override void Paint()
    {
        var ink = UiTheme.Palette("ink");
        var red = UiTheme.Palette("accent");
        var reading = Reading;
        var sine = Progress * reading.LoadTravel / reading.LoadArm;
        var pivot = new Vector2(Mirror(Inset + reading.LoadArm * PerCm), Level + 13);
        var along = new Vector2((Rtl ? -1 : 1) * Mathf.Sqrt(1 - sine * sine), sine);
        var load = pivot - along * reading.LoadArm * PerCm + Vector2.Up * 13;
        var push = pivot + along * reading.EffortArm * PerCm + Vector2.Up * 13;

        Board.DrawLine(new Vector2(Mirror(RuleWidth + 10), Ground), new Vector2(Mirror(Board.Size.X - RuleWidth - 10), Ground), ink, 6);

        // The trestle the load rests on, until it is lifted.
        var rest = Mirror(Inset);
        Board.DrawLine(new Vector2(rest, Level + 16), new Vector2(rest - 20, Ground), ink, 5, true);
        Board.DrawLine(new Vector2(rest, Level + 16), new Vector2(rest + 20, Ground), ink, 5, true);
        Board.DrawLine(new Vector2(rest - 16, Level + 16), new Vector2(rest + 16, Level + 16), ink, 6);

        Board.DrawColoredPolygon([pivot, new Vector2(pivot.X - 34, Ground - 3), new Vector2(pivot.X + 34, Ground - 3)], red);
        Board.DrawLine(load, push, ink, 22, true);
        Board.DrawLine(load, push, UiTheme.Palette("card").Darkened(0.12f), 14, true);
        Board.DrawCircle(pivot, 8, ink, true, -1, true);

        // The load, a block with a ring; the push, an arrow.
        var foot = load + Vector2.Up * 11;
        Board.DrawCircle(foot + Vector2.Up * 78, 11, ink, false, 7, true);
        Board.DrawColoredPolygon([foot + new Vector2(-34, -70), foot + new Vector2(34, -70), foot + new Vector2(46, 0), foot + new Vector2(-46, 0)], ink);
        var tip = push + Vector2.Up * 13;
        Board.DrawLine(tip + Vector2.Up * 66, tip + Vector2.Up * 20, red, 13);
        Board.DrawColoredPolygon([tip + new Vector2(-19, -26), tip + new Vector2(19, -26), tip], red);

        var font = UiTheme.Shared.GetFont("font", "OptionLabel");
        Write(foot + new Vector2(0, -26), Kg(Model.LoadKg), UiTheme.Palette("text"));
        Write(tip + new Vector2(0, -76), Kg(Model.EffortKg), red);

        void Write(Vector2 at, string text, Color colour) =>
            Board.DrawString(font, at + new Vector2(-60, 0), text, HorizontalAlignment.Center, 120, 24, colour);
    }

    private string Cm(string cm) => Tr("ui.lever.cm").Replace("{0}", Number(int.Parse(cm, CultureInfo.InvariantCulture)), StringComparison.Ordinal);

    private string Kg(int kg) => Tr("ui.lever.kg").Replace("{0}", Number(kg), StringComparison.Ordinal);

    private void MovePivot(string place)
    {
        if (!Play.Settled)
        {
            Play.Put(ArmMechanic.Pivot, place);
            Changed();
        }
    }

    /// <summary>The mark moves with up and down, a click or a drag along the rule.</summary>
    private void Measure(MachinePart rule, string end, InputEvent input)
    {
        if (Play.Settled)
        {
            return;
        }

        var values = Machine.Machine.Marks(Play.Hand).First(m => m.Id == end).Values;
        var now = Play.PlaceOf(end) is { } marked ? values.ToList().IndexOf(marked) : -1;
        var next = now;
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } or InputEventMouseMotion { ButtonMask: MouseButtonMask.Left })
        {
            var y = ((InputEventMouse)input).Position.Y;
            var cm = (end == ArmMechanic.Load ? rule.Size.Y - RulePad - y : y - RulePad) / RulePerCm;
            next = values.Select((v, i) => (Off: Mathf.Abs(float.Parse(v, CultureInfo.InvariantCulture) - cm), i)).Min().i;
        }
        else
        {
            // Outward is up at the load and down at the push.
            var step = input.IsActionPressed("ui_up", true) ? 1 : input.IsActionPressed("ui_down", true) ? -1 : 0;
            if (step == 0)
            {
                return;
            }

            rule.AcceptEvent();
            step = end == ArmMechanic.Load ? step : -step;
            next = now < 0 ? 1 : Math.Clamp(now + step, 0, values.Count - 1);
        }

        if (next != now)
        {
            Play.Put(end, values[next]);
            Changed();
        }
    }

    /// <summary>A rule with its ready marks: the forecast is a red pointer and a dashed line, what happened a solid black bar.</summary>
    private void DrawRule(MachinePart on, string end)
    {
        var ink = UiTheme.Palette("ink");
        var red = UiTheme.Palette("accent");
        var upward = end == ArmMechanic.Load ? -1 : 1;
        var zero = upward < 0 ? on.Size.Y - RulePad : RulePad;

        // The scale runs along the side towards the beam.
        var inner = Rtl == (end == ArmMechanic.Load) ? 6f : on.Size.X - 6;
        var inward = inner < on.Size.X / 2 ? 1 : -1;
        var font = UiTheme.Shared.GetFont("font", "OptionLabel");
        float Y(float cm) => zero + upward * cm * RulePerCm;
        on.DrawRect(new Rect2(3, 3, on.Size.X - 6, on.Size.Y - 6), UiTheme.Palette("card").Lerp(UiTheme.Palette("text"), on.IsHovered() ? 0.9f : 0.5f));
        on.DrawRect(new Rect2(3, 3, on.Size.X - 6, on.Size.Y - 6), ink, false, 2);
        foreach (var value in Machine.Machine.Marks(Play.Hand).First(m => m.Id == end).Values)
        {
            var y = Y(float.Parse(value, CultureInfo.InvariantCulture));
            on.DrawLine(new Vector2(inner, y), new Vector2(inner + inward * (value == "0" ? 26 : 15), y), ink, value == "0" ? 4 : 3);
            var wide = on.Size.X - 74;
            on.DrawString(font, new Vector2(inner + inward * (52 + wide / 2) - wide / 2, y + 8), Number(int.Parse(value, CultureInfo.InvariantCulture)), HorizontalAlignment.Center, wide, 22, ink);
        }

        if (Progress > 0)
        {
            var travel = Progress * float.Parse(Machine.Shown[end], CultureInfo.InvariantCulture);
            var x = inner + inward * 24;
            on.DrawLine(new Vector2(x, Y(0)), new Vector2(x, Y(travel)), ink, 9);
            on.DrawLine(new Vector2(x - 9, Y(travel)), new Vector2(x + 9, Y(travel)), ink, 5);
        }

        if (Play.PlaceOf(end) is { } mark)
        {
            var y = Y(float.Parse(mark, CultureInfo.InvariantCulture));
            var outer = on.Size.X - inner;
            on.DrawDashedLine(new Vector2(inner + inward * 36, y), new Vector2(inner, y), red, 4, 7);
            on.DrawColoredPolygon([new Vector2(outer, y - 11), new Vector2(outer + -inward * 18, y), new Vector2(outer, y + 11)], red);
        }
    }

    private void DrawNotch(MachinePart on, string place)
    {
        var chosen = Play.PlaceOf(ArmMechanic.Pivot) == place;
        var middle = on.Size.X / 2;
        Vector2[] peak = [new(middle, 2), new(middle + 11, 15), new(middle - 11, 15)];
        if (chosen)
        {
            on.DrawColoredPolygon(peak, UiTheme.Palette("accent"));
        }
        else
        {
            on.DrawPolyline([.. peak, peak[0]], UiTheme.Palette("ink"), 2, true);
        }
    }

    /// <summary>A plate pressed down on its spring.</summary>
    private void DrawHandle(MachinePart on)
    {
        var ink = UiTheme.Palette("ink");
        var middle = on.Size.X / 2;
        var y = Mathf.Lerp(20, 50, Progress);
        on.DrawLine(new Vector2(middle, y), new Vector2(middle, 68), ink, 10);
        on.DrawLine(new Vector2(middle - 40, 70), new Vector2(middle + 40, 70), ink, 7);
        on.DrawLine(new Vector2(middle - 30, y), new Vector2(middle + 30, y), UiTheme.Palette(Play.CanWork || Play.Settled ? "accent" : "ink"), 14);
        DrawLatch(on, new Vector2(middle, 44));
    }
}
