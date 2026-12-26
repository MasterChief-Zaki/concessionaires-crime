using System;
using System.Threading.Tasks;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// TEST TOOL, not gameplay (debug builds only): presses keys as the player would, through the
/// whole input pipeline (<see cref="Input.ParseInputEvent"/>), so focus, the GUI and unhandled
/// input all see them. Names: up, down, left, right, tab, esc, enter, padback, padstart, padx; <c>wait</c> pauses.
/// </summary>
public static class KeyPresses
{
    /// <summary>Presses each key in <paramref name="list"/> (comma-separated) in turn, logging where focus lands.</summary>
    public static async Task Send(Node node, string list, Func<string>? state = null)
    {
        foreach (var name in list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (name == "wait")
            {
                await Wait(node, 1.0);
                continue;
            }

            if (name == "ctrl+enter")
            {
                Input.ParseInputEvent(new InputEventKey { Keycode = Key.Enter, PhysicalKeycode = Key.Enter, CtrlPressed = true, Pressed = true });
                Input.ParseInputEvent(new InputEventKey { Keycode = Key.Enter, PhysicalKeycode = Key.Enter, CtrlPressed = true, Pressed = false });
            }
            else if (name == "padstart")
            {
                Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.Start, Pressed = true });
                Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.Start, Pressed = false });
            }
            else if (name == "padback")
            {
                Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.Back, Pressed = true });
                Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.Back, Pressed = false });
            }
            else if (name == "padx")
            {
                Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.X, Pressed = true });
                Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.X, Pressed = false });
            }
            else
            {
                var key = name switch
                {
                    "up" => Key.Up,
                    "down" => Key.Down,
                    "left" => Key.Left,
                    "right" => Key.Right,
                    "tab" => Key.Tab,
                    "esc" => Key.Escape,
                    "enter" => Key.Enter,
                    "e" => Key.E,
                    _ => Key.None,
                };
                if (key == Key.None)
                {
                    GD.PushError($"[keys] unknown key '{name}'.");
                    continue;
                }

                Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true });
                Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false });
            }

            await Wait(node, 0.3);
            var focus = node.GetViewport().GuiGetFocusOwner();
            GD.Print($"[keys] {name}: focus {(focus is null ? "none" : focus.Name)}{(state is null ? string.Empty : "; " + state())}");
        }
    }

    /// <summary>Types <paramref name="text"/> into whatever has focus, a character at a time, as key presses carrying the character.</summary>
    public static async Task Type(Node node, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        foreach (var rune in text.EnumerateRunes())
        {
            var key = rune.Value == ' ' ? Key.Space : Key.None;
            Input.ParseInputEvent(new InputEventKey { Keycode = key, Unicode = rune.Value, Pressed = true });
            Input.ParseInputEvent(new InputEventKey { Keycode = key, Unicode = rune.Value, Pressed = false });
        }

        await Wait(node, 0.3);
    }

    private static async Task Wait(Node node, double seconds) =>
        await node.ToSignal(node.GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);
}
