using Godot;

namespace Concessionaire.Game.Levels.Villa;

/// <summary>
/// A hinged door between two villa rooms (written by <c>Room.swing_door</c> in <c>art/source/rooms/villa_kit.py</c>).
/// It is built shut and solid, and stays so unless a scene lists its <see cref="Key"/> in <see cref="VillaRoom.OpenDoors"/>
/// or calls <see cref="SetOpen"/>. Shut, the child <c>Stop</c> fills the opening, the child <c>Shut</c> hides what lies
/// behind and the <see cref="Dark"/> plane backs the leaves. Open, all three are gone and each leaf stands on its hinge,
/// solid, turned with the child <c>Leaf*</c> body that carries its collision.
/// </summary>
public partial class VillaDoor : Node3D
{
    private const uint WorldLayer = 1;

    /// <summary>The door's key in <c>villa_layout.py</c>, as in its <c>Door_*</c> marker.</summary>
    [Export]
    public string Key { get; set; } = string.Empty;

    /// <summary>The leaf meshes, each with its origin on its hinge.</summary>
    [Export]
    public NodePath[] Leaves { get; set; } = [];

    /// <summary>How far each leaf turns about its hinge when the door stands open, in degrees.</summary>
    [Export]
    public float[] OpenDegrees { get; set; } = [];

    /// <summary>The plane of darkness behind the shut leaves, if there is one.</summary>
    [Export]
    public NodePath Dark { get; set; } = new();

    /// <summary>Whether the door stands open.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>Whether something in the opening stops a walker, whatever the leaves look like.</summary>
    public bool IsBlocked => GetNodeOrNull<StaticBody3D>("Stop") is { CollisionLayer: not 0 };

    /// <summary>Sets the door open or shut at once.</summary>
    public void SetOpen(bool open)
    {
        IsOpen = open;
        for (var i = 0; i < Leaves.Length; i++)
        {
            var turn = new Vector3(0f, open && i < OpenDegrees.Length ? OpenDegrees[i] : 0f, 0f);
            if (GetNodeOrNull<Node3D>(Leaves[i]) is { } leaf)
            {
                leaf.RotationDegrees = turn;
            }
            else
            {
                GD.PushError($"The door {Key} has no leaf at {Leaves[i]}.");
            }

            if (GetNodeOrNull<Node3D>($"Leaf{i + 1}") is { } body)
            {
                body.RotationDegrees = turn;
            }
        }

        if (GetNodeOrNull<StaticBody3D>("Stop") is { } stop)
        {
            stop.CollisionLayer = open ? 0u : WorldLayer;
        }

        if (GetNodeOrNull<Node3D>("Shut") is { } occluder)
        {
            occluder.Visible = !open;
        }

        if (!Dark.IsEmpty && GetNodeOrNull<Node3D>(Dark) is { } dark)
        {
            dark.Visible = !open;
        }
    }
}
