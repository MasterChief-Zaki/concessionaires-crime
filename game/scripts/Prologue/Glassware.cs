using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Prologue;
using Godot;

namespace Concessionaire.Game.Prologue;

/// <summary>
/// The glasses of the night, turned in code like the rest of the prologue's small things:
/// <list type="bullet">
/// <item>the tall cut flutes Nadia serves from her tray, and the pieces they break into (<see cref="GlassFall"/>);</item>
/// <item>the late wife's round crystal coupes, to the same profile as the three left in the office cabinet
/// (<c>story_props.py</c>), for the three that were drunk from.</item>
/// </list>
/// Two plainly different shapes, on purpose: nothing round ever stood on her tray. One instance shares its meshes and
/// materials between everything it makes.
/// </summary>
public sealed class Glassware
{
    public const float FluteHeight = 0.192f;

    private const string CutGlass = "res://art/shaders/cut_glass.gdshader";
    private const string Champagne = "res://art/shaders/champagne.gdshader";
    private const string SpiltWine = "res://art/shaders/spilt_wine.gdshader";

    /// <summary>Where the bowl breaks off the stem, and how thick its wall is.</summary>
    private const float Snap = 0.066f;
    private const float Wall = 0.0011f;

    /// <summary>The height of the serving tray's bed above its underside.</summary>
    private const float TrayTop = 0.012f;

    /// <summary>The flute's outside from the middle of the foot up to the lip, as (radius, height) in metres.</summary>
    private static readonly Vector2[] FluteOutside =
    [
        new(0, 0), new(0.0290f, 0), new(0.0305f, 0.0009f), new(0.0302f, 0.0018f), new(0.0220f, 0.0036f), new(0.0100f, 0.0062f),
        new(0.0048f, 0.0115f), new(0.0036f, 0.0220f), new(0.0034f, 0.0420f), new(0.0047f, 0.0480f), new(0.0047f, 0.0520f),
        new(0.0036f, 0.0580f), new(0.0042f, Snap), new(0.0078f, 0.0735f), new(0.0135f, 0.0830f), new(0.0182f, 0.0970f),
        new(0.0212f, 0.1150f), new(0.0228f, 0.1350f), new(0.0232f, 0.1550f), new(0.0228f, 0.1750f), new(0.0219f, FluteHeight),
    ];

    /// <summary>Its inside, from the lip down to the bottom of the bowl.</summary>
    private static readonly Vector2[] FluteInside =
    [
        new(0.0210f, FluteHeight), new(0.0218f, 0.1750f), new(0.0221f, 0.1550f), new(0.0217f, 0.1350f), new(0.0201f, 0.1150f),
        new(0.0168f, 0.0970f), new(0.0115f, 0.0850f), new(0.0050f, 0.0812f), new(0, 0.0805f),
    ];

    /// <summary>The coupe of the cabinet: <c>coupe()</c> in <c>story_props.py</c>.</summary>
    private static readonly Vector2[] CoupeProfile =
    [
        new(0, 0), new(0.036f, 0), new(0.037f, 0.002f), new(0.03f, 0.005f), new(0.01f, 0.009f), new(0.0045f, 0.016f), new(0.004f, 0.085f),
        new(0.006f, 0.092f), new(0.02f, 0.097f), new(0.045f, 0.105f), new(0.056f, 0.116f), new(0.0575f, 0.123f), new(0.0565f, 0.123f),
        new(0.054f, 0.117f), new(0.043f, 0.108f), new(0.02f, 0.1f), new(0, 0.099f),
    ];

    private readonly Dictionary<(GlassPieceKind Kind, int Variant), Mesh> _pieces = [];
    private ShaderMaterial? _cut;
    private ShaderMaterial? _crystal;
    private ShaderMaterial? _wine;
    private ShaderMaterial? _drops;
    private Mesh? _flute;
    private Mesh? _fluteWine;
    private Mesh? _coupe;

    private ShaderMaterial Cut => _cut ??= Shade(CutGlass, 1);

