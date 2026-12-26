using System;
using Godot;
using Godot.Collections;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// Something in the house the investigator can use with the interact key: a puzzle's prop or
/// a person. The investigator finds it with a ray from the camera (<see cref="Probe"/>): the
/// first thing the ray meets within <see cref="Reach"/> metres, walls included, so nothing is
/// reached through a wall. Each one carries a reach volume on <see cref="ReachLayer"/>, a
/// little larger than what it shows, so a small object is easy to aim at; the volume blocks
/// the ray but not the walker.
/// </summary>
public abstract partial class Interactable : Node3D
{
    /// <summary>How far the investigator can reach, in metres.</summary>
    public const float Reach = 2.2f;

    /// <summary>Collision layer of the reach volumes (layer 3); the walker does not collide with it.</summary>
    public const uint ReachLayer = 1u << 2;

    /// <summary>Layer 1: the house itself (walls, floors, furniture), which the ray stops at.</summary>
    public const uint WorldLayer = 1u;

    /// <summary>The verb the prompt shows, a <c>ui.interact.*</c> key.</summary>
    public abstract string VerbKey { get; }

    /// <summary>Raised when the investigator uses it.</summary>
    public event Action<Interactable>? Activated;

    /// <summary>
    /// The interactable the camera looks at, within <see cref="Reach"/>, or null. Must be called
    /// from the physics step. <paramref name="exclude"/> (the walker's own body) is ignored.
    /// </summary>
    public static Interactable? Probe(Camera3D camera, CollisionObject3D? exclude)
    {
        ArgumentNullException.ThrowIfNull(camera);
        var from = camera.GlobalPosition;
        var query = PhysicsRayQueryParameters3D.Create(from, from - (camera.GlobalBasis.Z * Reach), WorldLayer | ReachLayer);
        if (exclude is not null)
        {
            query.Exclude = [exclude.GetRid()];
        }

        var hit = camera.GetWorld3D().DirectSpaceState.IntersectRay(query);
        return hit.Count > 0 && hit["collider"].AsGodotObject() is Node collider ? Owning(collider) : null;
    }

    /// <summary>The merged bounds of every mesh under <paramref name="root"/>, in its own space.</summary>
    public static Aabb Bounds(Node3D root)
    {
        ArgumentNullException.ThrowIfNull(root);
        Aabb? merged = null;
        foreach (var node in root.FindChildren("*", "VisualInstance3D", recursive: true, owned: false))
        {
            var visual = (VisualInstance3D)node;
            var box = root.GlobalTransform.AffineInverse() * visual.GlobalTransform * visual.GetAabb();
            merged = merged is { } m ? m.Merge(box) : box;
        }

        return merged ?? new Aabb(new Vector3(-0.15f, 0, -0.15f), new Vector3(0.3f, 0.3f, 0.3f));
    }

    /// <summary>
    /// Whether it may be used from the view <paramref name="camera"/> has, which the interact ray says is on it. A person
    /// may not be spoken to from a view that does not show their face. <paramref name="held"/>: it already could be a
    /// moment ago.
    /// </summary>
    public virtual bool CanUseFrom(Camera3D camera, bool held) => true;

    /// <summary>The investigator uses it.</summary>
    public void Activate() => Activated?.Invoke(this);

    /// <summary>Adds the reach volume: <paramref name="bounds"/> (local) grown by <paramref name="margin"/> on every side.</summary>
    protected StaticBody3D AddReach(Aabb bounds, float margin, uint extraLayers = 0)
    {
        var grown = bounds.Grow(margin);
        var body = new StaticBody3D { Name = "Reach", CollisionLayer = ReachLayer | extraLayers, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D { Name = "Shape", Shape = new BoxShape3D { Size = grown.Size }, Position = grown.GetCenter() });
        AddChild(body);
        return body;
    }

    /// <summary>The RIDs of every collision object under <paramref name="root"/>, for rays that must look past them.</summary>
    protected static Array<Rid> Bodies(Node root)
    {
        var rids = new Array<Rid>();
        foreach (var node in root.FindChildren("*", "CollisionObject3D", recursive: true, owned: false))
        {
            rids.Add(((CollisionObject3D)node).GetRid());
        }

        if (root is CollisionObject3D self)
        {
            rids.Add(self.GetRid());
        }

        return rids;
    }

    private static Interactable? Owning(Node node)
    {
        for (var n = node; n is not null; n = n.GetParent())
        {
            if (n is Interactable interactable)
            {
                return interactable;
            }
        }

        return null;
    }
}
