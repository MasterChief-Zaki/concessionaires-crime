using System;
using Godot;

namespace Concessionaire.Game.Characters;

/// <summary>
/// What stops the player at somebody who stands: one round body, the same for everyone, about as wide as a person with
/// their arms down. The player comes as near to them from every side, and slides round them. Whoever sits needs none:
/// the chair is solid.
/// </summary>
public static class PersonBody
{
    private const float Radius = 0.32f;
    private const float Height = 1.7f;

    /// <summary>Gives <paramref name="person"/>, who stands at their own origin, the body. It is on layer 1, as the house is.</summary>
    public static void Stand(Node3D person)
    {
        ArgumentNullException.ThrowIfNull(person);
        var body = new StaticBody3D { Name = "Body", CollisionLayer = 1, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D
        {
            Name = "Shape",
            Shape = new CapsuleShape3D { Radius = Radius, Height = Height },
            Position = new Vector3(0, Height / 2, 0),
        });
        person.AddChild(body);
    }
}
