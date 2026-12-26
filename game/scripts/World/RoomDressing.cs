using System.Linq;
using Concessionaire.Game.Levels.Villa;
using Godot;

namespace Concessionaire.Game.World;

/// <summary>
/// Extra things in one room of the villa that only the investigation has (levels/villa/dressing). The room's own scene
/// is shared with the prologue, the discovery and the main menu, so it is not changed: this hides the few props the
/// dressing stands in for. Small things (<c>Detail*</c>) throw no shadow and are not drawn from far away.
/// </summary>
public partial class RoomDressing : Node3D
{
    private const float DetailRange = 24f;

    /// <summary>Name of the room's node, e.g. <c>GrandHall</c>.</summary>
    [Export]
    public string Room { get; set; } = "";

    /// <summary>The room's prop slots that this dressing takes the place of.</summary>
    [Export]
    public string[] Replaces { get; set; } = [];

    public override void _Ready()
    {
        var room = GetTree().GetNodesInGroup(VillaRoom.RoomGroup).FirstOrDefault(n => n.Name == Room);
        foreach (var name in Replaces)
        {
            if (room?.GetNodeOrNull<Node3D>($"PropSlots/{name}") is not { } slot)
            {
                GD.PushError($"RoomDressing: {Room} has no prop slot {name}");
                continue;
            }

            slot.Visible = false;
            foreach (var body in slot.FindChildren("*", "CollisionObject3D", true, false).Cast<CollisionObject3D>())
            {
                body.CollisionLayer = 0;
                body.CollisionMask = 0;
            }
        }

        foreach (var small in FindChildren("Detail*", "", true, false))
        {
            var meshes = small.FindChildren("*", "GeometryInstance3D", true, false).Append(small).OfType<GeometryInstance3D>();
            foreach (var mesh in meshes)
            {
                mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                mesh.VisibilityRangeEnd = DetailRange;
            }
        }
    }
}
