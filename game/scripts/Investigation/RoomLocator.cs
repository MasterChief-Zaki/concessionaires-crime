using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Concessionaire.Game.Levels.Villa;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// Which villa room a point is in (a <see cref="VillaRoom"/>, named by its scene file: <c>grand_hall</c>,
/// <c>library</c> and so on): the room whose floor is under the point, else the room whose meshes' bounds hold it.
/// Read only: the room scenes are not touched. Also says whether a saved place is still somewhere the investigator
/// can stand: on the villa's navigation mesh (read from the mesh itself, so it does not wait on the navigation
/// server) and clear of every collider.
/// </summary>
public sealed class RoomLocator
{
    /// <summary>How far a stand may be from the navigation mesh across the floor, and up or down.</summary>
    private const float NavReach = 0.75f;
    private const float NavRise = 0.6f;

    private readonly Node3D _root;
    private List<(string Id, Aabb Bounds)>? _rooms;

    public RoomLocator(Node3D root)
    {
        _root = root ?? throw new ArgumentNullException(nameof(root));
    }

    /// <summary>The room ids found, in scene order.</summary>
    public IReadOnlyList<string> Rooms => Bounds().Select(r => r.Id).ToList();

    /// <summary>
    /// The room the investigator standing at <paramref name="feet"/> is in: the smallest room whose bounds hold their
    /// middle, else the nearest. Empty if the house has no rooms.
    /// </summary>
    public string Locate(Vector3 feet)
    {
        var rooms = Bounds();
        if (rooms.Count == 0)
        {
            return string.Empty;
        }

        if (_root.IsInsideTree() && FloorRoom(feet) is { } floor)
        {
            return floor;
        }

        var body = feet + (Vector3.Up * 1f);
        var inside = rooms.Where(r => r.Bounds.Grow(0.05f).HasPoint(body)).ToList();
        if (inside.Count > 0)
        {
            return inside.MinBy(r => r.Bounds.Volume).Id;
        }

        return rooms.MinBy(r => Distance(r.Bounds, body)).Id;
    }

    /// <summary>
    /// The room a thing lies in: the room whose floor is under it, looking down through whatever it rests on. A desk
    /// may be no part of any room.
    /// </summary>
    public string LocateThing(Vector3 thing)
    {
        const int MostPieces = 8;
        var space = _root.GetWorld3D().DirectSpaceState;
        var passed = new Godot.Collections.Array<Rid>();
        for (var i = 0; i < MostPieces; i++)
        {
            var hit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(thing + (Vector3.Up * 0.1f), thing + (Vector3.Down * 3f), Interactable.WorldLayer, passed));
            if (hit.Count == 0)
            {
                break;
            }

            if (RoomOf(hit["collider"].AsGodotObject() as Node) is { } room)
            {
                return room;
            }

            passed.Add(hit["rid"].AsRid());
        }

