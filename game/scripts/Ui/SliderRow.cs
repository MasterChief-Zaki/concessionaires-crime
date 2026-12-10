using System;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>A settings row with a label, a slider and its value. The slider owns focus.</summary>
public partial class SliderRow : PanelContainer
{
    private readonly string _labelKey;
    private readonly double _min;
    private readonly double _max;
    private readonly double _step;
    private readonly double _keyStep;
    private readonly Func<double> _get;
    private readonly Action<double> _set;
    private readonly Func<double, string> _format;
    private Label _value = null!;
    private StyleBox _normal = null!;
    private StyleBox _focus = null!;

    public SliderRow(string labelKey, double min, double max, double step, double keyStep,
        Func<double> get, Action<double> set, Func<double, string> format)
    {
        _labelKey = labelKey;
        _min = min;
        _max = max;
        _step = step;
        _keyStep = keyStep;
        _get = get;
        _set = set;
        _format = format;
        Name = labelKey.Replace('.', '_');
    }

    public HSlider Slider { get; private set; } = null!;

    public override void _Ready()
    {
        _normal = GetThemeStylebox("normal", "OptionRow");
        _focus = GetThemeStylebox("focus", "OptionRow");
        AddThemeStyleboxOverride("panel", _normal);
        CustomMinimumSize = new Vector2(0, 66);
        MouseFilter = MouseFilterEnum.Pass;

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 18);
        AddChild(row);
        row.AddChild(new Label
        {
            Text = _labelKey,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        });
        Slider = new HSlider
        {
            MinValue = _min,
            MaxValue = _max,
            Step = _step,
            CustomMinimumSize = new Vector2(300, 32),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            FocusMode = FocusModeEnum.All,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        row.AddChild(Slider);
        _value = new Label
        {
            ThemeTypeVariation = "OptionValue",
            CustomMinimumSize = new Vector2(110, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        row.AddChild(_value);

        Slider.GuiInput += e =>
        {
            var dir = e.IsActionPressed("ui_left", allowEcho: true) ? -1 : e.IsActionPressed("ui_right", allowEcho: true) ? 1 : 0;
            if (dir != 0)
            {
                if (Slider.IsLayoutRtl())
                {
                    dir = -dir;
                }

                Slider.Value = Mathf.Clamp(Slider.Value + dir * _keyStep, _min, _max);
                Slider.AcceptEvent();
            }
        };
        Slider.FocusEntered += () => AddThemeStyleboxOverride("panel", _focus);
        Slider.FocusExited += () => AddThemeStyleboxOverride("panel", _normal);
        Slider.ValueChanged += v =>
        {
            _value.Text = _format(v);
            _set(v);
        };
        MouseEntered += () => Slider.GrabFocus();
        Refresh();
    }

    public void Refresh()
    {
        if (Slider is null)
        {
            return;
        }

        var v = _get();
        Slider.SetValueNoSignal(v);
        _value.Text = _format(v);
    }

    public void FocusSlider() => Slider.GrabFocus();
}
