using System;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Prologue;

/// <summary>
/// A card of the prologue's ending, in the Affiche manner:
/// <list type="bullet">
/// <item>an optional small heading on a crimson tag;</item>
/// <item>a headline in the painted display face, either bare cream lettering or, for the
/// strongest moment, cream on a large crimson brush;</item>
/// <item>an optional line of copy in the subtitle face;</item>
/// <item>a cream-brushed button (Continue by default).</item>
/// </list>
/// Over a held shot of the scene (<c>overScene</c>), a ground that darkens from the reading start
/// keeps the type legible and leaves the picture open; otherwise the card stands on the scrim.
/// It is set flush to the reading start and mirrored in Arabic. The discovery scene shows two
/// in turn: the three dead, then the sealed house.
/// </summary>
public partial class PrologueEndCard : Control
{
    /// <summary>The headline against the theme's heading size.</summary>
    private const float HeadlineScale = 1.6f;

    /// <summary>The brushed headline, larger still: the one line the player must not miss.</summary>
    private const float BrushedHeadlineScale = 2f;

    private readonly string? _tagKey;
    private readonly string? _headlineKey;
    private readonly string? _bodyKey;
    private readonly string _buttonKey;
    private readonly bool _overScene;
    private readonly bool _brushHeadline;
    private MenuItemButton _button = null!;
    private bool _pressed;

    public PrologueEndCard(
        string? tagKey,
        string? headlineKey,
        string? bodyKey,
        bool overScene = false,
        bool brushHeadline = false,
        string buttonKey = "ui.prologue.continue")
    {
        _tagKey = tagKey;
        _headlineKey = headlineKey;
        _bodyKey = bodyKey;
        _overScene = overScene;
        _brushHeadline = brushHeadline;
        _buttonKey = buttonKey;
    }

    public PrologueEndCard()
        : this("ui.prologue.end_title", "prologue.discovery.three_dead", null)
    {
    }

    /// <summary>Raised once, when the button is pressed.</summary>
    public event Action? Continued;

    public MenuItemButton Button => _button;

    public override void _Ready()
    {
        Name = "EndCard";
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        var rtl = SettingsService.Instance.CurrentLocale.IsRightToLeft;
        var direction = rtl ? LayoutDirectionEnum.Rtl : LayoutDirectionEnum.Ltr;

        // No hint bar: there is no going back from here, only on.
        AddChild(_overScene ? Grade(rtl) : Scrim());

        var column = new VBoxContainer { Name = "Column", LayoutDirection = direction };
        column.AddThemeConstantOverride("separation", 0);
        AddChild(column);
        column.AnchorLeft = column.AnchorRight = 0f;
        column.AnchorTop = column.AnchorBottom = 0.5f;
        column.GrowHorizontal = GrowDirection.End;
        column.GrowVertical = GrowDirection.Both;
        column.OffsetLeft = column.OffsetRight = 150f - 34f;
        column.OffsetTop = column.OffsetBottom = -20f;

        if (_tagKey is not null)
        {
            column.AddChild(new BrushTag(_tagKey, "PanelHeader") { Name = "Tag", SizeFlagsHorizontal = SizeFlags.ShrinkBegin });
            column.AddChild(Spacer(34));
        }

        if (_headlineKey is not null)
        {
            if (_brushHeadline)
            {
                column.AddChild(new BrushTag(_headlineKey, "PanelHeader", BrushedHeadlineScale) { Name = "Headline", SizeFlagsHorizontal = SizeFlags.ShrinkBegin });
            }
            else
            {
                var headline = new Label
                {
                    Name = "Headline",
                    Text = _headlineKey,
                    ThemeTypeVariation = "PanelHeader",
                    AutowrapMode = TextServer.AutowrapMode.WordSmart,
                    CustomMinimumSize = new Vector2(1040, 0),
                };
                headline.AddThemeFontSizeOverride("font_size", Mathf.RoundToInt(GetThemeFontSize("font_size", "PanelHeader") * HeadlineScale));
                headline.AddThemeColorOverride("font_color", UiTheme.Palette("text"));
                column.AddChild(Indented(headline));
            }

            column.AddChild(Spacer(_brushHeadline ? 30 : 22));
        }

        if (_bodyKey is not null)
        {
            var body = new Label
            {
                Name = "Body",
                Text = _bodyKey,
                ThemeTypeVariation = "Subtitle",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                CustomMinimumSize = new Vector2(980, 0),
            };
            if (_brushHeadline)
            {
                // Under a headline this size the line needs more weight to hold its own.
                body.AddThemeFontSizeOverride("font_size", Mathf.RoundToInt(GetThemeFontSize("font_size", "Subtitle") * 1.3f));
            }

            column.AddChild(Indented(body));
        }

        column.AddChild(Spacer(64));
        _button = new MenuItemButton(_buttonKey);
        column.AddChild(Indented(_button));
        _button.Pressed += Press;

        Modulate = new Color(1, 1, 1, 0);
        var appear = CreateTween();
        if (_overScene)
        {
            // Let the picture settle before the words come.
            appear.TweenInterval(UiTheme.ReducedMotion ? 0.2 : 1.1);
        }

        appear.TweenProperty(this, "modulate:a", 1f, 1.2).SetTrans(Tween.TransitionType.Sine);
        Input.MouseMode = Input.MouseModeEnum.Visible;
        Callable.From(() => _button.GrabFocus()).CallDeferred();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (GetViewport().GuiGetFocusOwner() is null && @event is InputEventKey or InputEventJoypadButton)
        {
            _button.GrabFocus();
        }
    }

