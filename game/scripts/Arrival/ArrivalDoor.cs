using Concessionaire.Game.Investigation;
using Godot;

namespace Concessionaire.Game.Arrival;

/// <summary>The front door, seen from the porch. Using it is the investigator's own decision to go in.</summary>
public partial class ArrivalDoor : Interactable
{
    /// <summary>The house's wall is one flat front to a hand, a little before the leaves: the door is met before it.</summary>
    private const float BeforeWall = 0.4f;

    private readonly Aabb _leaves;

    /// <param name="leaves">The bounds of the door's two leaves, in the world.</param>
    public ArrivalDoor(Aabb leaves)
    {
        _leaves = leaves;
    }

    public ArrivalDoor()
        : this(default)
    {
    }

    public override string VerbKey => "ui.interact.enter";

    public override void _Ready()
    {
        Name = "ArrivalDoor";
        AddReach(_leaves with { Size = _leaves.Size + new Vector3(0, 0, BeforeWall) }, 0.05f);
    }
}
