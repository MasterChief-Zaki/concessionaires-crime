using System.Collections.Generic;
using Godot;

namespace Concessionaire.Game.Levels.Villa.Exterior;

/// <summary>
/// Small mesh builder for the procedural exterior: boxes, quads and tapered tubes, each with
/// a vertex colour (the shaders read it as data) and UVs in metres unless stated otherwise.
/// </summary>
public sealed class ExteriorMesh
{
    private readonly List<Vector3> _verts = [];
    private readonly List<Vector3> _normals = [];
    private readonly List<Vector2> _uvs = [];
    private readonly List<Color> _colors = [];
    private readonly List<int> _indices = [];

    /// <summary>Whether anything has been added.</summary>
    public bool IsEmpty => _indices.Count == 0;

    /// <summary>Adds a quad a-b-c-d (counter-clockwise seen from the front) with its own UVs.</summary>
    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Color color)
    {
        var n = (b - a).Cross(d - a).Normalized();
        Quad(a, b, c, d, ua, ub, uc, ud, color, n, n, n, n);
    }

    /// <summary>Adds a quad with per-corner normals.</summary>
    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Color color,
        Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd)
    {
        var i = _verts.Count;
        _verts.AddRange([a, b, c, d]);
        _normals.AddRange([na, nb, nc, nd]);
        _uvs.AddRange([ua, ub, uc, ud]);
        _colors.AddRange([color, color, color, color]);
        // Godot's front faces wind clockwise.
        _indices.AddRange([i, i + 2, i + 1, i, i + 3, i + 2]);
    }

    /// <summary>
    /// Adds an axis-aligned box. UVs on each side are metres along that side (u) and up (v),
    /// measured from <paramref name="uvOrigin"/>, so facade patterns line up across boxes.
    /// </summary>
    public void Box(Vector3 min, Vector3 max, Color color, Vector3 uvOrigin = default, bool top = true, bool bottom = false) =>
        Box(min, max, [color, color, color, color, color], uvOrigin, top, bottom);

    /// <summary>
    /// Adds an axis-aligned box with a colour per face: +Z, -Z, +X, -X, top (the bottom takes
    /// the top's). UVs as in the other overload.
    /// </summary>
    public void Box(Vector3 min, Vector3 max, Color[] faces, Vector3 uvOrigin = default, bool top = true, bool bottom = false)
    {
        var o = uvOrigin;
        var (x0, y0, z0) = (min.X, min.Y, min.Z);
        var (x1, y1, z1) = (max.X, max.Y, max.Z);
        // +Z face (u along +X).
        Side(new Vector3(x0, y0, z1), new Vector3(x1, y0, z1), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1), x0 - o.X, x1 - o.X, y0 - o.Y, y1 - o.Y, faces[0]);
        // -Z face (u along -X).
        Side(new Vector3(x1, y0, z0), new Vector3(x0, y0, z0), new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), o.X - x1, o.X - x0, y0 - o.Y, y1 - o.Y, faces[1]);
        // +X face (u along -Z).
        Side(new Vector3(x1, y0, z1), new Vector3(x1, y0, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), o.Z - z1, o.Z - z0, y0 - o.Y, y1 - o.Y, faces[2]);
        // -X face (u along +Z).
        Side(new Vector3(x0, y0, z0), new Vector3(x0, y0, z1), new Vector3(x0, y1, z1), new Vector3(x0, y1, z0), z0 - o.Z, z1 - o.Z, y0 - o.Y, y1 - o.Y, faces[3]);
        var color = faces[4];
        if (top)
        {
            Quad(new Vector3(x0, y1, z1), new Vector3(x1, y1, z1), new Vector3(x1, y1, z0), new Vector3(x0, y1, z0),
                new Vector2(x0, z1), new Vector2(x1, z1), new Vector2(x1, z0), new Vector2(x0, z0), color);
        }

        if (bottom)
        {
            Quad(new Vector3(x0, y0, z0), new Vector3(x1, y0, z0), new Vector3(x1, y0, z1), new Vector3(x0, y0, z1),
                new Vector2(x0, z0), new Vector2(x1, z0), new Vector2(x1, z1), new Vector2(x0, z1), color);
        }
    }

    private void Side(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u0, float u1, float v0, float v1, Color color) =>
        Quad(a, b, c, d, new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1), color);

    /// <summary>
    /// Adds a tube along <paramref name="path"/> with a radius per point. UV: u around (0..1),
    /// v metres along. The colour's red channel is set per ring from <paramref name="weights"/>
    /// if given (the foliage shader reads it as how free that part is to flutter).
    /// </summary>
    public void Tube(IReadOnlyList<Vector3> path, IReadOnlyList<float> radii, int sides, Color color, IReadOnlyList<float>? weights = null)
    {
        if (path.Count < 2)
        {
            return;
        }

        var start = _verts.Count;
        var along = 0f;
        var reference = Mathf.Abs((path[1] - path[0]).Normalized().Dot(Vector3.Up)) > 0.9f ? Vector3.Right : Vector3.Up;
        for (var i = 0; i < path.Count; i++)
        {
            var dir = i < path.Count - 1 ? path[i + 1] - path[i] : path[i] - path[i - 1];
            dir = dir.Normalized();
            var side = dir.Cross(reference).Normalized();
            var up = side.Cross(dir).Normalized();
            if (i > 0)
            {
                along += path[i].DistanceTo(path[i - 1]);
            }

            var c = color;
            if (weights is not null)
            {
                c.R = weights[i];
            }

            for (var s = 0; s <= sides; s++)
            {
                var a = Mathf.Tau * s / sides;
                var n = side * Mathf.Cos(a) + up * Mathf.Sin(a);
                _verts.Add(path[i] + n * radii[i]);
                _normals.Add(n);
                _uvs.Add(new Vector2((float)s / sides, along));
                _colors.Add(c);
            }
        }

        var ring = sides + 1;
        for (var i = 0; i < path.Count - 1; i++)
        {
            for (var s = 0; s < sides; s++)
            {
                var a = start + i * ring + s;
                var b = a + ring;
                _indices.AddRange([a, a + 1, b, a + 1, b + 1, b]);
            }
        }
    }

    /// <summary>Builds the mesh with one surface and the given material.</summary>
    public ArrayMesh Commit(Material? material, ArrayMesh? into = null)
    {
        var mesh = into ?? new ArrayMesh();
        if (IsEmpty)
        {
            return mesh;
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = _verts.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = _normals.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = _uvs.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = _colors.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = _indices.ToArray();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        if (material is not null)
        {
            mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
        }

        return mesh;
    }

    /// <summary>
    /// Adds a mesh instance for the exterior: on the exterior render layer, kept out of the
    /// interior's global illumination.
    /// </summary>
    public static MeshInstance3D Instance(string name, Mesh mesh, bool castShadow = false)
    {
        return new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            Layers = VillaExterior.ExteriorLayer,
            GIMode = GeometryInstance3D.GIModeEnum.Disabled,
            CastShadow = castShadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }
}
