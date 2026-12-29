using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// TEST TOOL, not gameplay. Says which solid part of a scene a touch is on. A prop's body is one box or cylinder; a room's
/// is one mesh of many boxes (<c>Room.solid</c> in <c>art/source/rooms/villa_kit.py</c>), which are told apart here by their
/// corners, so that a finding can name the very box its builder has to change.
/// </summary>
public sealed class SolidParts(Node scene)
{
    private readonly Dictionary<ulong, List<Part>> _parts = [];

    /// <summary>One solid part.</summary>
    /// <param name="Room">The room it is in.</param>
    /// <param name="Body">The path of its body.</param>
    /// <param name="Kind">What shape it is.</param>
    /// <param name="Bounds">Where it is, in the world.</param>
    /// <param name="Corners">The corners of its triangles, for a part of a mesh; else empty.</param>
    public sealed record Part(string Room, string Body, string Kind, Aabb Bounds, IReadOnlyList<Vector3> Corners);

    /// <summary>Every part a walker with this collision mask can touch.</summary>
    public IEnumerable<Part> All(uint mask) =>
        scene.FindChildren("*", nameof(CollisionShape3D), true, false).OfType<CollisionShape3D>()
            .Where(s => !s.Disabled && s.GetParent() is PhysicsBody3D body && (body.CollisionLayer & mask) != 0)
            .SelectMany(Of);

    /// <summary>The part of a shape that a point is on.</summary>
    public Part At(CollisionShape3D shape, Vector3 touch) =>
        Of(shape).MinBy(p => p.Corners.Count == 0 ? 0 : Distance(p, touch))!;

    /// <summary>The parts of one shape.</summary>
    public List<Part> Of(CollisionShape3D shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        if (!_parts.TryGetValue(shape.GetInstanceId(), out var parts))
        {
            _parts[shape.GetInstanceId()] = parts = shape.Shape is ConcavePolygonShape3D mesh ? Split(shape, mesh) : [Whole(shape)];
        }

        return parts;
    }

    private Part Whole(CollisionShape3D shape)
    {
        var (kind, half) = shape.Shape switch
        {
            BoxShape3D b => ("box", b.Size / 2),
            CylinderShape3D c => ("cylinder", new Vector3(c.Radius, c.Height / 2, c.Radius)),
            CapsuleShape3D c => ("capsule", new Vector3(c.Radius, c.Height / 2, c.Radius)),
            SphereShape3D s => ("sphere", Vector3.One * s.Radius),
            ConvexPolygonShape3D => ("hull", Vector3.One * 0.01f),
            _ => (shape.Shape?.GetType().Name ?? "none", Vector3.One * 0.01f),
        };
        var bounds = new Aabb(-half, half * 2);
        if (shape.Shape is ConvexPolygonShape3D { Points: { Length: > 0 } points })
        {
            bounds = points.Aggregate(new Aabb(points[0], Vector3.Zero), (box, p) => box.Expand(p));
        }

        return Named(shape, kind, shape.GlobalTransform * bounds, []);
    }

    /// <summary>Splits a mesh into the pieces that share no corner.</summary>
    private List<Part> Split(CollisionShape3D shape, ConcavePolygonShape3D mesh)
    {
        var place = shape.GlobalTransform;
        var faces = mesh.Data.Select(p => place * p).ToArray();
        var ids = new Dictionary<Vector3I, int>();
        var corner = faces.Select(p => new Vector3I(Mathf.RoundToInt(p.X * 1000), Mathf.RoundToInt(p.Y * 1000), Mathf.RoundToInt(p.Z * 1000)))
            .Select(k => ids.TryGetValue(k, out var id) ? id : ids[k] = ids.Count).ToArray();
        var head = Enumerable.Range(0, ids.Count).ToArray();
        int Head(int i)
        {
            while (head[i] != i)
            {
                i = head[i] = head[head[i]];
            }

            return i;
        }

        for (var t = 0; t + 2 < corner.Length; t += 3)
        {
            head[Head(corner[t + 1])] = Head(corner[t]);
            head[Head(corner[t + 2])] = Head(corner[t]);
        }

        return [.. Enumerable.Range(0, corner.Length / 3).GroupBy(t => Head(corner[t * 3])).Select(piece =>
        {
            var points = piece.SelectMany(t => new[] { faces[t * 3], faces[(t * 3) + 1], faces[(t * 3) + 2] }).ToList();
            var bounds = points.Aggregate(new Aabb(points[0], Vector3.Zero), (box, p) => box.Expand(p));
            var count = piece.Count();
            return Named(shape, count > 12 ? $"boxes of the room that touch, {count} faces" : points.TrueForAll(p => IsCorner(p, bounds)) ? "box of the room" : "slope or panel of the room", bounds, points);
        })];
    }

    private static bool IsCorner(Vector3 p, Aabb box)
    {
        var (low, high) = (box.Position, box.End);
        return (Mathf.IsEqualApprox(p.X, low.X, 0.005f) || Mathf.IsEqualApprox(p.X, high.X, 0.005f))
            && (Mathf.IsEqualApprox(p.Y, low.Y, 0.005f) || Mathf.IsEqualApprox(p.Y, high.Y, 0.005f))
            && (Mathf.IsEqualApprox(p.Z, low.Z, 0.005f) || Mathf.IsEqualApprox(p.Z, high.Z, 0.005f));
    }

    private Part Named(CollisionShape3D shape, string kind, Aabb bounds, IReadOnlyList<Vector3> corners)
    {
        var body = shape.GetParent();
        return new Part(VisibleTriangles.RoomOf(scene, body), scene.GetPathTo(body), kind, bounds, corners);
    }

    private static float Distance(Part part, Vector3 p)
    {
        var best = float.MaxValue;
        for (var i = 0; i + 2 < part.Corners.Count; i += 3)
        {
            best = Mathf.Min(best, Closest(p, part.Corners[i], part.Corners[i + 1], part.Corners[i + 2]).DistanceTo(p));
        }

        return best;
    }

    /// <summary>The point of a triangle nearest to <paramref name="p"/>.</summary>
    private static Vector3 Closest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        var normal = (b - a).Cross(c - a).Normalized();
        var flat = p - (normal * normal.Dot(p - a));
        bool Inside(Vector3 q, Vector3 r) => (r - q).Cross(flat - q).Dot(normal) >= 0;
        if (Inside(a, b) && Inside(b, c) && Inside(c, a))
        {
            return flat;
        }

        return new[] { (a, b), (b, c), (c, a) }.Select(e => Geometry3D.GetClosestPointToSegment(p, e.Item1, e.Item2)).MinBy(q => q.DistanceTo(p));
    }
}