    private ShaderMaterial Crystal
    {
        get
        {
            if (_crystal is null)
            {
                _crystal = Shade(CutGlass, 1);
                _crystal.SetShaderParameter("flats", 20f);
                _crystal.SetShaderParameter("cut_from", 0.094f);
                _crystal.SetShaderParameter("cut_to", 0.115f);
                _crystal.SetShaderParameter("arch", 0.004f);
            }

            return _crystal;
        }
    }

    private ShaderMaterial Wine => _wine ??= Shade(Champagne, 0);

    private ShaderMaterial Drops
    {
        get
        {
            if (_drops is null)
            {
                _drops = Shade(Champagne, 0);
                _drops.SetShaderParameter("threads", 0f);
            }

            return _drops;
        }
    }

    /// <summary>A tall service flute standing on its foot, filled unless told otherwise. Its wine is the child <c>Wine</c>.</summary>
    public Node3D Flute(string name, bool poured = true)
    {
        var flute = new Node3D { Name = name };
        flute.AddChild(Show("Glass", _flute ??= Turned([.. FluteOutside, .. FluteInside], 45, Cut)));
        if (poured)
        {
            flute.AddChild(Show("Wine", _fluteWine ??= Poured(FluteInside, 0.158f, Wine)));
        }

        return flute;
    }

    /// <summary>Takes the plain cups off a serving tray, and returns what stands on it.</summary>
    public static Node3D Clear(Node3D tray)
    {
        ArgumentNullException.ThrowIfNull(tray);
        if (tray.FindChild("ContentsPlaceholder", recursive: true, owned: false) is not Node3D placeholder)
        {
            GD.PushWarning($"[glassware] the tray {tray.Name} has no ContentsPlaceholder; the glasses stand on the tray itself.");
            return tray;
        }

        var contents = placeholder.GetParent<Node3D>();
        placeholder.Free();
        return contents;
    }

    /// <summary>
    /// Sets full flutes on a serving tray, each at its place, in place of what it carries. Returns them in order. In her
    /// hands the tray's +X is to her left and its +Z away from her.
    /// </summary>
    public Node3D[] Serve(Node3D tray, params (string Name, Vector2 At)[] places)
    {
        var contents = Clear(tray);
        var flutes = places.Select((place, i) =>
        {
            var flute = Flute(place.Name);
            contents.AddChild(flute);
            flute.Position = new Vector3(place.At.X, TrayTop, place.At.Y);

            // Their cutting does not line up from one to the next.
            flute.RotateY(i * 1.13f);
            return flute;
        }).ToArray();
        return flutes;
    }

    /// <summary>One of the late wife's crystal coupes, standing, with a last mouthful in it if <paramref name="mouthful"/>.</summary>
    public Node3D Coupe(string name, bool mouthful)
    {
        var coupe = Crystalware(name);
        if (mouthful)
        {
            coupe.AddChild(Show("Wine", Poured([.. CoupeProfile[12..]], 0.1065f, Drops)));
        }

        return coupe;
    }

    /// <summary>
    /// A crystal coupe lying on its side, whole, its bowl towards +X: the foot and the rim touch the floor, and a little
    /// wine has stayed in the hollow of the bowl. The node's origin is on the floor under the middle of its stem.
    /// </summary>
    public Node3D LyingCoupe(string name)
    {
        var lying = new Node3D { Name = name };
        var coupe = Crystalware("Coupe");
        lying.AddChild(coupe);

        // The rim is wider than the foot, so it lies a little nose up.
        const float Foot = 0.037f, Rim = 0.0575f, Height = 0.123f;
        var nose = MathF.Asin((Rim - Foot) / Height);
        var up = new Vector3(MathF.Cos(nose), MathF.Sin(nose), 0);
        coupe.Transform = new Transform3D(new Basis(new Vector3(up.Y, -up.X, 0), up, Vector3.Back), new Vector3(-0.06f, Foot * MathF.Cos(nose), 0));

        // What is left lies level in the lowest of the bowl.
        lying.AddChild(Show("Wine", Puddle(0.012f, 0.02f, 0.0012f, Drops), new Vector3(0.049f, 0.0032f, 0)));
        return lying;
    }

