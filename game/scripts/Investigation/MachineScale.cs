using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// An upright scale with ready marks, counted from its foot. The player's mark moves with up and down, with a click or
/// with a drag. Its view draws it, with <see cref="YOf(string)"/> for the height of a value.
/// </summary>
public sealed partial class MachineScale : MachinePart
{
    private readonly IReadOnlyList<string> _values;
    private readonly Func<string?> _marked;

    public MachineScale(IReadOnlyList<string> values, Func<string?> marked)
    {
        _values = values;
        _marked = marked;
    }

    public MachineScale()
        : this([], () => null)
    {
    }

    /// <summary>The player chose another value.</summary>
    public event Action<string>? Chosen;

    /// <summary>The y of nought on the part, and the height of one unit.</summary>
    public (float Foot, float PerUnit) Measure { get; set; }

    public bool Locked { get; set; }

    public IReadOnlyList<string> Values => _values;

    public float YOf(string value) => YOf(float.Parse(value, CultureInfo.InvariantCulture));

    public float YOf(float value) => Measure.Foot - value * Measure.PerUnit;

    public override void _GuiInput(InputEvent @event)
    {
        ArgumentNullException.ThrowIfNull(@event);
        if (Locked || _values.Count == 0)
        {
            return;
        }

        var now = _marked() is { } marked ? _values.ToList().IndexOf(marked) : -1;
        int next;
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } or InputEventMouseMotion { ButtonMask: MouseButtonMask.Left })
        {
            var y = ((InputEventMouse)@event).Position.Y;
            next = _values.Select((v, i) => (Off: Mathf.Abs(YOf(v) - y), i)).Min().i;
        }
        else
        {
            var step = @event.IsActionPressed("ui_up", true) ? 1 : @event.IsActionPressed("ui_down", true) ? -1 : 0;
            if (step == 0)
            {
                return;
            }

            AcceptEvent();
            next = now < 0 ? 0 : Math.Clamp(now + step, 0, _values.Count - 1);
        }

        if (next != now)
        {
            Chosen?.Invoke(_values[next]);
        }
    }

    /// <summary>The player's mark: a red pointer on the side at <paramref name="outer"/>, never told by colour alone.</summary>
    public static void DrawPointer(CanvasItem on, float outer, float y, int inward)
    {
        ArgumentNullException.ThrowIfNull(on);
        on.DrawColoredPolygon([new Vector2(outer, y - 12), new Vector2(outer + inward * 20, y), new Vector2(outer, y + 12)], UiTheme.Palette("accent"));
    }
}
