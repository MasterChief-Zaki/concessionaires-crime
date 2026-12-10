using Concessionaire.Core.Prologue;
using Godot;

namespace Concessionaire.Game.Prologue;

/// <summary>
/// Opens the level's <c>PrologueStairGate</c>: turns its collision off (it blocks on layer 2)
/// and lowers the rope out of sight.
/// </summary>
public sealed class StairGate(StaticBody3D body) : IStairGate
{
    public bool IsOpen { get; private set; }

    public void Open()
    {
        if (IsOpen)
        {
            return;
        }

        IsOpen = true;
        body.CollisionLayer = 0;
        foreach (var child in body.GetChildren())
        {
            if (child is CollisionShape3D shape)
            {
                shape.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
            }
        }

        var tween = body.CreateTween();
        tween.TweenProperty(body, "position:y", body.Position.Y - 1.1f, 0.9).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
        tween.TweenCallback(Callable.From(() => body.Visible = false));
    }
}