    /// <summary>A pool of spilt champagne on a level floor, up to about <paramref name="width"/> across. See <see cref="Spread"/>.</summary>
    public static MeshInstance3D Spill(string name, float width, float seed)
    {
        var material = Shade(SpiltWine, -1);
        material.SetShaderParameter("seed", seed);
        return Show(name, new PlaneMesh { Size = new Vector2(width, width * 0.8f), Material = material });
    }

    /// <summary>How far a <see cref="Spill"/> has spread, 0 to 1.</summary>
    public static void Spread(MeshInstance3D spill, float spread)
    {
        ArgumentNullException.ThrowIfNull(spill);
        ((ShaderMaterial)((PlaneMesh)spill.Mesh).Material).SetShaderParameter("spread", spread);
        spill.Visible = spread > 0;
    }

    /// <summary>The shape of a broken flute's piece, lying on the floor with its origin on the floor.</summary>
    public Mesh Piece(GlassPieceKind kind, int variant)
    {
        var shape = Shape(kind, variant);
        if (!_pieces.TryGetValue((kind, shape), out var mesh))
        {
            var random = new Random(((int)kind * 100) + shape);
            mesh = kind switch
            {
                GlassPieceKind.Foot => Foot(),
                GlassPieceKind.Bowl => Bowl(random),
                GlassPieceKind.Shard => Shard(random),
                GlassPieceKind.Splinter => Splinter(random),
                GlassPieceKind.Chip => Chip(random),
                _ => Puddle(0.0048f, 0.0042f, 0.0017f, Drops),
            };
            _pieces[(kind, shape)] = mesh;
        }

        return mesh;
    }

    /// <summary>Which of its kind's shapes a variant number stands for.</summary>
    public static int Shape(GlassPieceKind kind, int variant) => variant % kind switch
    {
        GlassPieceKind.Foot or GlassPieceKind.Drop => 1,
        GlassPieceKind.Bowl => 2,
        GlassPieceKind.Shard => 6,
        GlassPieceKind.Splinter => 5,
        _ => 4,
    };

    private static ShaderMaterial Shade(string shader, int priority) => new() { Shader = GD.Load<Shader>(shader), RenderPriority = priority };

    private static MeshInstance3D Show(string name, Mesh mesh, Vector3 at = default) => new()
    {
        Name = name,
        Mesh = mesh,
        Position = at,
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
    };

    private Node3D Crystalware(string name)
    {
        var coupe = new Node3D { Name = name };
        coupe.AddChild(Show("Glass", _coupe ??= Turned(CoupeProfile, 40, Crystal)));
        return coupe;
    }

    private static Vector3 Round(float radius, float angle, float height) => new(radius * MathF.Cos(angle), height, radius * MathF.Sin(angle));

    /// <summary>The radius of the flute's wall at a height.</summary>
    private static float Radius(float height, float inside)
    {
        for (var i = 1; i < FluteOutside.Length; i++)
        {
            var (low, high) = (FluteOutside[i - 1], FluteOutside[i]);
            if (height <= high.Y && high.Y > low.Y)
            {
                return Mathf.Lerp(low.X, high.X, Mathf.Clamp((height - low.Y) / (high.Y - low.Y), 0, 1)) - inside;
            }
        }

        return FluteOutside[^1].X - inside;
    }

    /// <summary>A profile turned round the upright axis.</summary>
    private static ArrayMesh Turned(IReadOnlyList<Vector2> profile, int segments, Material material)
    {
        var made = new Surface();
        Turn(made, profile, segments, 0);
        return made.Mesh(material);
    }

