using System;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Tutorial;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>A working diagram on the back of the paper. All positions are measured from the load.</summary>
public partial class LeverTryOut : TryOutView
{
    private const float Inset = 88;
    private readonly LeverModel _model;
    private readonly Control _drawing = new()
    {
        Name = "Lever",
        // Keep the readings against the diagram. Leave room for either end to swing.
        CustomMinimumSize = new Vector2(860, 356),
        MouseDefaultCursorShape = CursorShape.Hsize,
    };
    private readonly CardButton _push = new("ui.lever.push") { SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
    private readonly Label _result = Caption();
    private readonly Label _loadArm = Caption();
    private readonly Label _effortArm = Caption();
    private readonly Label _loadTravel = Caption();
    private readonly Label _effortTravel = Caption();
    private Tween? _motion;
    private float _tilt;
    private bool _pressed;

    public LeverTryOut(LeverModel model)
    {
        _model = model;
        Reading = model.Push(model.LengthCm / 2);
    }

    public override Control FirstControl => _push;

    internal LeverReading Reading { get; private set; }

    private float PixelsPerCm => (_drawing.Size.X - 2 * Inset) / _model.LengthCm;
    private int Direction => IsLayoutRtl() ? -1 : 1;

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", 4);
        var instruction = Caption("ui.lever.move");
        instruction.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddChild(instruction);
        AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill });
        AddRow(Caption("ui.lever.load"), "", Caption("ui.lever.effort"));
        AddRow(Caption(Measure("ui.lever.kg", _model.LoadKg)), "", Caption(Measure("ui.lever.kg", _model.EffortKg)));
        AddChild(_drawing);
        _drawing.Draw += DrawLever;
        _drawing.GuiInput += Slide;
        AddRow(_loadArm, "ui.lever.arms", _effortArm);
        AddRow(_loadTravel, "ui.lever.travel", _effortTravel);
        AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill });
        AddChild(_result);
        PanelType.Note(_result);
        _result.AddThemeColorOverride("font_color", UiTheme.Palette("accent"));
        AddChild(_push);
        _push.GuiInput += Step;
        _push.Pressed += () => UpdateLever(Reading, !_pressed);
        UpdateLever(Reading, false);
    }

    private static Label Caption(string text = "")
    {
        var label = new Label
        {
            Text = text,
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        PanelType.Reading(label);
        return label;
    }

    // Godot mirrors the columns. The drawing and input use that same direction.
    private void AddRow(Label load, string title, Label effort)
    {
        var row = new HBoxContainer();
        var centre = Caption(title);
        centre.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        foreach (var label in new[] { load, effort })
        {
            label.CustomMinimumSize = new Vector2(Inset * 2, 0);
            PanelType.Typed(label, 26);
        }

        row.AddChild(load);
        row.AddChild(centre);
        row.AddChild(effort);
        AddChild(row);
    }

    private string Measure(string unit, int value) =>
        Tr(unit).Replace("{0}", NumberFormat.Integer(value, SettingsService.Instance.CurrentLocale), StringComparison.Ordinal);

    private string Travel(int cm) => (cm > 0 ? "↑ " : cm < 0 ? "↓ " : "") + Measure("ui.lever.cm", Math.Abs(cm));

    private void Step(InputEvent input)
    {
        var delta = input.IsActionPressed("ui_left", true) ? -1 : input.IsActionPressed("ui_right", true) ? 1 : 0;
        if (delta != 0)
        {
            _push.AcceptEvent();
            MoveBlock(Reading.LoadArm + Direction * delta * LeverModel.StepCm);
        }
    }

    private void Slide(InputEvent input)
    {
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }
            or InputEventMouseMotion { ButtonMask: MouseButtonMask.Left })
        {
            _push.GrabFocus();
            var x = ((InputEventMouse)input).Position.X;
            var fromLoad = Direction > 0 ? x : _drawing.Size.X - x;
            MoveBlock(Mathf.RoundToInt((fromLoad - Inset) / PixelsPerCm));
            _drawing.AcceptEvent();
        }
    }

    private void MoveBlock(int cm)
    {
        var next = _model.Push(cm);
        if (next != Reading)
        {
            UpdateLever(next, false);
        }
    }

    private void UpdateLever(LeverReading reading, bool pressed)
    {
        Reading = reading;
        _pressed = pressed;
        _loadArm.Text = Measure("ui.lever.cm", reading.LoadArm);
        _effortArm.Text = Measure("ui.lever.cm", reading.EffortArm);
        _loadTravel.Text = pressed ? Travel(reading.LoadTravel) : "—";
        _effortTravel.Text = pressed ? Travel(reading.EffortTravel) : "—";
        _push.Text = pressed ? "ui.lever.reset" : "ui.lever.push";
        _result.Text = !pressed ? "" : reading switch
        {
            { Balance: LeverBalance.Level } => "ui.lever.level",
            { LoadTravel: > 0 } => "ui.lever.rises",
            { LoadTravel: < 0 } => "ui.lever.falls",
            _ => "ui.lever.still",
        };

        _motion?.Kill();
        var target = pressed ? (float)reading.LoadTravel / reading.LoadArm : 0;
        if (UiTheme.ReducedMotion || !pressed || target == 0)
        {
            Tilt(target);
            return;
        }

        _motion = CreateTween();
        _motion.TweenMethod(Callable.From<float>(Tilt), _tilt, target, 0.35).SetTrans(Tween.TransitionType.Sine);
    }

    private void Tilt(float sine)
    {
        _tilt = sine;
        _drawing.QueueRedraw();
    }

    private void DrawLever()
    {
        var ink = UiTheme.Palette("ink");
        var red = UiTheme.Palette("accent");
        var rule = ink with { A = 0.5f };
        var width = _drawing.Size.X;
        const float y = 196;
        var pivot = new Vector2(Direction > 0 ? Inset + PixelsPerCm * Reading.LoadArm : width - Inset - PixelsPerCm * Reading.LoadArm, y);
        var along = new Vector2(Direction * Mathf.Sqrt(1 - _tilt * _tilt), _tilt);
        var load = pivot - along * (PixelsPerCm * Reading.LoadArm);
        var effort = pivot + along * (PixelsPerCm * Reading.EffortArm);

        _drawing.DrawDashedLine(new Vector2(10, y), new Vector2(width - 10, y), rule, 3, 9);
        DrawWeight(load, y, 144, ink);
        DrawWeight(effort, y, 100, red);
        _drawing.DrawLine(load, effort, ink, 26, true);
        for (var cm = 0; cm <= _model.LengthCm; cm += LeverModel.StepCm)
        {
            if (cm * PixelsPerCm < 74 || (_model.LengthCm - cm) * PixelsPerCm < 52)
            {
                continue;
            }

            var tick = pivot + along * (PixelsPerCm * (cm - Reading.LoadArm));
            var length = cm % 50 == 0 ? 34 : 24;
            _drawing.DrawLine(tick, tick + Vector2.Up * length, ink, 4, true);
        }

        var foot = pivot + Vector2.Down * 96;
        _drawing.DrawColoredPolygon([pivot, foot + Vector2.Left * 66, foot + Vector2.Right * 66], red);
        _drawing.DrawCircle(pivot, 22, red, true, -1, true);
        _drawing.DrawCircle(pivot, 9, ink, true, -1, true);
        _drawing.DrawLine(foot + Vector2.Left * 74, foot + Vector2.Right * 74, ink, 7);
        foreach (var sign in new[] { -1, 1 })
        {
            var tip = foot + new Vector2(sign * 60, 32);
            _drawing.DrawLine(tip, tip - new Vector2(sign * 56, 0), red, 5);
            _drawing.DrawPolyline([tip - new Vector2(sign * 15, 13), tip, tip - new Vector2(sign * 15, -13)], red, 5, true);
        }
    }

    private void DrawWeight(Vector2 end, float level, float size, Color colour)
    {
        var centre = end + Vector2.Up * (size * 0.32f + 15);
        var ring = end + Vector2.Up * (size * 0.64f + 19);
        _drawing.DrawCircle(ring, size * 0.14f, colour, false, 10, true);
        var top = new Vector2(size * 0.33f, -size * 0.32f);
        var bottom = new Vector2(size * 0.5f, size * 0.32f);
        _drawing.DrawColoredPolygon([centre + top, centre + bottom, centre + bottom.Reflect(Vector2.Down), centre + top.Reflect(Vector2.Down)], colour);
        if (!Mathf.IsEqualApprox(end.Y, level))
        {
            var x = end.X < _drawing.Size.X / 2 ? 12 : _drawing.Size.X - 12;
            _drawing.DrawLine(new Vector2(x, level), new Vector2(x, end.Y), colour, 5);
            foreach (var height in new[] { level, end.Y })
            {
                _drawing.DrawLine(new Vector2(x - 10, height), new Vector2(x + 10, height), colour, 4);
            }
        }
    }
}