        return Locate(thing);
    }

    /// <summary>
    /// Whether the investigator can stand at <paramref name="feet"/>: near the navigation mesh (when it is ready) and
    /// with their body clear of every collider but <paramref name="body"/>'s own. <paramref name="problem"/> says why not.
    /// </summary>
    public bool CanStand(CollisionObject3D body, Vector3 feet, out string problem)
    {
        var world = body.GetWorld3D();
        if (NavDistance(feet) is { } across && across > NavReach)
        {
            problem = $"{across:0.00} m from the navigation mesh";
            return false;
        }

        // A little slimmer and higher than the walker's own capsule, so the floor under it does not count.
        var query = new PhysicsShapeQueryParameters3D
        {
            Shape = new CapsuleShape3D { Radius = 0.24f, Height = 1.4f },
            Transform = new Transform3D(Basis.Identity, feet + (Vector3.Up * 0.98f)),
            CollisionMask = body.CollisionMask,
            Exclude = new Godot.Collections.Array<Rid> { body.GetRid() },
        };
        var hits = world.DirectSpaceState.IntersectShape(query, 1);
        if (hits.Count > 0)
        {
            problem = "inside a collider";
            return false;
        }

        problem = string.Empty;
        return true;
    }

    /// <summary>The room a floor under <paramref name="feet"/> belongs to, or null if the floor is no room's.</summary>
    private string? FloorRoom(Vector3 feet)
    {
        var space = _root.GetWorld3D().DirectSpaceState;
        var ray = PhysicsRayQueryParameters3D.Create(feet + (Vector3.Up * 0.5f), feet + (Vector3.Down * 1.5f), Interactable.WorldLayer);
        var hit = space.IntersectRay(ray);
        return hit.Count == 0 ? null : RoomOf(hit["collider"].AsGodotObject() as Node);
    }

    private static string? RoomOf(Node? collider)
    {
        for (var node = collider; node is not null; node = node.GetParent())
        {
            if (node is VillaRoom room)
            {
                return Path.GetFileNameWithoutExtension(room.SceneFilePath);
            }
        }

        return null;
    }

    /// <summary>
    /// How far <paramref name="feet"/> is across the floor from the villa's navigation mesh, counting only the
    /// mesh's polygons at about the same height; 0 on it. Null when the house has no navigation mesh.
    /// </summary>
    private float? NavDistance(Vector3 feet)
    {
        var region = _root.FindChildren("*", nameof(NavigationRegion3D), recursive: true, owned: false).OfType<NavigationRegion3D>().FirstOrDefault();
        if (region?.NavigationMesh is not { } mesh)
        {
            return null;
        }

        var local = region.GlobalTransform.AffineInverse() * feet;
        var vertices = mesh.Vertices;
        var best = float.MaxValue;
        for (var i = 0; i < mesh.GetPolygonCount(); i++)
        {
            var polygon = mesh.GetPolygon(i);
            if (polygon.Length < 3)
            {
                continue;
            }

            var height = polygon.Average(index => vertices[index].Y);
            if (Mathf.Abs(height - local.Y) > NavRise)
            {
                continue;
            }

            var points = polygon.Select(index => new Vector2(vertices[index].X, vertices[index].Z)).ToArray();
            var at = new Vector2(local.X, local.Z);
            if (Geometry2D.IsPointInPolygon(at, points))
            {
                return 0f;
            }

            for (var e = 0; e < points.Length; e++)
            {
                var nearest = Geometry2D.GetClosestPointToSegment(at, points[e], points[(e + 1) % points.Length]);
                best = Mathf.Min(best, nearest.DistanceTo(at));
            }
        }

        return best;
    }

    private static float Distance(Aabb box, Vector3 point)
    {
        var clamped = new Vector3(
            Mathf.Clamp(point.X, box.Position.X, box.End.X),
            Mathf.Clamp(point.Y, box.Position.Y, box.End.Y),
            Mathf.Clamp(point.Z, box.Position.Z, box.End.Z));
        return clamped.DistanceTo(point);
    }

    private List<(string Id, Aabb Bounds)> Bounds()
    {
        if (_rooms is not null)
        {
            return _rooms;
        }

        _rooms = [];
        foreach (var room in _root.FindChildren("*", nameof(Node3D), recursive: true, owned: false).OfType<VillaRoom>())
        {
            var id = Path.GetFileNameWithoutExtension(room.SceneFilePath);
            Aabb? bounds = null;
            foreach (var mesh in room.FindChildren("*", nameof(GeometryInstance3D), recursive: true, owned: false))
            {
                if (mesh is not (MeshInstance3D or MultiMeshInstance3D))
                {
                    continue;
                }

                var instance = (VisualInstance3D)mesh;
                var box = instance.GlobalTransform * instance.GetAabb();
                bounds = bounds is { } b ? b.Merge(box) : box;
            }

            if (id.Length > 0 && bounds is { } found)
            {
                _rooms.Add((id, found));
            }
        }

        return _rooms;
    }
}
