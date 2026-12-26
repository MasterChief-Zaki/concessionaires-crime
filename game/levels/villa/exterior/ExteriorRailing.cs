using System.Collections.Generic;
using Godot;

namespace Concessionaire.Game.Levels.Villa.Exterior;

/// <summary>
/// A run of balustrade or railing along <see cref="Points"/> (local, on the ground): a stone
/// balustrade with turned balusters and a coping, or iron railings with spear heads between
/// stone piers on a low wall. Built on ready.
/// </summary>
public partial class ExteriorRailing : Node3D
{
    public enum RailingStyle
    {
        Balustrade,
        IronRailing,
    }

    private static ShaderMaterial? _stone;
    private static StandardMaterial3D? _iron;

    [Export]
    public RailingStyle Style { get; set; } = RailingStyle.Balustrade;

    [Export]
    public Vector3[] Points { get; set; } = [];

    [Export]
    public float Height { get; set; } = 1.0f;

    /// <summary>Gaps along the run (distance from the start, width) left open, e.g. for steps or a gate.</summary>
    [Export]
    public Vector2[] Gaps { get; set; } = [];

    /// <summary>What the wall and its piers are made of; unset, a plain wet stone good enough from a window.</summary>
    [Export]
    public Material? Masonry { get; set; }

    public override void _Ready()
    {
        _stone ??= Stone();
        _iron ??= new StandardMaterial3D { AlbedoColor = new Color(0.03f, 0.03f, 0.028f), Metallic = 0.6f, Roughness = 0.3f, DisableAmbientLight = true };
        var stone = new ExteriorMesh();
        var iron = new ExteriorMesh();
        var white = Colors.White;
        var run = 0f;
        for (var i = 0; i < Points.Length - 1; i++)
        {
            var a = Points[i];
            var b = Points[i + 1];
            var len = a.DistanceTo(b);
            var dir = (b - a) / len;
            var side = dir.Cross(Vector3.Up).Normalized();
            foreach (var (s0, s1) in Spans(run, run + len))
            {
                var p0 = a + dir * (s0 - run);
                var p1 = a + dir * (s1 - run);
                if (Style == RailingStyle.Balustrade)
                {
                    Slab(stone, p0, p1, side, 0f, 0.22f, 0.24f, white);
                    Slab(stone, p0, p1, side, Height - 0.14f, Height, 0.27f, white);
                    var n = Mathf.Max(1, Mathf.FloorToInt((s1 - s0) / 0.24f));
                    for (var k = 0; k < n; k++)
                    {
                        var c = p0 + (p1 - p0) * ((k + 0.5f) / n);
                        stone.Tube(
                            [c + new Vector3(0, 0.22f, 0), c + new Vector3(0, 0.3f, 0), c + new Vector3(0, 0.42f, 0), c + new Vector3(0, 0.55f, 0),
                             c + new Vector3(0, Height - 0.3f, 0), c + new Vector3(0, Height - 0.2f, 0), c + new Vector3(0, Height - 0.14f, 0)],
                            [0.06f, 0.085f, 0.095f, 0.06f, 0.045f, 0.07f, 0.06f], 7, white);
                    }

                    Pier(stone, p0, side, Height + 0.08f, 0.2f, white);
                    Pier(stone, p1, side, Height + 0.08f, 0.2f, white);
                }
                else
                {
                    Slab(stone, p0, p1, side, 0f, 0.55f, 0.2f, white);
                    var piers = Mathf.Max(1, Mathf.CeilToInt((s1 - s0) / 3.2f));
                    for (var k = 0; k <= piers; k++)
                    {
                        Pier(stone, p0 + (p1 - p0) * ((float)k / piers), side, Height + 0.25f, 0.24f, white);
                    }

                    var bars = Mathf.Max(1, Mathf.FloorToInt((s1 - s0) / 0.13f));
                    for (var k = 0; k < bars; k++)
                    {
                        var c = p0 + (p1 - p0) * ((k + 0.5f) / bars);
                        iron.Box(c + new Vector3(-0.011f, 0.55f, -0.011f), c + new Vector3(0.011f, Height - 0.05f, 0.011f), white);
                        iron.Tube([c + new Vector3(0, Height - 0.05f, 0), c + new Vector3(0, Height + 0.02f, 0), c + new Vector3(0, Height + 0.12f, 0)],
                            [0.012f, 0.03f, 0.002f], 4, white);
                    }

                    Slab(iron, p0, p1, side, 0.68f, 0.71f, 0.025f, white);
                    Slab(iron, p0, p1, side, Height - 0.16f, Height - 0.13f, 0.025f, white);
                }
            }

            run += len;
        }

        var mesh = stone.Commit(Masonry ?? _stone);
        iron.Commit(_iron, mesh);
        AddChild(ExteriorMesh.Instance("Railing", mesh, castShadow: true));
    }

    private IEnumerable<(float, float)> Spans(float from, float to)
    {
        var cuts = new List<(float, float)>();
        foreach (var g in Gaps)
        {
            cuts.Add((g.X - g.Y / 2f, g.X + g.Y / 2f));
        }

        cuts.Sort((x, y) => x.Item1.CompareTo(y.Item1));
        var s = from;
        foreach (var (c0, c1) in cuts)
        {
            if (c1 <= s || c0 >= to)
            {
                continue;
            }

            if (c0 > s)
            {
                yield return (s, c0);
            }

            s = Mathf.Max(s, c1);
        }

        if (s < to)
        {
            yield return (s, to);
        }
    }

    private static void Slab(ExteriorMesh m, Vector3 p0, Vector3 p1, Vector3 side, float y0, float y1, float halfDepth, Color c)
    {
        var lo = new Vector3(0, y0, 0);
        var hi = new Vector3(0, y1, 0);
        var s = side * halfDepth;
        var a0 = p0 - s;
        var a1 = p1 - s;
        var b0 = p0 + s;
        var b1 = p1 + s;
        var len = p0.DistanceTo(p1);
        m.Quad(b0 + lo, b1 + lo, b1 + hi, b0 + hi, new Vector2(0, y0), new Vector2(len, y0), new Vector2(len, y1), new Vector2(0, y1), c);
        m.Quad(a1 + lo, a0 + lo, a0 + hi, a1 + hi, new Vector2(0, y0), new Vector2(len, y0), new Vector2(len, y1), new Vector2(0, y1), c);
        m.Quad(b0 + hi, b1 + hi, a1 + hi, a0 + hi, Vector2.Zero, Vector2.Zero, Vector2.Zero, Vector2.Zero, c);
    }

    private static void Pier(ExteriorMesh m, Vector3 p, Vector3 side, float height, float half, Color c)
    {
        m.Box(p + new Vector3(-half, 0, -half), p + new Vector3(half, height, half), c);
        m.Box(p + new Vector3(-half - 0.04f, height, -half - 0.04f), p + new Vector3(half + 0.04f, height + 0.08f, half + 0.04f), c);
        _ = side;
    }

    private static ShaderMaterial Stone()
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://levels/villa/exterior/shaders/wet_ground.gdshader") };
        m.SetShaderParameter("kind", 4);
        m.SetShaderParameter("color", new Color(0.62f, 0.58f, 0.5f));
        m.SetShaderParameter("puddles", 0f);
        return m;
    }
}
