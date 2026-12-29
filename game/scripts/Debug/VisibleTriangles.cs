using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Game.Characters;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Levels.Villa;
using Concessionaire.Game.Prologue;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// TEST TOOL, not gameplay. Every triangle one can see in a scene, in the world's space, for measuring how far a walker's
/// capsule is from it (<see cref="CollisionCheck"/>). Reads the meshes themselves, so it works with no window. People are
/// posed as they stand when it is made. The balusters and books of a <see cref="VillaRoom"/> are worked out from its rows,
/// because a run with no window forgets where the copies of a multimesh stand.
/// </summary>
public sealed class VisibleTriangles
{
    /// <summary>Size of a grid cell across the floor, and in height.</summary>
    private const float Cell = 0.25f;
    private const float Layer = 0.5f;

    /// <summary>The sky and the rain: drawn round the eye, nothing to walk into.</summary>
    private static readonly string[] Air = ["SkyDome", "RainVeil", "Rain", "Dust"];

    /// <summary>What gives way to a walker, leaves and hanging cloth, by the names of materials and of meshes.</summary>
    private static readonly string[] SoftMaterials = ["Leaf", "Leaves", "Greens", "Grass", "Frond", "Litter", "Petal", "Creeper", "Stem", "Hedge", "DishCloth"];
    private static readonly string[] SoftMeshes = ["Curtain", "Drape", "Textiles", "Apron", "Towel", "Vines", "Halo"];

    private readonly List<Vector3> _corners = [];
    private readonly List<int> _thingOf = [];
    private readonly List<Thing> _things = [];
    private readonly Dictionary<(int X, int Y, int Z), List<int>> _grid = [];
    private readonly Dictionary<ulong, List<Surface>> _surfaces = [];
    private readonly Node _scene;
    private readonly Aabb _within;

    private VisibleTriangles(Node scene, Aabb within)
    {
        _scene = scene;
        _within = within;
    }

    /// <summary>One visible mesh, or the part of it that is of one material.</summary>
    /// <param name="Room">The room it is in, or the part of the scene.</param>
    /// <param name="Object">The path of the object it belongs to: a prop, a person, or the mesh itself.</param>
    /// <param name="Mesh">The name of the mesh.</param>
    /// <param name="Material">The name of the material.</param>
    /// <param name="Soft">Whether it is leaves, cloth or the glow round a lamp, which one may brush through.</param>
    /// <param name="Owner">The object's node.</param>
    public sealed record Thing(string Room, string Object, string Mesh, string Material, bool Soft, Node3D Owner);

    /// <summary>The capsule at a place: its foot, how the floor falls away under it, and the heights over that floor that count.</summary>
    public readonly record struct Body(Vector3 Foot, Vector3 Floor, float Radius, float Height, float Low, float High)
    {
        public float Bottom => Foot.Y + Radius;

        public float Top => Foot.Y + Height - Radius;

        /// <summary>How high a point is over the floor the capsule stands on, which may be a ramp.</summary>
        public float Over(Vector3 p) => p.Y - Foot.Y + (((Floor.X * (p.X - Foot.X)) + (Floor.Z * (p.Z - Foot.Z))) / Mathf.Max(Floor.Y, 0.3f));
    }

    /// <summary>What was met: which thing, where on it, and how far that is from the capsule's middle line.</summary>
    public readonly record struct Meeting(int Thing, Vector3 At, float Distance);

    private sealed record Surface(int Index, Vector3[] Points, int[] Corners, int[] Bones, float[] Weights);

    public IReadOnlyList<Thing> Things => _things;

    public int Count => _thingOf.Count;

