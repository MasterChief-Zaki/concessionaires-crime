using System.Collections.Generic;
using Godot;

namespace Concessionaire.Game.Levels.Villa.Exterior;

/// <summary>
/// A broadleaf tree for the gardens and the street: a full evergreen (ficus, mango) with a
/// crown of leaf cards round its branch tips, or a bare winter tree (a poinciana out of leaf)
/// of branching limbs only. Built on ready from its seed.
/// </summary>
public partial class ExteriorTree : Node3D
{
    private static readonly Dictionary<string, ShaderMaterial> Materials = [];

    [Export]
    public float Height { get; set; } = 11f;

    [Export]
    public float CrownRadius { get; set; } = 4.5f;

    /// <summary>A bare winter tree: limbs and twigs, no leaves.</summary>
    [Export]
    public bool Bare { get; set; }

    [Export(PropertyHint.Range, "0,255,1")]
    public int Seed { get; set; } = 1;

    [Export]
    public Color LeafColor { get; set; } = new(0.13f, 0.19f, 0.1f);

    private readonly List<Vector3> _tips = [];

    public override void _Ready()
    {
        var rng = new RandomNumberGenerator { Seed = (ulong)(Seed * 7907 + 5) };
        var wood = new ExteriorMesh();
        var trunkTop = new Vector3(rng.RandfRange(-0.3f, 0.3f), Height * (Bare ? 0.35f : 0.32f), rng.RandfRange(-0.3f, 0.3f));
        var trunkR = Mathf.Clamp(Height * 0.035f, 0.18f, 0.55f);
        wood.Tube([Vector3.Zero, new Vector3(0, 0.4f, 0), trunkTop], [trunkR * 1.35f, trunkR, trunkR * 0.85f], 9, new Color(0, Seed / 255f, 0));

        // Main limbs from the top of the trunk, branching again towards the crown's edge.
        var limbs = rng.RandiRange(4, 6);
        for (var i = 0; i < limbs; i++)
        {
            var a = Mathf.Tau * i / limbs + rng.RandfRange(-0.3f, 0.3f);
            var spread = rng.RandfRange(0.45f, 0.8f);
            var dir = new Vector3(Mathf.Cos(a) * spread, 1f, Mathf.Sin(a) * spread).Normalized();
            Branch(wood, rng, trunkTop, dir, Height * 0.34f, trunkR * 0.62f, Bare ? 4 : 3);
        }

        var mesh = wood.Commit(Material("bark", 3, new Color(0.3f, 0.26f, 0.21f)));
        if (!Bare)
        {
            var leaves = new ExteriorMesh();
            var centre = new Vector3(0, Height - CrownRadius * 0.8f, 0);
            var cards = (int)(CrownRadius * CrownRadius * 7f);
            for (var i = 0; i < cards; i++)
            {
                // Cards cluster round the branch tips and fill out the crown's shell.
                Vector3 p;
                if (_tips.Count > 0 && rng.Randf() < 0.6f)
                {
                    p = _tips[rng.RandiRange(0, _tips.Count - 1)] + RandomUnit(rng) * rng.RandfRange(0.2f, 1.4f);
                }
                else
                {
                    var u = RandomUnit(rng);
                    u.Y *= 0.72f;
                    p = centre + u * CrownRadius * Mathf.Pow(rng.RandfRange(0.45f, 1f), 0.5f);
                }

                var outward = (p - centre).Normalized();
                var size = rng.RandfRange(1.3f, 2.1f);
                var normal = (outward + RandomUnit(rng) * 0.6f).Normalized();
                var right = normal.Cross(Vector3.Up).Normalized();
                if (right.LengthSquared() < 0.01f)
                {
                    right = Vector3.Right;
                }

                right = right.Rotated(normal, rng.RandfRange(0f, Mathf.Tau));
                var up = normal.Cross(right).Normalized();
                var hs = size / 2f;
                var c = new Color(1f, rng.Randf(), 0f);
                var n = (outward * 0.8f + Vector3.Up * 0.3f).Normalized();
                leaves.Quad(p - right * hs - up * hs, p + right * hs - up * hs, p + right * hs + up * hs, p - right * hs + up * hs,
                    new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0), c, n, n, n, n);
            }

            leaves.Commit(Material($"leaf{LeafColor.ToHtml()}", 1, LeafColor), mesh);
        }

        AddChild(ExteriorMesh.Instance("Tree", mesh, castShadow: true));
    }

    private void Branch(ExteriorMesh m, RandomNumberGenerator rng, Vector3 from, Vector3 dir, float length, float radius, int depth)
    {
        var path = new List<Vector3> { from };
        var radii = new List<float> { radius };
        var p = from;
        var d = dir;
        const int Segs = 4;
        for (var i = 1; i <= Segs; i++)
        {
            d = (d + RandomUnit(rng) * 0.18f + Vector3.Up * 0.04f).Normalized();
            p += d * length / Segs;
            path.Add(p);
            radii.Add(Mathf.Max(0.012f, radius * (1f - 0.55f * i / Segs)));
        }

        var w = new List<float>();
        foreach (var _ in path)
        {
            w.Add(depth <= 1 ? 0.6f : 0f);
        }

        m.Tube(path, radii, depth >= 3 ? 7 : 5, new Color(0, Seed / 255f, 0), w);
        if (depth <= 1)
        {
            _tips.Add(p);
            return;
        }

        var kids = rng.RandiRange(2, 3);
        for (var k = 0; k < kids; k++)
        {
            var start = path[rng.RandiRange(2, path.Count - 1)];
            var nd = (d + RandomUnit(rng) * rng.RandfRange(0.5f, 0.9f)).Normalized();
            if (nd.Y < -0.1f)
            {
                nd.Y = -nd.Y;
            }

            Branch(m, rng, start, nd, length * rng.RandfRange(0.55f, 0.75f), radius * 0.55f, depth - 1);
        }
    }

    private static Vector3 RandomUnit(RandomNumberGenerator rng)
    {
        var z = rng.RandfRange(-1f, 1f);
        var a = rng.RandfRange(0f, Mathf.Tau);
        var r = Mathf.Sqrt(1f - z * z);
        return new Vector3(r * Mathf.Cos(a), z, r * Mathf.Sin(a));
    }

    private static ShaderMaterial Material(string key, int kind, Color color)
    {
        if (!Materials.TryGetValue(key, out var m))
        {
            m = new ShaderMaterial { Shader = GD.Load<Shader>("res://levels/villa/exterior/shaders/foliage.gdshader") };
            m.SetShaderParameter("kind", kind);
            m.SetShaderParameter("color", color);
            m.SetShaderParameter("tree_height", 12f);
            m.SetShaderParameter("sway", kind == 1 ? 0.22f : 0.16f);
            m.SetShaderParameter("flutter", kind == 1 ? 0.07f : 0.02f);
            Materials[key] = m;
        }

        return m;
    }
}
