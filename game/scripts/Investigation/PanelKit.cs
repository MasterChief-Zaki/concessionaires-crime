using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>The small pieces the board, the accusation and the debrief build their cards from.</summary>
public static class PanelKit
{
    public static Control Spacer(float height) =>
        new() { CustomMinimumSize = new Vector2(0, height), MouseFilter = Control.MouseFilterEnum.Ignore };

    public static MarginContainer Indent(Control child, int margin = 22)
    {
        var box = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("margin_left", margin);
        box.AddThemeConstantOverride("margin_right", margin);
        box.AddChild(child);
        return box;
    }

    /// <summary>A scroll column whose bar is a thin ink rule, as a ruled card would carry; keys and pads scroll it too.</summary>
    public static KeyScroll InkScroll()
    {
        var scroll = new KeyScroll
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        var bar = scroll.GetVScrollBar();
        var ink = UiTheme.Palette("ink");
        StyleBoxFlat Rule(Color colour) => new() { BgColor = colour, ContentMarginLeft = 3, ContentMarginRight = 3 };
        bar.AddThemeStyleboxOverride("scroll", Rule(ink with { A = 0.1f }));
        bar.AddThemeStyleboxOverride("grabber", Rule(ink with { A = 0.45f }));
        bar.AddThemeStyleboxOverride("grabber_highlight", Rule(UiTheme.Palette("accent")));
        bar.AddThemeStyleboxOverride("grabber_pressed", Rule(UiTheme.Palette("accent")));
        return scroll;
    }

    /// <summary>
    /// Wrapped text. Generated or case text (<paramref name="translate"/> false) follows its own script; the UI's
    /// own lines follow the layout.
    /// </summary>
    public static Label Text(string text, bool translate = false) => new()
    {
        Text = text,
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        MouseFilter = Control.MouseFilterEnum.Ignore,
        AutoTranslateMode = translate ? Node.AutoTranslateModeEnum.Always : Node.AutoTranslateModeEnum.Disabled,
        TextDirection = translate ? Control.TextDirection.Inherited : Control.TextDirection.Auto,
    };

    /// <summary>A small heading on card stock: the theme's section face in ink.</summary>
    public static Label Section(string key) => new()
    {
        Text = key,
        ThemeTypeVariation = "SectionLabel",
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };

    /// <summary>
    /// Laid over a scroll column's box: the column's focus cue, and, if <paramref name="fade"/> is a
    /// colour, the column thinning into it at top and foot so a line running on reads as more to scroll to.
    /// </summary>
    public static Control Overlay(KeyScroll scroll, Color? fade, float top, float foot)
    {
        var holder = new Control { Name = "Overlay", MouseFilter = Control.MouseFilterEnum.Ignore };
        if (fade is { } colour)
        {
            holder.AddChild(Fade(colour, top, atTop: true));
            holder.AddChild(Fade(colour, foot, atTop: false));
        }

        scroll.PlaceCue(holder);
        return holder;
    }

    private static TextureRect Fade(Color colour, float height, bool atTop)
    {
        var fade = new TextureRect
        {
            Name = atTop ? "FadeTop" : "FadeFoot",
            Texture = new GradientTexture2D
            {
                Width = 4,
                Height = 64,
                FillFrom = new Vector2(0, 0),
                FillTo = new Vector2(0, 1),
                Gradient = new Gradient
                {
                    Offsets = [0f, 1f],
                    Colors = atTop ? [colour, colour with { A = 0f }] : [colour with { A = 0f }, colour],
                },
            },
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        fade.AnchorLeft = 0;
        fade.AnchorRight = 1;
        fade.AnchorTop = fade.AnchorBottom = atTop ? 0 : 1;
        fade.OffsetTop = atTop ? 0 : -height;
        fade.OffsetBottom = atTop ? height : 0;
        return fade;
    }

    /// <summary>The panels' dim over the house: lamp-black at 78%.</summary>
    public static ColorRect Dim()
    {
        var dim = new ColorRect
        {
            Name = "Dim",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = UiTheme.Palette("scrim") with { A = 0.78f },
        };
        dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        return dim;
    }

    /// <summary>The hint bar in the bottom corner at the reading end, as the menu's.</summary>
    public static InputHints Hints(Control parent, bool submit = false)
    {
        var hints = new InputHints { Name = "Hints", Submit = submit };
        parent.AddChild(hints);
        hints.AnchorLeft = hints.AnchorRight = 1f;
        hints.AnchorTop = hints.AnchorBottom = 1f;
        hints.GrowHorizontal = Control.GrowDirection.Begin;
        hints.GrowVertical = Control.GrowDirection.Begin;
        hints.OffsetLeft = hints.OffsetRight = -90f;
        hints.OffsetTop = hints.OffsetBottom = -50f;
        return hints;
    }

    /// <summary>A pale slip on the card (card buff lightened toward cream), its shadow under it.</summary>
    public static StyleBoxFlat Slip(int marginX = 22, int marginY = 14) => new()
    {
        BgColor = UiTheme.Palette("card").Lerp(UiTheme.Palette("text"), 0.55f),
        ContentMarginLeft = marginX,
        ContentMarginRight = marginX,
        ContentMarginTop = marginY,
        ContentMarginBottom = marginY,
        ShadowColor = UiTheme.Palette("shadow"),
        ShadowSize = 6,
        ShadowOffset = new Vector2(0, 3),
    };

    /// <summary><paramref name="key"/>'s text in the player's language, its <c>{0}</c>, <c>{1}</c>… filled in.</summary>
    public static string Format(Node node, string key, params object[] arguments) =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture, node.Tr(key), arguments);
}
