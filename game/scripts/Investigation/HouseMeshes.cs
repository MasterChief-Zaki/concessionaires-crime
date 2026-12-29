using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Game.Characters;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// What is drawn in the house and does not move, down to its triangles, to say whether a ball in the air touches any of
/// it. Colliders do not tell: a door's leaf, a roller of maps or a plant may have none.
/// <para>
/// Reading a mesh's triangles holds the picture up, so the game reads only the few it is told to, behind the loading
/// card; of the others a small one counts by its box, and a large one by its collider alone.
/// </para>
/// </summary>
public sealed class HouseMeshes
{
    /// <summary>The house is drawn in the first layer; the rain and the street are not.</summary>
    private const uint Indoors = 1;

    /// <summary>An unread mesh no longer than this counts by its box.</summary>
    private const float SmallMetres = 1f;

    private readonly List<(Node Node, Mesh Mesh, Transform3D At, Aabb Bounds)> _pieces = [];
    private readonly Dictionary<int, Vector3[]> _faces = [];
    private readonly bool _all;

    /// <param name="root">The scene.</param>
    /// <param name="read">The nodes whose triangles matter; null reads any mesh when it is first asked about, for checks.</param>
    public HouseMeshes(Node root, Func<Node, bool>? read)
    {
        _all = read is null;
        foreach (var node in root.FindChildren("*", nameof(GeometryInstance3D), recursive: true, owned: false).Cast<GeometryInstance3D>())
        {
            if (!node.IsVisibleInTree() || (node.Layers & Indoors) == 0 || Moves(node))
            {
                continue;
            }

            if (node is MeshInstance3D { Mesh: { } mesh })
            {
                Add(node, mesh, node.GlobalTransform);
            }
            else if (node is MultiMeshInstance3D { Multimesh: { Mesh: { } copied } many })
            {
                var count = many.VisibleInstanceCount < 0 ? many.InstanceCount : many.VisibleInstanceCount;
                for (var i = 0; i < count; i++)
                {
                    Add(node, copied, node.GlobalTransform * many.GetInstanceTransform(i));
                }
            }
        }

        for (var n = 0; read is not null && n < _pieces.Count; n++)
        {
            if (read(_pieces[n].Node))
            {
                Read(n);
            }
        }
    }

    /// <summary>How many meshes there are, and how many have been read.</summary>
    public (int All, int Read) Count => (_pieces.Count, _faces.Count);

    /// <summary>The node a ball of <paramref name="radius"/> at <paramref name="centre"/> touches, or null.</summary>
    public Node? Touched(Vector3 centre, float radius)
    {
        var ball = new Aabb(centre - (Vector3.One * radius), Vector3.One * (2 * radius));
        for (var n = 0; n < _pieces.Count; n++)
        {
            var piece = _pieces[n];
            if (!piece.Bounds.Intersects(ball))
            {
                continue;
            }

            if (!_faces.TryGetValue(n, out var faces))
            {
                if (!_all)
                {
                    if (piece.Bounds.GetLongestAxisSize() <= SmallMetres)
                    {
                        return piece.Node;
                    }

                    continue;
                }

                faces = Read(n);
            }

            for (var i = 0; i + 2 < faces.Length; i += 3)
            {
                var (a, b, c) = (faces[i], faces[i + 1], faces[i + 2]);
                if (Mathf.Min(a.X, Mathf.Min(b.X, c.X)) < ball.End.X && Mathf.Max(a.X, Mathf.Max(b.X, c.X)) > ball.Position.X
                    && Mathf.Min(a.Z, Mathf.Min(b.Z, c.Z)) < ball.End.Z && Mathf.Max(a.Z, Mathf.Max(b.Z, c.Z)) > ball.Position.Z
                    && Nearest(centre, a, b, c).DistanceSquaredTo(centre) < radius * radius)
                {
                    return piece.Node;
                }
            }
        }

        return null;
    }

    private Vector3[] Read(int n)
    {
        var faces = _pieces[n].Mesh.GetFaces();
        for (var i = 0; i < faces.Length; i++)
        {
            faces[i] = _pieces[n].At * faces[i];
        }

        return _faces[n] = faces;
    }

    /// <summary>The glasses themselves, and people, who have bodies to go by.</summary>
    private static bool Moves(Node node)
    {
        for (var n = node; n is not null; n = n.GetParent())
        {
            if (n is GhostGlasses or CharacterActor)
            {
                return true;
            }
        }

        return false;
    }

    private void Add(Node node, Mesh mesh, Transform3D at) => _pieces.Add((node, mesh, at, at * mesh.GetAabb()));

    /// <summary>The point of a triangle nearest to <paramref name="p"/>.</summary>
    private static Vector3 Nearest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        var (ab, ac, ap) = (b - a, c - a, p - a);
        var (d1, d2) = (ab.Dot(ap), ac.Dot(ap));
        if (d1 <= 0 && d2 <= 0)
        {
            return a;
        }

        var bp = p - b;
        var (d3, d4) = (ab.Dot(bp), ac.Dot(bp));
        if (d3 >= 0 && d4 <= d3)
        {
            return b;
        }

        var vc = (d1 * d4) - (d3 * d2);
        if (vc <= 0 && d1 >= 0 && d3 <= 0)
        {
            return a + (ab * (d1 / (d1 - d3)));
        }

        var cp = p - c;
        var (d5, d6) = (ab.Dot(cp), ac.Dot(cp));
        if (d6 >= 0 && d5 <= d6)
        {
            return c;
        }

        var vb = (d5 * d2) - (d1 * d6);
        if (vb <= 0 && d2 >= 0 && d6 <= 0)
        {
            return a + (ac * (d2 / (d2 - d6)));
        }

        var va = (d3 * d6) - (d5 * d4);
        if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0)
        {
            return b + ((c - b) * ((d4 - d3) / (d4 - d3 + d5 - d6)));
        }

        var scale = 1f / (va + vb + vc);
        return a + (ab * (vb * scale)) + (ac * (vc * scale));
    }
}
