using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>Small "Enter Select · Esc Back" legend that follows the last-used device.</summary>
public partial class InputHints : HBoxContainer
{
    private Label _selectKey = null!;
    private Label _backKey = null!;
    private bool _gamepad;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 12);
        _selectKey = Key();
        AddChild(_selectKey);
        AddChild(new Label { Text = "ui.hint.select", ThemeTypeVariation = "HintLabel" });
        AddChild(new Control { CustomMinimumSize = new Vector2(26, 0), MouseFilter = MouseFilterEnum.Ignore });
        _backKey = Key();
        AddChild(_backKey);
        AddChild(new Label { Text = "ui.hint.back", ThemeTypeVariation = "HintLabel" });
        Refresh();
    }

    public override void _Input(InputEvent @event)
    {
        var pad = @event switch
        {
            InputEventJoypadButton => true,
            InputEventJoypadMotion m => Mathf.Abs(m.AxisValue) > 0.4f ? true : _gamepad,
            InputEventKey or InputEventMouseButton => false,
            InputEventMouseMotion mm => mm.Relative.LengthSquared() > 4f ? false : _gamepad,
            _ => _gamepad,
        };
        if (pad != _gamepad)
        {
            _gamepad = pad;
            Refresh();
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged && _selectKey is not null)
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        _selectKey.Text = _gamepad ? "A" : Tr("ui.key.enter");
        _backKey.Text = _gamepad ? "B" : Tr("ui.key.esc");
    }

    private static Label Key() => new()
    {
        ThemeTypeVariation = "HintKey",
        AutoTranslateMode = AutoTranslateModeEnum.Disabled,
        VerticalAlignment = VerticalAlignment.Center,
    };
}
