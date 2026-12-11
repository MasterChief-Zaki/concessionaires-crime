using System.Collections.Generic;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// A one-time notice on the HUD when the model fails in a way the player must act on (no credit,
/// a refused key, a rate limit that will not clear, a refused topic, no provider): a small paper
/// card in the top start corner, the heading on a crimson brush tag and the message in lamp-black
/// reading type. The investigation goes on underneath; the card fades after 8 s and never takes the
/// mouse. Each message shows at most once per scene, or per key the player sets. Mirrors for Arabic.
/// </summary>
public partial class ModelNoticeBanner : Control
{
    /// <summary>How long a notice stays up before it fades.</summary>
    public const double ShowSeconds = 8.0;

    private const float CardWidth = 640f;

    private readonly HashSet<string> _shown = new(System.StringComparer.Ordinal);
    private PaperCard? _card;
    private Tween? _tween;

    /// <summary>The message on the card while it shows, else null.</summary>
    public string? CurrentKey { get; private set; }

    /// <summary>Every message shown in this scene so far.</summary>
    public IReadOnlyCollection<string> Shown => _shown;

    public override void _Ready()
    {
        Name = "ModelNotice";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    /// <summary>Lets every message show again (the player changed the key). A card already up stays.</summary>
    public void Reset() => _shown.Clear();

    /// <summary>Shows <paramref name="translationKey"/>, unless it has been shown in this scene already. Main thread only.</summary>
    public void Show(string translationKey)
    {
        if (string.IsNullOrEmpty(translationKey) || !_shown.Add(translationKey))
        {
            return;
        }

        _tween?.Kill();
        _card?.QueueFree();
        var card = _card = Build(translationKey);
        CurrentKey = translationKey;
        var reduced = UiTheme.ReducedMotion;
        card.Modulate = new Color(1, 1, 1, reduced ? 1 : 0);
        _tween = card.CreateTween();
        if (!reduced)
        {
            _tween.TweenProperty(card, "modulate:a", 1f, 0.25).SetTrans(Tween.TransitionType.Sine);
        }

        _tween.TweenInterval(ShowSeconds);
        if (!reduced)
        {
            _tween.TweenProperty(card, "modulate:a", 0f, 0.6).SetTrans(Tween.TransitionType.Sine);
        }

        _tween.TweenCallback(Callable.From(() =>
        {
            if (_card == card)
            {
                _card = null;
                CurrentKey = null;
            }

            card.QueueFree();
        }));
    }

    private PaperCard Build(string key)
    {
        var rtl = SettingsService.Instance.CurrentLocale.IsRightToLeft;
        var card = new PaperCard
        {
            Name = "Card",
            LayoutDirection = rtl ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr,
            CustomMinimumSize = new Vector2(CardWidth, 0),
        };

        // The top start corner, clear of the edge; Godot mirrors the anchors for RTL.
        card.AnchorLeft = card.AnchorRight = 0f;
        card.AnchorTop = card.AnchorBottom = 0f;
        card.GrowHorizontal = GrowDirection.End;
        card.GrowVertical = GrowDirection.End;
        card.OffsetLeft = card.OffsetRight = 56f;
        card.OffsetTop = card.OffsetBottom = 44f;
        AddChild(card);
        card.MouseFilter = MouseFilterEnum.Ignore;

        card.Body.AddChild(new BrushTag("ui.model.notice_title", "PanelHeader", 0.6f)
        {
            Name = "Heading",
            HugsText = true,
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
        });

        var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_left", 34);
        margin.AddThemeConstantOverride("margin_right", 34);
        margin.AddThemeConstantOverride("margin_top", 6);
        margin.AddThemeConstantOverride("margin_bottom", 26);
        var text = new Label
        {
            Name = "Text",
            Text = key,
            ThemeTypeVariation = "BodyText",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(CardWidth - 68f, 0),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        text.AddThemeColorOverride("font_color", UiTheme.Palette("ink"));
        margin.AddChild(text);
        card.Body.AddChild(margin);
        return card;
    }
}
