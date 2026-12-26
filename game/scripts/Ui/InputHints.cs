using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// The hint bar: key caps (cream painted tabs) each followed by a verb, 30 px between pairs.
/// Key names stay Latin in every language. Gamepad glyphs replace the key caps when a pad
/// was the last device used.
/// </summary>
public partial class InputHints : HBoxContainer
{
    private Label _selectKey = null!;
    private Label _backKey = null!;
    private Label? _submitKey;
    private Label? _lookKey;
    private Label? _lookVerb;
    private bool _gamepad;

    /// <summary>Also shows the submit shortcut (Ctrl+Enter on a keyboard, Start on a pad), for panels with a box to write in. Set before the bar enters the tree.</summary>
    public bool Submit { get; set; }

    /// <summary>
    /// Also shows the key that puts the cards aside to look at the examined prop, and back (Tab on a keyboard, Y on a
    /// pad). Set before the bar enters the tree.
    /// </summary>
    public bool Look { get; set; }

    /// <summary>The cards are aside: the look key now reads "Back to the puzzle", and the others step aside.</summary>
    public void ShowLooking(bool looking)
    {
        if (_lookVerb is not null)
        {
            _lookVerb.Text = looking ? "ui.hint.back_to_puzzle" : "ui.hint.look_at_prop";
        }

        foreach (var key in new[] { _selectKey, _submitKey })
        {
            if (key?.GetParent() is Control pair)
            {
                pair.Visible = !looking;
            }
        }
    }

    /// <summary>Shows or hides the select key, for a card on which nothing has the focus.</summary>
    public void ShowSelect(bool shown)
    {
        if (_selectKey.GetParent() is Control pair)
        {
            pair.Visible = shown;
        }
    }

    /// <summary>Shows or hides the submit shortcut, for a panel with a step where it does nothing.</summary>
    public void ShowSubmit(bool shown)
    {
        if (_submitKey?.GetParent() is Control pair)
        {
            pair.Visible = shown;
        }
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 30);
        _selectKey = Pair("ui.hint.select");
        _backKey = Pair("ui.hint.back");
        _submitKey = Submit ? Pair("ui.hint.submit") : null;
        if (Look)
        {
            _lookKey = Pair("ui.hint.look_at_prop");
            _lookVerb = (Label)_lookKey.GetParent().GetChild(1);
        }

        Refresh();
    }

    public override void _Input(InputEvent @event)
    {
        var pad = InputDevice.IsPad(@event, _gamepad);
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

    private Label Pair(string verbKey)
    {
        var pair = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        pair.AddThemeConstantOverride("separation", 10);
        AddChild(pair);
        var key = new Label
        {
            ThemeTypeVariation = "HintKey",
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            TextDirection = TextDirection.Ltr,
        };
        pair.AddChild(key);
        pair.AddChild(new Label
        {
            Text = verbKey,
            ThemeTypeVariation = "HintLabel",
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        });
        return key;
    }

    private void Refresh()
    {
        _selectKey.Text = _gamepad ? "A" : Tr("ui.key.enter").ToUpperInvariant();
        _backKey.Text = _gamepad ? "B" : Tr("ui.key.esc").ToUpperInvariant();
        if (_submitKey is not null)
        {
            _submitKey.Text = _gamepad ? "START" : "CTRL+ENTER";
        }

        if (_lookKey is not null)
        {
            _lookKey.Text = _gamepad ? "Y" : Tr("ui.key.tab").ToUpperInvariant();
        }
    }
}
