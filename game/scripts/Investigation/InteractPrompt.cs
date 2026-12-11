using Concessionaire.Core.Settings;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// The interact prompt, styled as the hint bar (<see cref="InputHints"/>): a cream key cap
/// ("E", or the pad's "X") then the verb, on a lamp-black band like the subtitles', just below
/// the centre of the screen. It fades in when the investigator looks at something in reach
/// and out when they look away. A small ink dot marks the centre, to aim by. Mirrored in Arabic.
/// </summary>
public partial class InteractPrompt : Control
{
    private const double Fade = 0.14;

    private PanelContainer _band = null!;
    private Label _key = null!;
    private Label _verb = null!;
    private Tween? _tween;
    private SettingsService? _settings;
    private bool _gamepad;
    private string? _shownVerb;

    /// <summary>The verb key on show, or null when hidden.</summary>
    public string? Verb => _shownVerb;

    public override void _Ready()
    {
        Name = "InteractPrompt";
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        var dot = new ColorRect
        {
            Name = "Aim",
            Color = UiTheme.Palette("text") with { A = 0.55f },
            Size = new Vector2(4, 4),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        dot.AnchorLeft = dot.AnchorRight = dot.AnchorTop = dot.AnchorBottom = 0.5f;
        dot.OffsetLeft = dot.OffsetTop = -2f;
        dot.OffsetRight = dot.OffsetBottom = 2f;
        AddChild(dot);

        _band = new PanelContainer { Name = "Band", MouseFilter = MouseFilterEnum.Ignore, Modulate = new Color(1, 1, 1, 0) };
        _band.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = UiTheme.Palette("scrim") with { A = 0.72f },
            ContentMarginLeft = 18,
            ContentMarginRight = 22,
            ContentMarginTop = 9,
            ContentMarginBottom = 9,
        });
        AddChild(_band);
        _band.AnchorLeft = _band.AnchorRight = 0.5f;
        _band.AnchorTop = _band.AnchorBottom = 0.5f;
        _band.GrowHorizontal = GrowDirection.Both;
        _band.GrowVertical = GrowDirection.End;
        _band.OffsetTop = _band.OffsetBottom = 64f;

        var pair = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        pair.AddThemeConstantOverride("separation", 10);
        _band.AddChild(pair);
        _key = new Label
        {
            ThemeTypeVariation = "HintKey",
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            TextDirection = TextDirection.Ltr,
        };
        pair.AddChild(_key);
        _verb = new Label { ThemeTypeVariation = "HintLabel", VerticalAlignment = VerticalAlignment.Center, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        pair.AddChild(_verb);

        ApplyDirection();
        RefreshKey();
        _settings = SettingsService.Instance;
        _settings.Changed += OnSettingsChanged;
    }

    public override void _ExitTree()
    {
        if (_settings is not null)
        {
            _settings.Changed -= OnSettingsChanged;
        }
    }

    public override void _Input(InputEvent @event)
    {
        var pad = @event switch
        {
            InputEventJoypadButton => true,
            InputEventJoypadMotion m => Mathf.Abs(m.AxisValue) > 0.4f || _gamepad,
            InputEventKey or InputEventMouseButton => false,
            InputEventMouseMotion mm => !(mm.Relative.LengthSquared() > 4f) && _gamepad,
            _ => _gamepad,
        };
        if (pad != _gamepad)
        {
            _gamepad = pad;
            RefreshKey();
        }
    }

    /// <summary>Shows the prompt with <paramref name="verbKey"/> (a <c>ui.interact.*</c> key), or hides it when null.</summary>
    public void Show(string? verbKey)
    {
        if (verbKey == _shownVerb)
        {
            return;
        }

        _shownVerb = verbKey;
        if (verbKey is not null)
        {
            _verb.Text = verbKey;
        }

        _tween?.Kill();
        _tween = CreateTween();
        _tween.TweenProperty(_band, "modulate:a", verbKey is null ? 0f : 1f, Fade).SetTrans(Tween.TransitionType.Sine);
    }

    private void OnSettingsChanged(GameSettings settings) => ApplyDirection();

    private void ApplyDirection() =>
        _band.LayoutDirection = SettingsService.Instance.CurrentLocale.IsRightToLeft ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr;

    private void RefreshKey() => _key.Text = _gamepad ? "X" : "E";
}
