using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>Which device the player last used, for showing key caps or pad glyphs.</summary>
public static class InputDevice
{
    /// <summary>
    /// True when <paramref name="event"/> says a pad is in use, given <paramref name="current"/>, the last answer:
    /// a pad button or a firm stick push switches to the pad; a key, a click or a real mouse move switches back.
    /// Stick drift and a twitching mouse change nothing.
    /// </summary>
    public static bool IsPad(InputEvent @event, bool current) => @event switch
    {
        InputEventJoypadButton => true,
        InputEventJoypadMotion m => Mathf.Abs(m.AxisValue) > 0.4f || current,
        InputEventKey or InputEventMouseButton => false,
        InputEventMouseMotion mm => !(mm.Relative.LengthSquared() > 4f) && current,
        _ => current,
    };
}
