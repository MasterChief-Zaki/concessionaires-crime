using System;
using System.Threading.Tasks;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// TEST TOOL, not gameplay (debug builds only): presses keys as the player would, through the
/// whole input pipeline (<see cref="Input.ParseInputEvent"/>), so focus, the GUI and unhandled
/// input all see them. Names: up, down, left, right, tab, esc, enter, padback; <c>wait</c> pauses.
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

            if (name == "padback")
            {
                Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.Back, Pressed = true });
                Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.Back, Pressed = false });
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

    private static async Task Wait(Node node, double seconds) =>
        await node.ToSignal(node.GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);
}