    /// <summary>Adds a turned profile. Its corners are rounded over where it bends gently and sharp where it does not.</summary>
    private static void Turn(Surface made, IReadOnlyList<Vector2> profile, int segments, float mark, Transform3D? place = null)
    {
        var normals = profile.Skip(1).Select((p, i) => new Vector2(p.Y - profile[i].Y, profile[i].X - p.X).Normalized()).ToArray();
        for (var i = 0; i < normals.Length; i++)
        {
            var below = i > 0 && normals[i].Dot(normals[i - 1]) > 0.45f ? (normals[i] + normals[i - 1]).Normalized() : normals[i];
            var above = i + 1 < normals.Length && normals[i].Dot(normals[i + 1]) > 0.45f ? (normals[i] + normals[i + 1]).Normalized() : normals[i];
            var first = made.Count;
            for (var s = 0; s <= segments; s++)
            {
                var angle = Mathf.Tau * s / segments;
                foreach (var (at, normal) in new[] { (profile[i], below), (profile[i + 1], above) })
                {
                    made.Add(
                        Round(at.X, angle, at.Y),
                        new Vector3(normal.X * MathF.Cos(angle), normal.Y, normal.X * MathF.Sin(angle)),
                        new Vector3(-MathF.Sin(angle), 0, MathF.Cos(angle)),
                        new Vector2((float)s / segments, at.Y),
                        mark,
                        place);
                }
            }

            made.Strip(first, segments);
        }
    }

    /// <summary>The wine inside a glass, up to <paramref name="level"/>: its side a hair within the wall, and its surface.</summary>
    private static ArrayMesh Poured(IReadOnlyList<Vector2> inside, float level, Material material)
    {
        var side = inside.Reverse().TakeWhile(p => p.Y < level).Select(p => new Vector2(MathF.Max(0, p.X - 0.0004f), p.Y + 0.0003f)).ToList();
        var (low, high) = (inside.Reverse().Last(p => p.Y < level), inside.Reverse().First(p => p.Y >= level));
        var brim = Mathf.Lerp(low.X, high.X, (level - low.Y) / (high.Y - low.Y)) - 0.0004f;
        side.Add(new Vector2(brim, level));

        var made = new Surface();
        Turn(made, side, 32, 0);
        var first = made.Count;
        for (var s = 0; s <= 32; s++)
        {
            var angle = Mathf.Tau * s / 32;
            var along = new Vector3(-MathF.Sin(angle), 0, MathF.Cos(angle));
            made.Add(new Vector3(0, level, 0), Vector3.Up, along, new Vector2(s / 32f, 0), 1);
            made.Add(Round(brim, angle, level), Vector3.Up, along, new Vector2(s / 32f, 1), 1);
        }

        made.Strip(first, 32);
        return made.Mesh(material);
    }

    /// <summary>A little wine lying on something, held up at its edge: an oval drop, flat on top.</summary>
    private static ArrayMesh Puddle(float halfLength, float halfWidth, float height, Material material)
    {
        var made = new Surface();
        Turn(
            made,
            [new(1, 0), new(0.97f, 0.45f), new(0.82f, 0.85f), new(0.5f, 1), new(0, 1)],
            20,
            0,
            new Transform3D(Basis.FromScale(new Vector3(halfLength, height, halfWidth)), Vector3.Zero));
        return made.Mesh(material);
    }

    /// <summary>The foot with its stem, snapped off under the bowl and lying on the rim of the foot and the end of the stem.</summary>
    private ArrayMesh Foot()
    {
        var made = new Surface();
        var profile = FluteOutside.TakeWhile(p => p.Y <= Snap).ToArray();
        var lying = Lying(FluteOutside[2].X, 0.0036f, Snap, middle: 0.028f);
        Turn(made, profile, 36, 0, lying);
        Turn(made, [profile[^1], new Vector2(0.002f, Snap + 0.0022f), new Vector2(0, Snap + 0.0008f)], 9, 1, lying);
        return made.Mesh(Cut);
    }

    /// <summary>
    /// How something turned lies on its side: on a ring of <paramref name="low"/> radius at its foot and one of
    /// <paramref name="high"/> radius <paramref name="length"/> up its axis, with the axis along +X and the point
    /// <paramref name="middle"/> up it over the origin.
    /// </summary>
    private static Transform3D Lying(float low, float high, float length, float middle)
    {
        var nose = MathF.Asin((high - low) / length);
        var up = new Vector3(MathF.Cos(nose), MathF.Sin(nose), 0);
        return new Transform3D(new Basis(new Vector3(up.Y, -up.X, 0), up, Vector3.Back), new Vector3(-middle * up.X, low * MathF.Cos(nose), 0));
    }

