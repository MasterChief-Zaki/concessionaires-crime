using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>The shared UI colours. Keep in step with ui/theme.tres.</summary>
public static class UiPalette
{
    /// <summary>Warm ivory text, #E8DFC8.</summary>
    public static readonly Color Ivory = new("#E8DFC8");

    /// <summary>Dark ink for text on the ivory brush stroke, #1B1612.</summary>
    public static readonly Color Ink = new("#1B1612");

    /// <summary>Thin gold rules, #C9A45C. Use sparingly.</summary>
    public static readonly Color Gold = new("#C9A45C");
}
