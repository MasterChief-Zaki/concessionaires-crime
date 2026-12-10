using System;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// A settings row that cycles through a short list: left/right (keys, d-pad, stick) step
/// through values, click or accept steps forward. The value text comes from a callback so
/// it can follow the current language.
/// </summary>
public partial class CycleRow : Button
{
    private readonly string _labelKey;
    private readonly Func<string> _valueText;
    private readonly Action<int> _step;
    private Label _value = null!;

    public CycleRow(string labelKey, Func<string> valueText, Action<int> step)
    {
        _labelKey = labelKey;
        _valueText = valueText;
        _step = step;
        Name = labelKey.Replace('.', '_');
    }

    public override void _Ready()
    {
        ThemeTypeVariation = "OptionRow";
        FocusMode = FocusModeEnum.All;
        CustomMinimumSize = new Vector2(0, 66);
        MouseDefaultCursorShape = CursorShape.PointingHand;
        MouseEntered += () => GrabFocus();
        Pressed += () => _step(1);

        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.SetAnchorsPreset(LayoutPreset.FullRect);
        row.OffsetLeft = 22;
        row.OffsetRight = -22;
        row.AddThemeConstantOverride("separation", 14);
        AddChild(row);

        row.AddChild(new Label
        {
            Text = _labelKey,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        });
        row.AddChild(Arrow("‹"));
        _value = new Label
        {
            ThemeTypeVariation = "OptionValue",
            CustomMinimumSize = new Vector2(260, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        row.AddChild(_value);
        row.AddChild(Arrow("›"));
        Refresh();
    }

    public void Refresh()
    {
        if (_value is not null)
        {
            _value.Text = _valueText();
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event.IsActionPressed("ui_left", allowEcho: true))
        {
            _step(-1);
            AcceptEvent();
        }
        else if (@event.IsActionPressed("ui_right", allowEcho: true))
        {
            _step(1);
            AcceptEvent();
        }
    }

    private static Label Arrow(string glyph) => new()
    {
        Text = glyph,
        ThemeTypeVariation = "OptionValue",
        Modulate = new Color(UiPalette.Gold, 0.95f),
        VerticalAlignment = VerticalAlignment.Center,
        AutoTranslateMode = AutoTranslateModeEnum.Disabled,
        MouseFilter = MouseFilterEnum.Ignore,
    };
}