    /// <summary>The bottom of the bowl, lying on its side, its wall broken off unevenly all round.</summary>
    private ArrayMesh Bowl(Random random)
    {
        const int Columns = 48, Rows = 9;
        const float Bottom = 0.0665f;

        // Long points and deep notches, not a saw.
        var teeth = Enumerable.Range(0, 11).Select(i => (i % 2 == 0 ? 0.098f : 0.126f) + ((float)random.NextDouble() * 0.024f)).ToArray();
        float Edge(int column)
        {
            var along = (float)(column % Columns) / Columns * teeth.Length;
            var tooth = (int)along;
            return Mathf.Lerp(teeth[tooth], teeth[(tooth + 1) % teeth.Length], along - tooth);
        }

        var made = new Surface();
        var lying = Lying(Radius(Bottom + 0.004f, 0), Radius(0.112f, 0), 0.112f - Bottom, middle: 0.03f);
        lying.Origin -= lying.Basis.Y * Bottom;
        foreach (var inside in new[] { false, true })
        {
            var first = made.Count;
            for (var row = 0; row <= Rows; row++)
            {
                for (var column = 0; column <= Columns; column++)
                {
                    var angle = Mathf.Tau * column / Columns;
                    var height = Mathf.Lerp(Bottom, Edge(column), (float)row / Rows);
                    var radius = MathF.Max(0.0005f, Radius(height, inside ? Wall : 0));
                    var slope = (Radius(height + 0.002f, 0) - Radius(height - 0.002f, 0)) / 0.004f;
                    var normal = new Vector3(MathF.Cos(angle), -slope, MathF.Sin(angle)).Normalized() * (inside ? -1 : 1);
                    made.Add(Round(radius, angle, height), normal, new Vector3(-MathF.Sin(angle), 0, MathF.Cos(angle)), new Vector2((float)column / Columns, height), 0, lying);
                }
            }

            made.Grid(first, Columns, Rows);
        }

        // The broken edge, between the two walls.
        var edge = made.Count;
        for (var column = 0; column <= Columns; column++)
        {
            var angle = Mathf.Tau * column / Columns;
            var height = Edge(column);
            var along = new Vector3(-MathF.Sin(angle), 0, MathF.Cos(angle));
            made.Add(Round(Radius(height, 0), angle, height), Vector3.Up, along, new Vector2((float)column / Columns, height), 1, lying);
            made.Add(Round(Radius(height, Wall), angle, height), Vector3.Up, along, new Vector2((float)column / Columns, height), 1, lying);
        }

        made.Strip(edge, Columns);
        return made.Mesh(Cut);
    }

