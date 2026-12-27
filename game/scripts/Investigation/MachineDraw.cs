using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>What several machines draw alike: captions, and the ready marks a forecast is chosen from.</summary>
internal static class MachineDraw
{
    /// <summary>The room a choice keeps free for its ring, before the text.</summary>
    public const float RingRoom = 44;

    public static Label Caption(string name, HorizontalAlignment align = HorizontalAlignment.Center)
    {
        var label = new Label
        {
            Name = name,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            ClipText = true,
            HorizontalAlignment = align,
            VerticalAlignment = VerticalAlignment.Center,
            AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled,
            TextDirection = Control.TextDirection.Auto,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ThemeTypeVariation = "OptionLabel",
        };
        label.AddThemeColorOverride("font_color", UiTheme.Palette("ink"));
        return label;
    }

    /// <summary>A card with a ring: an empty one, or, when chosen, a red one with a dot in it and a red frame.</summary>
    public static void Choice(MachinePart on, bool chosen)
    {
        var box = new Rect2(Vector2.Zero, on.Size).Grow(-3);
        on.DrawRect(box, UiTheme.Palette("card").Lerp(UiTheme.Palette("text"), on.IsHovered() ? 0.9f : 0.5f));
        on.DrawRect(box, UiTheme.Palette(chosen ? "accent" : "ink"), false, chosen ? 5 : 2);
        var at = new Vector2(on.IsLayoutRtl() ? on.Size.X - 26 : 26, on.Size.Y / 2);
        if (chosen)
        {
            on.DrawCircle(at, 12, UiTheme.Palette("accent"), true, -1, true);
            on.DrawCircle(at, 4.5f, UiTheme.Palette("text"), true, -1, true);
        }
        else
        {
            on.DrawArc(at, 11, 0, Mathf.Tau, 28, UiTheme.Palette("ink"), 2, true);
        }
    }

    /// <summary>Gives a choice its text's room, beside the ring.</summary>
    public static void RoomBesideRing(MachinePart part) =>
        part.SetRoom(new Rect2(RingRoom, 4, part.Size.X - RingRoom - 8, part.Size.Y - 8), HandView.QuestionType);

    /// <summary>A mark on a scale: a red triangle whose tip touches <paramref name="tip"/>, pointing along <paramref name="toward"/>.</summary>
    public static void Pointer(CanvasItem on, Vector2 tip, Vector2 toward)
    {
        var side = toward.Orthogonal() * 11;
        on.DrawColoredPolygon([tip, tip - toward * 18 + side, tip - toward * 18 - side], UiTheme.Palette("accent"));
    }
}
