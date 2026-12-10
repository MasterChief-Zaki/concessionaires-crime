using System;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// A slider row: a 10 px lamp-black track with a crimson fill from the reading start, the
/// ticket-punch thumb, and the value at the end in tabular figures. The row owns focus;
/// arrows step coarsely, Shift + arrow finely, and the mouse can drag the slider.
/// </summary>
public partial class SliderRow : OptionRow
{
    private readonly double _min;
    private readonly double _max;
    private readonly double _step;
    private readonly double _coarse;
    private readonly Func<double> _get;
    private readonly Action<double> _set;
    private readonly Func<double, string> _format;
    private HSlider _slider = null!;
    private Label _value = null!;

    public SliderRow(string labelKey, double min, double max, double step, double coarse,
        Func<double> get, Action<double> set, Func<double, string> format)
        : base(labelKey)
    {
        _min = min;
        _max = max;
        _step = step;
        _coarse = coarse;
        _get = get;
        _set = set;
        _format = format;
    }

    public SliderRow()
        : this(string.Empty, 0, 1, 0.01, 0.05, () => 0, _ => { }, _ => string.Empty)
    {
    }

    public override void Refresh()
    {
        if (_slider is null)
        {
            return;
        }

        var v = _get();
        _slider.SetValueNoSignal(v);
        _value.Text = _format(v);
    }

    protected override void BuildControl(HBoxContainer row)
    {
        _slider = new HSlider
        {
            MinValue = _min,
            MaxValue = _max,
            Step = _step,
            CustomMinimumSize = new Vector2(210, 32),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        _slider.ValueChanged += v =>
        {
            _value.Text = _format(v);
            _set(v);
        };
        _slider.MouseEntered += () => GrabFocus();
        row.AddChild(_slider);
        _value = new Label
        {
            ThemeTypeVariation = "OptionValue",
            CustomMinimumSize = new Vector2(76, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        row.AddChild(_value);
    }

    protected override void Step(int direction, bool fine)
    {
        var amount = fine ? _step : _coarse;
        _slider.Value = Mathf.Clamp(Math.Round((_slider.Value + direction * amount) / _step) * _step, _min, _max);
    }

    protected override void Accept()
    {
    }
}
