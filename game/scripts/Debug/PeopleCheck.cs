using System.Collections.Generic;
using System.Linq;
using Concessionaire.Game.Characters;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Player;
using Concessionaire.Game.Prologue;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// TEST TOOL, not gameplay (debug builds only): whether those who stand in a scene stop the player where one sees them.
/// </summary>
public static class PeopleCheck
{
    /// <summary>From the middle of the player to the middle of someone who stops them: any nearer is inside them.</summary>
    public const float Least = 0.5f;

    /// <summary>Stopped further off than this, the player sees nothing that they touch.</summary>
    public const float Most = 0.65f;

    private const int Sides = 16;

    /// <summary>As fast as the player walks anywhere in the house, in metres a second, and long enough to walk right through somebody.</summary>
    private const float Pace = 2.2f;
    private const float Seconds = 0.7f;

    /// <summary>How far from their middle a push starts: about a metre, or less where there is no room for that.</summary>
    private static readonly float[] Starts = [1.0f, 0.8f];

    /// <summary>
    /// What came of pushing at somebody: from how many sides one came to them, the least and the most there was between the
    /// middles where they stopped one, and what was wrong, if anything.
    /// </summary>
    public readonly record struct Pushed(int Sides, float Nearest, float Farthest, string? Fault);

    /// <summary>Everyone who stands in <paramref name="scene"/>.</summary>
    public static IReadOnlyList<Node3D> Standing(Node scene) =>
        [.. scene.FindChildren("*", nameof(Node3D), recursive: true, owned: false).OfType<Node3D>().Where(n => Stands(n) && !IsPartOfSomeone(n))];

    /// <summary>
    /// Walks the player's body straight at the middle of <paramref name="person"/> from every side with room to stand, and puts it
    /// back. Must be called from the physics step.
    /// </summary>
    public static Pushed Push(FirstPersonWalker walker, Node3D person)
    {
        var (home, yaw, pitch) = (walker.GlobalPosition, walker.Yaw, walker.Pitch);
        var pushed = new Pushed(0, float.MaxValue, 0, null);
        for (var i = 0; i < Sides; i++)
        {
            var way = Vector3.Forward.Rotated(Vector3.Up, Mathf.Tau * i / Sides);
            if (WalkAt(walker, person, way) is not { } came)
            {
                continue;
            }

            string? fault = null;
            if (came.Nearest < Least || came.Touched > Most)
            {
                var side = Mathf.RoundToInt(Mathf.RadToDeg(Mathf.PosMod((-way).SignedAngleTo(-person.GlobalBasis.Z, Vector3.Down), Mathf.Tau)));
                fault = $"{person.Name} at ({person.GlobalPosition.X:0.0}, {person.GlobalPosition.Z:0.0}): walked at from {side} degrees off their front, "
                    + (came.Nearest < Least ? $"one gets {came.Nearest:0.00} m from their middle" : $"one is stopped {came.Touched:0.00} m from their middle");
            }

            pushed = new Pushed(pushed.Sides + 1, Mathf.Min(pushed.Nearest, came.Nearest), Mathf.Max(pushed.Farthest, came.Touched), pushed.Fault ?? fault);
        }

        walker.PlaceAt(home, yaw, pitch);
        return pushed.Sides > 0 ? pushed : pushed with { Fault = $"{person.Name}: nobody can come near them" };
    }

    /// <summary>
    /// Somewhere a metre before <paramref name="person"/> and <paramref name="beside"/> metres to the side of their middle, from which
    /// there is room to go past them: where to stand and which way to walk. Null when nobody can. Must be called from the physics step.
    /// </summary>
    public static (Vector3 From, Vector3 Way)? WayPast(FirstPersonWalker walker, Node3D person, float beside)
    {
        const float Before = 1f, Beyond = 0.6f, Clear = 0.66f;
        for (var i = 0; i < Sides; i++)
        {
            var way = Vector3.Forward.Rotated(Vector3.Up, Mathf.Tau * i / Sides);
            foreach (var side in new[] { way.Cross(Vector3.Up), way.Cross(Vector3.Down) })
            {
                var middle = person.GlobalPosition + (Vector3.Up * 0.05f);
                var from = new Transform3D(Basis.Identity, middle - (way * Before) + (side * beside));
                var past = new Transform3D(Basis.Identity, middle - (way * Before) + (side * Clear));
                if (!walker.TestMove(from, Vector3.Up * 0.01f, recoveryAsCollision: true)
                    && !walker.TestMove(from, side * (Clear - beside))
                    && !walker.TestMove(past, way * (Before + Beyond)))
                {
                    return (from.Origin, way);
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Walks at the middle of somebody: how far from it one was as one first touched them, and the nearest one came. Null when
    /// there is no room to walk from, or something else stands in between.
    /// </summary>
    private static (float Touched, float Nearest)? WalkAt(FirstPersonWalker walker, Node3D person, Vector3 way)
    {
        foreach (var start in Starts)
        {
            walker.PlaceAt(person.GlobalPosition - (way * start) + (Vector3.Up * 0.05f), 0);
            if (walker.TestMove(walker.GlobalTransform, Vector3.Up * 0.01f, recoveryAsCollision: true))
            {
                continue;
            }

            float? touched = null;
            var nearest = start;
            for (var step = 0; step < Seconds * Engine.PhysicsTicksPerSecond; step++)
            {
                walker.Velocity = (way * Pace) + Vector3.Down;
                walker.MoveAndSlide();
                var off = walker.GlobalPosition - person.GlobalPosition;
                var away = new Vector2(off.X, off.Z).Length();
                nearest = Mathf.Min(nearest, away);
                touched ??= Touches(walker, person) ? away : null;
            }

            return touched is null && nearest > Most ? null : (touched ?? nearest, nearest);
        }

        return null;
    }

    private static bool Touches(CharacterBody3D walker, Node3D person)
    {
        for (var i = 0; i < walker.GetSlideCollisionCount(); i++)
        {
            using var hit = walker.GetSlideCollision(i);
            for (var k = 0; k < hit.GetCollisionCount(); k++)
            {
                if (hit.GetCollider(k) is Node body && person.IsAncestorOf(body))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool Stands(Node node) =>
        node is FillerGuest { Seated: false } or CharacterActor { Seated: false } or StandInNpc { Seated: false } or CaseNpc { Seated: false };

    private static bool IsPartOfSomeone(Node node)
    {
        for (var n = node.GetParent(); n is not null; n = n.GetParent())
        {
            if (n is FillerGuest or CharacterActor or StandInNpc or CaseNpc)
            {
                return true;
            }
        }

        return false;
    }
}
