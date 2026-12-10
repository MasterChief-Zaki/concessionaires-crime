using System;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// A stepper row: a centred value between two painted triangles. The previous arrow points
/// to the reading start. Arrow keys step; a click on an arrow steps that way; Enter or a
/// click elsewhere steps forward. The value text comes from a callback so it can follow
/// the current language.
/// </summary>
public partial class CycleRow : OptionRow
{
    private readonly Func<string> _valueText;
    private readonly Action<int> _step;
    private Label _value = null!;

    public CycleRow(string labelKey, Func<string> valueText, Action<int> step)
        : base(labelKey)
    {
        _valueText = valueText;
        _step = step;
    }

    public CycleRow()
        : this(string.Empty, () => string.Empty, _ => { })
    {
    }

    public override void Refresh()
    {
        if (_value is not null)
        {
            _value.Text = _valueText();
        }
    }

    protected override void BuildControl(HBoxContainer row)
    {
        var stepper = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ShrinkEnd };
        stepper.AddThemeConstantOverride("separation", 14);
        row.AddChild(stepper);
        stepper.AddChild(new StepArrow(forward: false, () => Step(-1, false)));
        _value = new Label
        {
            ThemeTypeVariation = "OptionValue",
            CustomMinimumSize = new Vector2(150, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        stepper.AddChild(_value);
        stepper.AddChild(new StepArrow(forward: true, () => Step(1, false)));
    }

    protected override void Step(int direction, bool fine)
    {
        GrabFocus();
        _step(direction);
    }
}