    /// <summary>
    /// Collects what is visible in <paramref name="scene"/> and inside <paramref name="within"/>, but for the parts of
    /// <paramref name="walker"/>: the player's own arms.
    /// </summary>
    public static VisibleTriangles Of(Node scene, Aabb within, Node? walker = null)
    {
        ArgumentNullException.ThrowIfNull(scene);
        var seen = new VisibleTriangles(scene, within);
        var world = scene.GetViewport().FindWorld3D();
        foreach (var node in scene.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
        {
            // A portrait in a panel stands in a world of its own.
            var drawn = node.GetWorld3D() == world && walker?.IsAncestorOf(node) != true && node.IsVisibleInTree() && node.Layers != 0 && node.VisibilityRangeBegin <= 0
                && node.CastShadow != GeometryInstance3D.ShadowCastingSetting.ShadowsOnly
                && !Air.Any(a => node.Name.ToString().StartsWith(a, StringComparison.Ordinal));
            if (drawn && node.Mesh is { } mesh)
            {
                seen.Add(node, mesh);
            }
        }

        foreach (var room in scene.FindChildren("*", nameof(Node3D), true, false).OfType<VillaRoom>().Where(r => r.IsVisibleInTree()))
        {
            seen.AddRows(room);
        }

        return seen;
    }

    /// <summary>
    /// The nearest visible point to the capsule's middle line, looking no further than <paramref name="reach"/>. With
    /// <paramref name="ahead"/>, only of what lies that way: a wall the capsule slides along is not in its way.
    /// </summary>
    public Meeting? Nearest(in Body body, float reach, Vector3 ahead = default)
    {
        Meeting? best = null;
        var limit = reach;
        foreach (var bucket in Buckets(body, reach))
        {
            foreach (var t in bucket)
            {
                if (Distance(body, t, limit, out var at) is { } d && d < limit
                    && (ahead == default || (at - body.Foot).Dot(ahead) > new Vector2(at.X - body.Foot.X, at.Z - body.Foot.Z).Length() * 0.17f))
                {
                    limit = d;
                    best = new Meeting(_thingOf[t], at, d);
                }
            }
        }

        return best;
    }

    /// <summary>For each thing nearer to the capsule's middle line than <paramref name="reach"/>, its nearest point.</summary>
    public void Near(in Body body, float reach, Dictionary<int, Meeting> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        into.Clear();
        foreach (var bucket in Buckets(body, reach))
        {
            foreach (var t in bucket)
            {
                var thing = _thingOf[t];
                var limit = into.TryGetValue(thing, out var known) ? known.Distance : reach;
                if (Distance(body, t, limit, out var at) is { } d && d < limit)
                {
                    into[thing] = new Meeting(thing, at, d);
                }
            }
        }
    }

    /// <summary>The heights of the visible surfaces that face up over a point of the plan, from <paramref name="bottom"/> to <paramref name="top"/>.</summary>
    public IEnumerable<Meeting> Surfaces(float x, float z, float top, float bottom)
    {
        for (var layer = Mathf.FloorToInt(top / Layer); layer >= Mathf.FloorToInt(bottom / Layer); layer--)
        {
            if (!_grid.TryGetValue((Mathf.FloorToInt(x / Cell), layer, Mathf.FloorToInt(z / Cell)), out var bucket))
            {
                continue;
            }

            foreach (var t in bucket)
            {
                if (HeightAt(t, x, z) is { } y && y <= top && y >= bottom)
                {
                    yield return new Meeting(_thingOf[t], new Vector3(x, y, z), top - y);
                }
            }
        }
    }

    /// <summary>The highest of <see cref="Surfaces"/>, or null where nothing is there.</summary>
    public Meeting? Under(float x, float z, float top, float bottom)
    {
        Meeting? best = null;
        foreach (var surface in Surfaces(x, z, top, bottom))
        {
            best = best is { } b && b.At.Y >= surface.At.Y ? best : surface;
        }

        return best;
    }

    /// <summary>The three corners of every triangle, each with the thing it is part of.</summary>
    public IEnumerable<(int Thing, Vector3 At)> Corners() => _corners.Select((c, i) => (_thingOf[i / 3], c));

    /// <summary>The room a node is in: its <see cref="VillaRoom"/>, or the part of the scene it is under.</summary>
    public static string RoomOf(Node scene, Node node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var part = node;
        for (var n = node; n is not null && n != scene; n = n.GetParent())
        {
            if (n is VillaRoom)
            {
                return n.Name;
            }

            part = n;
        }

        return part.Name;
    }

    /// <summary>The object a node belongs to: the prop or the person it is part of, or itself.</summary>
    public static Node3D ObjectOf(Node scene, Node3D node)
    {
        ArgumentNullException.ThrowIfNull(node);
        Node3D found = node;
        for (Node? n = node; n is not null && n != scene && n is not VillaRoom; n = n.GetParent())
        {
            var whole = n is Interactable or CharacterActor or FillerGuest or StandInNpc or PhysicsBody3D
                || n.Name.ToString().StartsWith("PropSlot_", StringComparison.Ordinal)
                || n.SceneFilePath.StartsWith("res://art/props/", StringComparison.Ordinal)
                || n.SceneFilePath.StartsWith("res://art/rooms/props/", StringComparison.Ordinal);
            if (whole && n is Node3D owner)
            {
                found = owner;
            }
        }

        return found;
    }

    private IEnumerable<List<int>> Buckets(Body body, float reach)
    {
        var (x0, x1) = (Mathf.FloorToInt((body.Foot.X - reach) / Cell), Mathf.FloorToInt((body.Foot.X + reach) / Cell));
        var (z0, z1) = (Mathf.FloorToInt((body.Foot.Z - reach) / Cell), Mathf.FloorToInt((body.Foot.Z + reach) / Cell));

        // On a ramp the floor beside the capsule is lower or higher than its foot.
        var tilt = reach * new Vector2(body.Floor.X, body.Floor.Z).Length() / Mathf.Max(body.Floor.Y, 0.3f);
        var (y0, y1) = (Mathf.FloorToInt((body.Foot.Y + body.Low - tilt) / Layer), Mathf.FloorToInt((body.Foot.Y + body.High + tilt) / Layer));
        for (var x = x0; x <= x1; x++)
        {
            for (var z = z0; z <= z1; z++)
            {
                for (var y = y0; y <= y1; y++)
                {
                    if (_grid.TryGetValue((x, y, z), out var bucket))
                    {
                        yield return bucket;
                    }
                }
            }
        }
    }

    /// <summary>The height of a triangle over a point of the plan, or null if it is not over it or does not face up.</summary>
    private float? HeightAt(int t, float x, float z)
    {
        var (a, b, c) = (_corners[t * 3], _corners[(t * 3) + 1], _corners[(t * 3) + 2]);
        var area = ((b.X - a.X) * (c.Z - a.Z)) - ((c.X - a.X) * (b.Z - a.Z));
        if (area < 1e-9f)
        {
            return null;
        }

        var u = (((x - a.X) * (c.Z - a.Z)) - ((c.X - a.X) * (z - a.Z))) / area;
        var v = (((b.X - a.X) * (z - a.Z)) - ((x - a.X) * (b.Z - a.Z))) / area;
        return u < -1e-4f || v < -1e-4f || u + v > 1.0001f ? null : a.Y + (u * (b.Y - a.Y)) + (v * (c.Y - a.Y));
    }

    /// <summary>
    /// How far the capsule's middle line is from the part of a triangle that lies between the body's low and high mark;
    /// null when that is further than <paramref name="limit"/> or there is no such part.
    /// </summary>
    private float? Distance(in Body body, int t, float limit, out Vector3 at)
    {
        at = default;
        var (a, b, c) = (_corners[t * 3], _corners[(t * 3) + 1], _corners[(t * 3) + 2]);
        var (x, z) = (body.Foot.X, body.Foot.Z);
        if (Mathf.Min(a.X, Mathf.Min(b.X, c.X)) > x + limit || Mathf.Max(a.X, Mathf.Max(b.X, c.X)) < x - limit
            || Mathf.Min(a.Z, Mathf.Min(b.Z, c.Z)) > z + limit || Mathf.Max(a.Z, Mathf.Max(b.Z, c.Z)) < z - limit)
        {
            return null;
        }

        Span<Vector3> shape = [a, b, c, default, default, default, default];
        Span<Vector3> cut = stackalloc Vector3[7];
        var count = Cut(body, shape, 3, cut, body.Low, 1f);
        count = Cut(body, cut, count, shape, body.High, -1f);
        if (count < 3)
        {
            return null;
        }

        var normal = (b - a).Cross(c - a);
        var size = normal.Length();
        if (size < 1e-10f)
        {
            return null;
        }

        normal /= size;
        var best = float.MaxValue;
        if (Mathf.Abs(normal.Y) > 1e-5f)
        {
            var y = a.Y - (((normal.X * (x - a.X)) + (normal.Z * (z - a.Z))) / normal.Y);
            var through = new Vector3(x, y, z);
            if (y >= body.Bottom && y <= body.Top && Holds(shape[..count], normal, through))
            {
                at = through;
                return 0f;
            }
        }

        foreach (var end in (ReadOnlySpan<float>)[body.Bottom, body.Top])
        {
            var point = new Vector3(x, end, z);
            var off = normal.Dot(point - a);
            if (Mathf.Abs(off) < best && Holds(shape[..count], normal, point - (normal * off)))
            {
                best = Mathf.Abs(off);
                at = point - (normal * off);
            }
        }

        for (var i = 0; i < count; i++)
        {
            ToEdge(body, shape[i], shape[(i + 1) % count], ref best, ref at);
        }

        return best < limit ? best : null;
    }

    /// <summary>Keeps the part of a flat shape that is over (sign 1) or under (sign -1) a height over the floor.</summary>
    private static int Cut(in Body body, ReadOnlySpan<Vector3> from, int count, Span<Vector3> to, float level, float sign)
    {
        var kept = 0;
        for (var i = 0; i < count; i++)
        {
            var (p, q) = (from[i], from[(i + 1) % count]);
            var (hp, hq) = (sign * (body.Over(p) - level), sign * (body.Over(q) - level));
            if (hp >= 0)
            {
                to[kept++] = p;
            }

            if (hp >= 0 != hq >= 0)
            {
                to[kept++] = p.Lerp(q, hp / (hp - hq));
            }
        }

        return kept;
    }

    /// <summary>Whether a point of a flat convex shape's plane is inside it.</summary>
    private static bool Holds(ReadOnlySpan<Vector3> shape, Vector3 normal, Vector3 point)
    {
        for (var i = 0; i < shape.Length; i++)
        {
            var (p, q) = (shape[i], shape[(i + 1) % shape.Length]);
            if ((q - p).Cross(point - p).Dot(normal) < -1e-7f)
            {
                return false;
            }
        }

        return true;
    }

    private static void ToEdge(in Body body, Vector3 p, Vector3 q, ref float best, ref Vector3 at)
    {
        var u = q - p;
        var (dx, dz) = (body.Foot.X - p.X, body.Foot.Z - p.Z);
        var flat = (u.X * u.X) + (u.Z * u.Z);
        var length = flat + (u.Y * u.Y);
        if (length < 1e-14f)
        {
            return;
        }

        // The distance along the edge is a bowl made of three curves; its lowest point is one of these places.
        var across = (dx * u.X) + (dz * u.Z);
        Span<float> places =
        [
            flat > 1e-12f ? across / flat : 0f,
            (across + ((body.Bottom - p.Y) * u.Y)) / length,
            (across + ((body.Top - p.Y) * u.Y)) / length,
            Mathf.Abs(u.Y) > 1e-7f ? (body.Bottom - p.Y) / u.Y : 0f,
            Mathf.Abs(u.Y) > 1e-7f ? (body.Top - p.Y) / u.Y : 0f,
        ];
        foreach (var place in places)
        {
            var e = p + (u * Mathf.Clamp(place, 0f, 1f));
            var d = new Vector3(e.X - body.Foot.X, e.Y - Mathf.Clamp(e.Y, body.Bottom, body.Top), e.Z - body.Foot.Z).Length();
            if (d < best)
            {
                (best, at) = (d, e);
            }
        }
    }

    private void Add(MeshInstance3D node, Mesh mesh)
    {
        var place = node.GlobalTransform;
        foreach (var surface in Read(mesh))
        {
            var thing = -1;
            var points = surface.Points;
            if (surface.Bones.Length > 0 && node.Skin is { } skin && node.GetNodeOrNull<Skeleton3D>(node.Skeleton) is { } skeleton)
            {
                points = Posed(surface, skeleton, skin);
            }

            for (var i = 0; i + 2 < surface.Corners.Length; i += 3)
            {
                AddTriangle(ref thing, node, node.GetActiveMaterial(surface.Index), place, points[surface.Corners[i]], points[surface.Corners[i + 1]], points[surface.Corners[i + 2]]);
            }
        }
    }

    /// <summary>The balusters as slim posts and the books as one block a shelf: where they stand, not how they look.</summary>
    private void AddRows(VillaRoom room)
    {
        if (room.FindChild("Balusters", false, false) is MultiMeshInstance3D { Multimesh.Mesh: { } post } posts)
        {
            var things = new Dictionary<int, int>();
            var surfaces = Read(post);
            for (var r = 0; r < Mathf.Min(room.BalusterStarts.Length, room.BalusterEnds.Length); r++)
            {
                var along = room.BalusterEnds[r] - room.BalusterStarts[r];
                var count = Mathf.Max(1, Mathf.FloorToInt(new Vector2(along.X, along.Z).Length() / room.BalusterSpacing));
                for (var i = 0; i < count; i++)
                {
                    var place = posts.GlobalTransform.TranslatedLocal(room.BalusterStarts[r] + (along * ((i + 0.5f) / count)));
                    foreach (var s in surfaces)
                    {
                        var thing = things.GetValueOrDefault(s.Index, -1);
                        for (var k = 0; k + 2 < s.Corners.Length; k += 3)
                        {
                            AddTriangle(ref thing, posts, post.SurfaceGetMaterial(s.Index), place, s.Points[s.Corners[k]], s.Points[s.Corners[k + 1]], s.Points[s.Corners[k + 2]]);
                        }

                        things[s.Index] = thing;
                    }
                }
            }
        }

        if (room.FindChild("Books", false, false) is MultiMeshInstance3D books)
        {
            var thing = -1;
            for (var r = 0; r < Mathf.Min(room.BookRowStarts.Length, room.BookRowEnds.Length); r++)
            {
                // The spines stand a little behind the shelf's front edge.
                var back = room.BookRowOutward[r].Normalized() * -0.02f;
                var (from, to) = (room.BookRowStarts[r] + back, room.BookRowEnds[r] + back);
                var up = Vector3.Up * (room.BookRowHeights[r] * 0.8f);
                AddTriangle(ref thing, books, null, books.GlobalTransform, from, to, to + up);
                AddTriangle(ref thing, books, null, books.GlobalTransform, from, to + up, from + up);
            }
        }
    }

    private void AddTriangle(ref int thing, Node3D node, Material? material, in Transform3D place, Vector3 a, Vector3 b, Vector3 c)
    {
        (a, b, c) = (place * a, place * b, place * c);
        if (place.Basis.Determinant() < 0)
        {
            (b, c) = (c, b);
        }

        var low = a.Min(b).Min(c);
        var high = a.Max(b).Max(c);
        var end = _within.End;
        if (low.X > end.X || low.Y > end.Y || low.Z > end.Z || high.X < _within.Position.X || high.Y < _within.Position.Y || high.Z < _within.Position.Z)
        {
            return;
        }

        if (thing < 0)
        {
            thing = _things.Count;
            var owner = ObjectOf(_scene, node);
            var name = material is null ? "" : material.ResourceName.Length > 0 ? material.ResourceName : material.ResourcePath.GetFile();
            var soft = SoftMaterials.Any(m => name.Contains(m, StringComparison.Ordinal)) || SoftMeshes.Any(m => node.Name.ToString().Contains(m, StringComparison.Ordinal));
            _things.Add(new Thing(RoomOf(_scene, node), _scene.GetPathTo(owner), node.Name, name, soft, owner));
        }

        var index = _thingOf.Count;
        _corners.AddRange([a, b, c]);
        _thingOf.Add(thing);
        low = low.Max(_within.Position);
        high = high.Min(end);
        for (var x = Mathf.FloorToInt(low.X / Cell); x <= Mathf.FloorToInt(high.X / Cell); x++)
        {
            for (var z = Mathf.FloorToInt(low.Z / Cell); z <= Mathf.FloorToInt(high.Z / Cell); z++)
            {
                for (var y = Mathf.FloorToInt(low.Y / Layer); y <= Mathf.FloorToInt(high.Y / Layer); y++)
                {
                    if (!_grid.TryGetValue((x, y, z), out var bucket))
                    {
                        _grid[(x, y, z)] = bucket = [];
                    }

                    bucket.Add(index);
                }
            }
        }
    }

    private List<Surface> Read(Mesh mesh)
    {
        if (_surfaces.TryGetValue(mesh.GetInstanceId(), out var known))
        {
            return known;
        }

        var read = _surfaces[mesh.GetInstanceId()] = [];
        for (var s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            if (mesh is ArrayMesh array && array.SurfaceGetPrimitiveType(s) != Mesh.PrimitiveType.Triangles)
            {
                continue;
            }

            var arrays = mesh.SurfaceGetArrays(s);
            if (arrays.Count == 0)
            {
                continue;
            }

            var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var corners = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            read.Add(new Surface(
                s,
                points,
                corners.Length > 0 ? corners : [.. Enumerable.Range(0, points.Length)],
                arrays[(int)Mesh.ArrayType.Bones].AsInt32Array(),
                arrays[(int)Mesh.ArrayType.Weights].AsFloat32Array()));
        }

        return read;
    }

    /// <summary>A surface bent by its skeleton as it stands now.</summary>
    private static Vector3[] Posed(Surface surface, Skeleton3D skeleton, Skin skin)
    {
        var joints = new Transform3D[skin.GetBindCount()];
        for (var i = 0; i < joints.Length; i++)
        {
            var bone = skin.GetBindBone(i);
            bone = bone >= 0 ? bone : skeleton.FindBone(skin.GetBindName(i));
            joints[i] = bone >= 0 ? skeleton.GetBoneGlobalPose(bone) * skin.GetBindPose(i) : Transform3D.Identity;
        }

        var posed = new Vector3[surface.Points.Length];
        var each = surface.Bones.Length / surface.Points.Length;
        for (var v = 0; v < posed.Length; v++)
        {
            var (sum, total) = (Vector3.Zero, 0f);
            for (var k = v * each; k < (v + 1) * each; k++)
            {
                if (surface.Weights[k] > 0)
                {
                    sum += joints[surface.Bones[k]] * surface.Points[v] * surface.Weights[k];
                    total += surface.Weights[k];
                }
            }

            posed[v] = total > 0 ? sum / total : surface.Points[v];
        }

        return posed;
    }
}
