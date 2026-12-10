using System;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>A 12 px painted triangle; the backward one points to the reading start.</summary>
public partial class StepArrow : Control
{
    private readonly bool _forward;
    private readonly Action _onClick;

    public StepArrow(bool forward, Action onClick)
    {
        _forward = forward;
        _onClick = onClick;
    }

    public StepArrow()
        : this(true, () => { })
    {
    }

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(22, 32);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        UiTheme.Changed += QueueRedraw;
    }

    public override void _ExitTree() => UiTheme.Changed -= QueueRedraw;

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false })
        {
            _onClick();
            AcceptEvent();
        }
    }

    public override void _Draw()
    {
        // Points right when it leads forward in a left-to-right row; mirrored for RTL.
        var right = _forward != IsLayoutRtl();
        var c = Size / 2;
        const float w = 12f;
        const float h = 16f;
        var tip = new Vector2(right ? c.X + w / 2 : c.X - w / 2, c.Y);
        var back = right ? c.X - w / 2 : c.X + w / 2;
        DrawColoredPolygon([tip, new Vector2(back, c.Y - h / 2), new Vector2(back, c.Y + h / 2)], UiTheme.Palette("ink"));
    }
}
