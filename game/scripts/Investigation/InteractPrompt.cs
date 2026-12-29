using Concessionaire.Core.Settings;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// The interact prompt, styled as the hint bar (<see cref="InputHints"/>): a cream key cap
/// ("E" on a British keyboard, or the pad's "X") then the verb, on a lamp-black band like the subtitles', just below
/// the centre of the screen (above it in the prologue). It fades in when the investigator looks at something in reach
/// and out when they look away. A small ink dot marks the centre, to aim by. Mirrored in Arabic.
/// </summary>
public partial class InteractPrompt : Control
{
    private const double Fade = 0.14;

    /// <summary>How strongly the key and the verb show while dimmed: plainly not lit, and still easy to read on the band.</summary>
    private const float DimAlpha = 0.6f;

    private PanelContainer _band = null!;
    private HBoxContainer _pair = null!;
    private Label _key = null!;
    private Label _verb = null!;
    private Tween? _tween;
    private bool _dimmed;

    /// <summary>The band against the menu's hint bar: it is read in the middle of a 3D view, not at the screen's foot.</summary>
    private const float TypeScale = 1.25f;

    /// <summary>How far from the aim point the band hangs, clear of a prop held in the middle of the view.</summary>
    private const float BandDrop = 104f;
    private SettingsService? _settings;
    private bool _gamepad;
    private string? _shownVerb;

    /// <summary>Whether the aim dot is drawn. The prologue leaves it out: its hall has no other use for one.</summary>
    public bool HasAimDot { get; init; } = true;

    /// <summary>Whether the band hangs above the aim point. In the prologue's hall two captions reach up to just below it.</summary>
    public bool HangsAbove { get; init; }

    /// <summary>The verb key on show, or null when hidden.</summary>
    public string? Verb => _shownVerb;

    /// <summary>Whether the prompt is on show only dimmed: the key would do nothing yet.</summary>
    public bool Dimmed => _shownVerb is not null && _dimmed;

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
            Visible = HasAimDot,
        };
        dot.AnchorLeft = dot.AnchorRight = dot.AnchorTop = dot.AnchorBottom = 0.5f;
        dot.OffsetLeft = dot.OffsetTop = -2f;
        dot.OffsetRight = dot.OffsetBottom = 2f;
        AddChild(dot);

        _band = new PanelContainer { Name = "Band", MouseFilter = MouseFilterEnum.Ignore, Modulate = new Color(1, 1, 1, 0) };
        _band.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = UiTheme.Palette("scrim") with { A = 0.72f },
            ContentMarginLeft = Scaled(18),
            ContentMarginRight = Scaled(22),
            ContentMarginTop = Scaled(9),
            ContentMarginBottom = Scaled(9),
        });
        AddChild(_band);
        _band.AnchorLeft = _band.AnchorRight = 0.5f;
        _band.AnchorTop = _band.AnchorBottom = 0.5f;
        _band.GrowHorizontal = GrowDirection.Both;
        _band.GrowVertical = HangsAbove ? GrowDirection.Begin : GrowDirection.End;
        _band.OffsetTop = _band.OffsetBottom = HangsAbove ? -BandDrop : BandDrop;

        _pair = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _pair.AddThemeConstantOverride("separation", Scaled(10));
        _band.AddChild(_pair);
        _key = new Label
        {
            ThemeTypeVariation = "HintKey",
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            TextDirection = TextDirection.Ltr,
        };
        _pair.AddChild(_key);
        Enlarge(_key);
        _verb = new Label { ThemeTypeVariation = "HintLabel", VerticalAlignment = VerticalAlignment.Center, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        _pair.AddChild(_verb);
        Enlarge(_verb);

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

    private static int Scaled(int pixels) => Mathf.RoundToInt(pixels * TypeScale);

    /// <summary>The theme's size times <see cref="TypeScale"/>, read afresh: each locale's theme sets its own sizes.</summary>
    private static void Enlarge(Label label)
    {
        label.RemoveThemeFontSizeOverride("font_size");
        label.AddThemeFontSizeOverride("font_size", Mathf.RoundToInt(label.GetThemeFontSize("font_size") * TypeScale));
    }

    public override void _Input(InputEvent @event)
    {
        var pad = InputDevice.IsPad(@event, _gamepad);
        if (pad != _gamepad)
        {
            _gamepad = pad;
            RefreshKey();
        }
    }

    /// <summary>
    /// Shows the prompt with <paramref name="verbKey"/> (a <c>ui.interact.*</c> key), or hides it when null. An empty
    /// one shows the key cap alone.
    /// <paramref name="dimmed"/> is for something in reach that cannot be used from this view, as a person whose face is out
    /// of it: the key and the verb show fainter on the same band, and the key does nothing yet.
    /// </summary>
    public void Show(string? verbKey, bool dimmed = false)
    {
        if (verbKey == _shownVerb && (dimmed == _dimmed || verbKey is null))
        {
            return;
        }

        _shownVerb = verbKey;
        var fade = UiTheme.ReducedMotion ? 0 : Fade;
        _tween?.Kill();
        _tween = CreateTween().SetParallel();
        _tween.TweenProperty(_band, "modulate:a", verbKey is null ? 0f : 1f, fade).SetTrans(Tween.TransitionType.Sine);
        if (verbKey is null)
        {
            return;
        }

        _verb.Text = verbKey;
        _verb.Visible = verbKey.Length > 0;
        RefreshKey();
        _dimmed = dimmed;
        var strength = dimmed ? DimAlpha : 1f;
        if (Mathf.IsZeroApprox(_band.Modulate.A))
        {
            // It comes up as it is, rather than bright and then dimming.
            _pair.Modulate = new Color(1, 1, 1, strength);
        }

        _tween.TweenProperty(_pair, "modulate:a", strength, fade).SetTrans(Tween.TransitionType.Sine);
    }

    private void OnSettingsChanged(GameSettings settings)
    {
        ApplyDirection();
        Enlarge(_key);
        Enlarge(_verb);
    }

    private void ApplyDirection() =>
        _band.LayoutDirection = SettingsService.Instance.CurrentLocale.IsRightToLeft ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr;

    private void RefreshKey() => _key.Text = _gamepad ? "X" : KeyLetters.At(Key.E);
}
