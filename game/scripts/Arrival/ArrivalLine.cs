using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Arrival;

/// <summary>
/// The one small line the arrival speaks in, low in the middle of the screen on the prompt's lamp-black band: what the
/// door answers while the house is not ready, and that the case has failed. It takes no focus and no click, and
/// stops nothing.
/// </summary>
public partial class ArrivalLine : Control
{
    private const float FootGap = 150f;
    private const float TypeScale = 1.25f;
    private const double FadeSeconds = 0.2;

    private PanelContainer _band = null!;
    private Label _words = null!;
    private Tween? _tween;

    /// <summary>What it says while it shows, else null.</summary>
    public string? Said { get; private set; }

    public override void _Ready()
    {
        Name = "ArrivalLine";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _band = new PanelContainer { Name = "Band", MouseFilter = MouseFilterEnum.Ignore, Modulate = new Color(1, 1, 1, 0) };
        _band.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = UiTheme.Palette("scrim") with { A = 0.72f },
            ContentMarginLeft = 26,
            ContentMarginRight = 26,
            ContentMarginTop = 11,
            ContentMarginBottom = 11,
        });
        AddChild(_band);
        _band.AnchorLeft = _band.AnchorRight = 0.5f;
        _band.AnchorTop = _band.AnchorBottom = 1f;
        _band.GrowHorizontal = GrowDirection.Both;
        _band.GrowVertical = GrowDirection.Begin;
        _band.OffsetTop = _band.OffsetBottom = -FootGap;
        _words = new Label
        {
            Name = "Words",
            ThemeTypeVariation = "HintLabel",
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _band.AddChild(_words);
    }

    /// <summary>Says <paramref name="words"/> (or the text of that key) for <paramref name="seconds"/>, or until <see cref="Clear"/> when 0.</summary>
    public void Say(string words, double seconds = 0)
    {
        Said = words;
        _words.Text = words;

        // Read afresh: each language's theme sets its own size.
        _words.RemoveThemeFontSizeOverride("font_size");
        _words.AddThemeFontSizeOverride("font_size", Mathf.RoundToInt(_words.GetThemeFontSize("font_size") * TypeScale));
        var tween = Fade(1f);
        if (seconds > 0)
        {
            tween.TweenInterval(seconds);
            tween.TweenCallback(Callable.From(Clear));
        }
    }

    public void Clear()
    {
        if (Said is null)
        {
            return;
        }

        Said = null;
        Fade(0f);
    }

    private Tween Fade(float alpha)
    {
        _tween?.Kill();
        _tween = CreateTween();
        _tween.TweenProperty(_band, "modulate:a", alpha, UiTheme.ReducedMotion ? 0 : FadeSeconds).SetTrans(Tween.TransitionType.Sine);
        return _tween;
    }
}
