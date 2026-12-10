using System.Linq;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// Dev scene for reviewing the prop kit (scenes/dev/prop_showcase.tscn). Shows the whole lineup;
/// with the user argument <c>--focus=Gramophone</c> (a node name under Props) the camera frames
/// that one prop instead, e.g. for close-up captures with the debug capture's <c>--scene</c>;
/// <c>--view=x,y,z</c> overrides the direction the camera looks from.
/// </summary>
public partial class PropShowcase : Node3D
{
    /// <summary>Viewing direction for close-ups: from the front, a little right and above.</summary>
    private static readonly Vector3 CloseUpDirection = new Vector3(0.55f, 0.4f, 1f).Normalized();

    public override void _Ready()
    {
        var focus = Arg("--focus=");
        if (string.IsNullOrEmpty(focus) || GetNodeOrNull<Node3D>("Props/" + focus) is not { } target)
        {
            return;
        }

        var box = Bounds(target);
        var camera = GetNode<Camera3D>("Camera");
        var size = box.Size.Length();
        var centre = box.GetCenter();
        var distance = size * 0.5f / Mathf.Tan(Mathf.DegToRad(camera.Fov * 0.5f)) * 0.8f + 0.1f;
        var direction = CloseUpDirection;
        var view = Arg("--view=")?.Split(',');
        if (view is { Length: 3 })
        {
            direction = new Vector3(Parse(view[0]), Parse(view[1]), Parse(view[2])).Normalized();
        }

        camera.GlobalPosition = centre + direction * distance;
        camera.LookAt(centre, Vector3.Up);
        camera.Near = Mathf.Min(camera.Near, distance * 0.1f);
    }

    private static string? Arg(string prefix) =>
        OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(prefix, System.StringComparison.Ordinal))?[prefix.Length..];

    private static float Parse(string value) =>
        float.Parse(value, System.Globalization.CultureInfo.InvariantCulture);

    private static Aabb Bounds(Node3D root)
    {
        Aabb? box = null;
        foreach (var node in root.FindChildren("*", "VisualInstance3D", true, false))
        {
            if (node is not VisualInstance3D vi || vi is Light3D)
            {
                continue;
            }

            var b = vi.GlobalTransform * vi.GetAabb();
            box = box is null ? b : box.Value.Merge(b);
        }

        return box ?? new Aabb(root.GlobalPosition - Vector3.One * 0.5f, Vector3.One);
    }
}
