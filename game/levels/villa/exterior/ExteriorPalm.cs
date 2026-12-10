using System.Collections.Generic;
using Godot;

namespace Concessionaire.Game.Levels.Villa.Exterior;

/// <summary>
/// A date palm: a leaning, slightly curved trunk patterned with old frond bases, and a crown of
/// long arching feather fronds, built on ready from its seed. Sways with the foliage shader.
/// </summary>
public partial class ExteriorPalm : Node3D
{
    private static readonly Dictionary<int, ShaderMaterial> Materials = [];

    [Export]
    public float Height { get; set; } = 14f;

    /// <summary>Lean of the crown away from upright, in metres per metre of height, on x and z.</summary>
    [Export]
    public Vector2 Lean { get; set; } = new(0.06f, 0.03f);

    [Export(PropertyHint.Range, "8,40,1")]
    public int Fronds { get; set; } = 24;

    [Export]
    public float FrondLength { get; set; } = 4.4f;

    [Export(PropertyHint.Range, "0,255,1")]
    public int Seed { get; set; } = 1;

    public override void _Ready()
    {
        var rng = new RandomNumberGenerator { Seed = (ulong)(Seed * 104729 + 11) };
        var tint = new Color(1f, Seed / 255f, 0f);

        // Trunk.
        var trunk = new ExteriorMesh();
        var path = new List<Vector3>();
        var radii = new List<float>();
        const int Steps = 12;
        for (var i = 0; i <= Steps; i++)
        {
            var t = (float)i / Steps;
            var bow = Mathf.Sin(t * Mathf.Pi) * 0.25f;
            var off = new Vector3(Lean.X, 0, Lean.Y) * Height * Mathf.Pow(t, 1.6f) + new Vector3(bow * Lean.Y, 0, -bow * Lean.X) * 4f;
            path.Add(new Vector3(off.X, t * Height, off.Z));
            radii.Add(Mathf.Lerp(0.36f, 0.24f, t) + (i == 0 ? 0.08f : 0f) + rng.RandfRange(-0.01f, 0.01f));
        }

        trunk.Tube(path, radii, 10, new Color(0f, Seed / 255f, 0f));
        var top = path[^1];
        // The swollen crown where the fronds spring.
        trunk.Tube([top - new Vector3(0, 0.9f, 0), top - new Vector3(0, 0.2f, 0), top + new Vector3(0, 0.35f, 0)], [0.3f, 0.42f, 0.2f], 10,
            new Color(0f, Seed / 255f, 0f));

        // Fronds.
        var fronds = new ExteriorMesh();
        var golden = Mathf.Pi * (3f - Mathf.Sqrt(5f));
        for (var f = 0; f < Fronds; f++)
        {
            var k = (float)f / Fronds;
            var azimuth = f * golden + rng.RandfRange(-0.2f, 0.2f);
            // Young fronds stand up in the middle, old ones droop round the outside.
            var rise = Mathf.Lerp(1.15f, -0.55f, k) + rng.RandfRange(-0.12f, 0.12f);
            var length = FrondLength * rng.RandfRange(0.8f, 1.1f) * Mathf.Lerp(0.75f, 1.05f, Mathf.Min(1f, k * 2f));
            var droop = Mathf.Lerp(0.35f, 1.1f, k);
            Frond(fronds, top + new Vector3(0, 0.15f, 0), azimuth, rise, length, droop, rng, tint);
        }

        var mesh = trunk.Commit(Material(2, new Color(0.34f, 0.27f, 0.2f)));
        fronds.Commit(Material(0, new Color(0.2f, 0.24f, 0.14f)), mesh);
        AddChild(ExteriorMesh.Instance("Palm", mesh, castShadow: true));
    }

    private static void Frond(ExteriorMesh m, Vector3 start, float azimuth, float rise, float length, float droop, RandomNumberGenerator rng, Color tint)
    {
        var h = new Vector3(Mathf.Cos(azimuth), 0, Mathf.Sin(azimuth));
        var side = h.Cross(Vector3.Up).Normalized();
        const int Segs = 10;
        var p = start;
        var angle = rise;
        var step = length / Segs;
        var halfWidth = 0.62f * length / 4.4f;
        var twist = rng.RandfRange(-0.25f, 0.25f);
        Vector3? prevL = null, prevR = null, prevC = null;
        Vector3 prevN = Vector3.Up;
        for (var i = 0; i <= Segs; i++)
        {
            var v = (float)i / Segs;
            var dir = (h * Mathf.Cos(angle) + Vector3.Up * Mathf.Sin(angle)).Normalized();
            var up = side.Cross(dir).Normalized();
            if (up.Y < 0)
            {
                up = -up;
            }

            var w = halfWidth * (Mathf.Sin(Mathf.Clamp(v, 0f, 1f) * Mathf.Pi) * 0.85f + 0.15f * (1f - v));
            var s = side.Rotated(dir, twist * v);
            // The leaflets rise from the rachis in a shallow V.
            var l = p + s * w + up * w * 0.45f;
            var r = p - s * w + up * w * 0.45f;
            if (prevL is { } pl && prevR is { } pr && prevC is { } pc)
            {
                var c1 = tint;
                c1.R = v * 0.9f;
                var v0 = v - 1f / Segs;
                m.Quad(pl, pc, p, l, new Vector2(0f, v0), new Vector2(0.5f, v0), new Vector2(0.5f, v), new Vector2(0f, v), c1, prevN, prevN, up, up);
                m.Quad(pc, pr, r, p, new Vector2(0.5f, v0), new Vector2(1f, v0), new Vector2(1f, v), new Vector2(0.5f, v), c1, prevN, prevN, up, up);
            }

            prevL = l;
            prevR = r;
            prevC = p;
            prevN = up;
            p += dir * step;
            angle -= droop * step / length * 2.2f;
        }
    }

    private static ShaderMaterial Material(int kind, Color color)
    {
        if (!Materials.TryGetValue(kind, out var m))
        {
            m = new ShaderMaterial { Shader = GD.Load<Shader>("res://levels/villa/exterior/shaders/foliage.gdshader") };
            m.SetShaderParameter("kind", kind);
            m.SetShaderParameter("color", color);
            m.SetShaderParameter("tree_height", 14f);
            m.SetShaderParameter("sway", kind == 0 ? 0.35f : 0.3f);
            m.SetShaderParameter("flutter", kind == 0 ? 0.12f : 0f);
            Materials[kind] = m;
        }

        return m;
    }
}