    /// <summary>A piece of the bowl's wall, still curved: an uneven outline lying on its back or bridged over.</summary>
    private ArrayMesh Shard(Random random)
    {
        const int Around = 24, Rings = 3;
        var corners = 5 + random.Next(3);
        var outline = Enumerable.Range(0, corners).Select(i =>
        {
            var angle = (i + 0.7f * (float)random.NextDouble()) * Mathf.Tau / corners;
            var out_ = 0.62f + (0.38f * (float)random.NextDouble());
            return new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * out_;
        }).ToArray();
        Vector2 Outline(int step)
        {
            var along = (float)(step % Around) / Around * corners;
            var corner = (int)along;
            return outline[corner].Lerp(outline[(corner + 1) % corners], along - corner);
        }

        // Half as wide as it reaches round the glass, in radians, and half as long as it reaches up it, in metres.
        var wide = 0.42f + (0.45f * (float)random.NextDouble());
        var longest = 0.011f + (0.013f * (float)random.NextDouble());
        var height = 0.1f + (0.05f * (float)random.NextDouble());
        var turn = (float)random.NextDouble();
        var bridged = random.Next(2) == 0;
        var radius = Radius(height, 0);
        var lift = bridged ? -(radius - Wall) * MathF.Cos(wide * 0.8f) : radius;
        var sign = bridged ? 1f : -1f;

        void Put(Surface made, Vector2 at, float deep, float facing, float mark)
        {
            var angle = at.X * wide;
            var direction = new Vector3(MathF.Sin(angle), sign * MathF.Cos(angle), 0);
            var place = (direction * (radius - deep)) + new Vector3(0, lift, at.Y * longest);
            var along = new Vector3(MathF.Cos(angle), -sign * MathF.Sin(angle), 0);
            var normal = mark > 0 ? ((along * at.X) + (Vector3.Back * at.Y)).Normalized() : direction * facing;
            made.Add(place with { Y = MathF.Max(0, place.Y) }, normal, along, new Vector2(turn + (angle / Mathf.Tau), height + (at.Y * longest)), mark);
        }

        var made = new Surface();
        foreach (var inside in new[] { false, true })
        {
            var first = made.Count;
            for (var ring = 0; ring <= Rings; ring++)
            {
                for (var step = 0; step <= Around; step++)
                {
                    Put(made, Outline(step) * ((float)ring / Rings), inside ? Wall : 0, inside ? -1 : 1, 0);
                }
            }

            made.Grid(first, Around, Rings);
        }

        var edge = made.Count;
        for (var step = 0; step <= Around; step++)
        {
            Put(made, Outline(step), 0, 1, 1);
            Put(made, Outline(step), Wall, 1, 1);
        }

        made.Strip(edge, Around);
        return made.Mesh(Cut);
    }

    /// <summary>A sliver: a long three-sided needle, a little bent, thickest off its middle.</summary>
    private ArrayMesh Splinter(Random random)
    {
        const int Steps = 6;
        var length = 0.014f + (0.02f * (float)random.NextDouble());
        var width = 0.0011f + (0.0013f * (float)random.NextDouble());
        var bend = 0.0025f * ((float)random.NextDouble() - 0.5f);
        var thickest = 0.3f + (0.25f * (float)random.NextDouble());
        Vector3[] Section(int step)
        {
            var along = (float)step / Steps;
            var size = along < thickest ? 0.25f + (0.75f * along / thickest) : MathF.Max(0.02f, 1 - ((along - thickest) / (1 - thickest)));
            var middle = new Vector3((along - 0.5f) * length, 0, bend * 4 * along * (1 - along));
            return
            [
                middle + new Vector3(0, 0, -width * size),
                middle + new Vector3(0, 0, width * size * 0.8f),
                middle + new Vector3(0, width * size * 0.9f, width * size * 0.15f),
            ];
        }

        var made = new Surface();
        for (var step = 0; step < Steps; step++)
        {
            var (near, far) = (Section(step), Section(step + 1));
            for (var side = 1; side < 3; side++)
            {
                var next = (side + 1) % 3;
                made.Flat([near[side], near[next], far[next], far[side]], 0.55f);
            }
        }

        return made.Mesh(Cut);
    }

    /// <summary>A crumb of glass: a few uneven flat faces over a small base.</summary>
    private ArrayMesh Chip(Random random)
    {
        var size = 0.0014f + (0.0014f * (float)random.NextDouble());
        var corners = 3 + random.Next(2);
        var foot = Enumerable.Range(0, corners).Select(i =>
        {
            var angle = (i + (0.6f * (float)random.NextDouble())) * Mathf.Tau / corners;
            return Round(size * (0.6f + (0.5f * (float)random.NextDouble())), angle, 0);
        }).ToArray();
        var top = new Vector3(size * 0.3f * ((float)random.NextDouble() - 0.5f), size * (0.5f + (0.5f * (float)random.NextDouble())), 0);
        var made = new Surface();
        for (var i = 0; i < corners; i++)
        {
            made.Flat([foot[i], foot[(i + 1) % corners], top], 0.5f);
        }

        return made.Mesh(Cut);
    }