    /// <summary>Fades the card out and frees it.</summary>
    public void Dismiss()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        var tween = CreateTween();
        tween.TweenProperty(this, "modulate:a", 0f, 0.5).SetTrans(Tween.TransitionType.Sine);
        tween.TweenCallback(Callable.From(QueueFree));
    }

    private static Control Spacer(float height) => new() { CustomMinimumSize = new Vector2(0, height), MouseFilter = MouseFilterEnum.Ignore };

    private static ColorRect Scrim()
    {
        var ground = new ColorRect { Name = "Ground", Color = UiTheme.Palette("scrim"), MouseFilter = MouseFilterEnum.Ignore };
        ground.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        return ground;
    }

    /// <summary>
    /// Lamp-black laid on from the reading start and thinning across the frame, with a little
    /// weight top and bottom, like the dark ground a poster painter leaves for the lettering.
    /// </summary>
    internal static Control Grade(bool rtl)
    {
        var black = UiTheme.Palette("scrim");
        Color At(float alpha) => new(black.R, black.G, black.B, alpha);

        var holder = new Control { Name = "Ground", MouseFilter = MouseFilterEnum.Ignore };
        holder.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var across = new TextureRect
        {
            Name = "Across",
            Texture = new GradientTexture2D
            {
                Width = 512,
                Height = 4,
                Gradient = new Gradient
                {
                    Offsets = [0f, 0.42f, 0.72f, 1f],
                    Colors = [At(0.9f), At(0.72f), At(0.22f), At(0.06f)],
                },
            },
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            FlipH = rtl,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        across.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        holder.AddChild(across);

        var edges = new TextureRect
        {
            Name = "Edges",
            Texture = new GradientTexture2D
            {
                Width = 4,
                Height = 512,
                FillFrom = new Vector2(0, 0),
                FillTo = new Vector2(0, 1),
                Gradient = new Gradient
                {
                    Offsets = [0f, 0.2f, 0.8f, 1f],
                    Colors = [At(0.55f), At(0f), At(0f), At(0.6f)],
                },
            },
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        edges.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        holder.AddChild(edges);
        return holder;
    }

    private static MarginContainer Indented(Control child)
    {
        var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_left", 34);
        margin.AddThemeConstantOverride("margin_right", 34);
        child.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        margin.AddChild(child);
        return margin;
    }

    private void Press()
    {
        if (_pressed)
        {
            return;
        }

        _pressed = true;
        Continued?.Invoke();
    }
}
