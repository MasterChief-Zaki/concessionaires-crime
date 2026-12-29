using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Chapter;

/// <summary>"Turn the page" and its key in a ruled box, at the outer foot of the page, in ink like the rest.</summary>
public partial class TurnHint : HBoxContainer
{
    private const float BelowText = 14f;

    private readonly Rect2 _area;
    private Label _key = null!;
    private bool _gamepad;

    /// <param name="area">Where the text of its page stands.</param>
    public TurnHint(Rect2 area)
    {
        _area = area;
    }

    public TurnHint()
    {
    }

    public override void _Ready()
    {
        Name = "TurnHint";
        MouseFilter = MouseFilterEnum.Ignore;
        var rtl = SettingsService.Instance.CurrentLocale.IsRightToLeft;
        LayoutDirection = rtl ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr;
        Alignment = AlignmentMode.End;
        AddThemeConstantOverride("separation", 12);
        Size = new Vector2(_area.Size.X, 36);
        Position = new Vector2(_area.Position.X, _area.End.Y + BelowText);

        var ink = UiTheme.Palette("ink");
        var words = new Label { Text = "ui.closing.turn_page", ThemeTypeVariation = "HintLabel", VerticalAlignment = VerticalAlignment.Center, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        words.AddThemeColorOverride("font_color", ink);
        words.AddThemeFontSizeOverride("font_size", Mathf.Max(ChapterType.Smallest, words.GetThemeFontSize("font_size", "HintLabel")));
        AddChild(words);
        _key = new Label
        {
            ThemeTypeVariation = "HintKey",
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            TextDirection = TextDirection.Ltr,
        };
        _key.AddThemeColorOverride("font_color", ink);
        _key.AddThemeStyleboxOverride("normal", new StyleBoxFlat
        {
            DrawCenter = false,
            BorderColor = ink,
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            ContentMarginLeft = 9,
            ContentMarginRight = 9,
            ContentMarginTop = 3,
            ContentMarginBottom = 3,
        });
        AddChild(_key);
        NameKey();
    }

    /// <summary>Names the key of the device in the player's hands.</summary>
    public void Follow(InputEvent @event)
    {
        var pad = InputDevice.IsPad(@event, _gamepad);
        if (pad != _gamepad)
        {
            _gamepad = pad;
            NameKey();
        }
    }

    private void NameKey() => _key.Text = _gamepad ? "A" : Tr("ui.key.enter").ToUpperInvariant();
}