    /// <summary>A surface being built. Its faces are wound to face the way their normals point.</summary>
    private sealed class Surface
    {
        private readonly List<Vector3> _vertices = [];
        private readonly List<Vector3> _normals = [];
        private readonly List<float> _tangents = [];
        private readonly List<Vector2> _uvs = [];
        private readonly List<Color> _colours = [];
        private readonly List<int> _indices = [];

        public int Count => _vertices.Count;

        public void Add(Vector3 at, Vector3 normal, Vector3 tangent, Vector2 uv, float mark, Transform3D? place = null)
        {
            if (place is { } to)
            {
                at = to * at;
                normal = (to.Basis.Inverse().Transposed() * normal).Normalized();
                tangent = (to.Basis * tangent).Normalized();
            }

            _vertices.Add(at);
            _normals.Add(normal);
            _tangents.AddRange([tangent.X, tangent.Y, tangent.Z, 1]);
            _uvs.Add(uv);
            _colours.Add(new Color(mark, 0, 0));
        }

        /// <summary>Joins vertices added in pairs into a band of <paramref name="segments"/> quads.</summary>
        public void Strip(int first, int segments)
        {
            for (var s = 0; s < segments; s++)
            {
                var at = first + (s * 2);
                Quad(at, at + 1, at + 3, at + 2);
            }
        }

        /// <summary>Joins vertices added row by row, <paramref name="columns"/> + 1 to a row.</summary>
        public void Grid(int first, int columns, int rows)
        {
            for (var row = 0; row < rows; row++)
            {
                for (var column = 0; column < columns; column++)
                {
                    var at = first + (row * (columns + 1)) + column;
                    Quad(at, at + 1, at + columns + 2, at + columns + 1);
                }
            }
        }

        /// <summary>A flat face, looking up and away from the origin's axis.</summary>
        public void Flat(Vector3[] corners, float mark)
        {
            var normal = (corners[1] - corners[0]).Cross(corners[2] - corners[0]);
            if (normal.LengthSquared() < 1e-20f)
            {
                return;
            }

            normal = normal.Normalized();
            var middle = corners.Aggregate(Vector3.Zero, (a, b) => a + b) / corners.Length;
            var away = new Vector3(0, 0.3f, middle.Z * 1000);
            if (normal.Y < -0.01f || (MathF.Abs(normal.Y) <= 0.01f && normal.Dot(away) < 0))
            {
                normal = -normal;
            }

            var first = Count;
            foreach (var corner in corners)
            {
                Add(corner, normal, (corners[1] - corners[0]).Normalized(), Vector2.Zero, mark);
            }

            for (var i = 2; i < corners.Length; i++)
            {
                Triangle(first, first + i - 1, first + i);
            }
        }

        public ArrayMesh Mesh(Material material)
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Godot.Mesh.ArrayType.Max);
            arrays[(int)Godot.Mesh.ArrayType.Vertex] = _vertices.ToArray();
            arrays[(int)Godot.Mesh.ArrayType.Normal] = _normals.ToArray();
            arrays[(int)Godot.Mesh.ArrayType.Tangent] = _tangents.ToArray();
            arrays[(int)Godot.Mesh.ArrayType.TexUV] = _uvs.ToArray();
            arrays[(int)Godot.Mesh.ArrayType.Color] = _colours.ToArray();
            arrays[(int)Godot.Mesh.ArrayType.Index] = _indices.ToArray();
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Godot.Mesh.PrimitiveType.Triangles, arrays);
            mesh.SurfaceSetMaterial(0, material);
            return mesh;
        }

        private void Quad(int a, int b, int c, int d)
        {
            Triangle(a, b, c);
            Triangle(a, c, d);
        }

        private void Triangle(int a, int b, int c)
        {
            var face = (_vertices[b] - _vertices[a]).Cross(_vertices[c] - _vertices[a]);
            if (face.LengthSquared() < 1e-22f)
            {
                return;
            }

            // Godot's front faces are wound clockwise.
            var outward = face.Dot(_normals[a] + _normals[b] + _normals[c]) > 0;
            _indices.AddRange(outward ? [a, c, b] : [a, b, c]);
        }
    }
}
