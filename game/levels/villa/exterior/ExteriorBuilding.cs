using Godot;

namespace Concessionaire.Game.Levels.Villa.Exterior;

/// <summary>
/// A neighbouring apartment building, belle-époque or Art Deco, built from boxes on ready. The
/// building stands on this node: x from 0 to its width, z from 0 back to -depth, front face on
/// z = 0 looking along +Z. The facade shader draws the windows from the mesh's metre UVs, so
/// widths are whole bays and heights whole floors.
/// </summary>
public partial class ExteriorBuilding : Node3D
{
    public enum BuildingStyle
    {
        BelleEpoque,
        ArtDeco,
    }

    /// <summary>Which faces have windows.</summary>
    [System.Flags]
    public enum Faces
    {
        None = 0,
        Front = 1,
        Left = 2,
        Right = 4,
        Back = 8,
    }

    // Must match facade.gdshader.
    private const float BelleBay = 3.1f;
    private const float DecoBay = 3.6f;
    private const float BelleGround = 4.8f;
    private const float DecoGround = 4.4f;
    private const float BelleFloor = 3.6f;
    private const float DecoFloor = 3.3f;

    private const float Windowed = 0.25f;
    private const float Plain = 0.5f;
    private const float Railing = 0.75f;

    private static ShaderMaterial? _material;
    private static ShaderMaterial? _closeMaterial;

    [Export]
    public BuildingStyle Style { get; set; } = BuildingStyle.BelleEpoque;

    [Export(PropertyHint.Range, "1,24,1")]
    public int Bays { get; set; } = 6;

    /// <summary>Floors above the ground floor.</summary>
    [Export(PropertyHint.Range, "0,12,1")]
    public int Floors { get; set; } = 5;

    [Export]
    public float Depth { get; set; } = 14f;

    [Export]
    public Faces Windows { get; set; } = Faces.Front;

    [Export(PropertyHint.Range, "0,255,1")]
    public int Seed { get; set; } = 1;

    /// <summary>
    /// For buildings one can walk up to: every shop on the ground floor is shut, and the ground floor has the
    /// texture, joints and ribbed shutters that show from close by.
    /// </summary>
    [Export]
    public bool ShopsShut { get; set; }

    /// <summary>A domed cupola on the street corner (belle-époque corner blocks): the front corner on
    /// the windowed side, the right unless only the left side has windows.</summary>
    [Export]
    public bool Cupola { get; set; }

    public override void _Ready()
    {
        var shader = GD.Load<Shader>("res://levels/villa/exterior/shaders/facade.gdshader");
        var material = ShopsShut ? _closeMaterial ??= Close(shader) : _material ??= new ShaderMaterial { Shader = shader };
        var deco = Style == BuildingStyle.ArtDeco;
        var bay = deco ? DecoBay : BelleBay;
        var groundH = deco ? DecoGround : BelleGround;
        var floorH = deco ? DecoFloor : BelleFloor;
        var w = Bays * bay;
        var h = groundH + Floors * floorH;
        var d = Depth;
        var style = deco ? 1f : 0f;
        var seed = Seed / 255f;
        Color K(float kind) => new(kind, seed, style);
        Color Face(Faces f) => K((Windows & f) != 0 ? Windowed : Plain);
        var m = new ExteriorMesh();
        var rng = new RandomNumberGenerator { Seed = (ulong)(Seed * 7919 + 3) };

        m.Box(new Vector3(0, 0, -d), new Vector3(w, h, 0), [Face(Faces.Front), Face(Faces.Back), Face(Faces.Right), Face(Faces.Left), K(Plain)]);

        // Plinth, string courses, cornice and parapet across the front.
        m.Box(new Vector3(-0.08f, 0, -0.1f), new Vector3(w + 0.08f, 0.55f, 0.14f), K(Plain));
        for (var f = 1; f <= Floors; f++)
        {
            var y = groundH + (f - 1) * floorH;
            m.Box(new Vector3(-0.05f, y - 0.1f, -0.1f), new Vector3(w + 0.05f, y + 0.12f, deco ? 0.2f : 0.12f), K(Plain));
        }

        var corniceOut = deco ? 0.25f : 0.55f;
        m.Box(new Vector3(-corniceOut, h - 0.45f, -d - corniceOut), new Vector3(w + corniceOut, h, corniceOut), K(Plain));
        m.Box(new Vector3(-0.1f, h, -d), new Vector3(w + 0.1f, h + 0.9f, 0.05f), K(Plain));

        // Balconies.
        for (var f = 1; f <= Floors; f++)
        {
            var y = groundH + (f - 1) * floorH;
            if (deco)
            {
                // Continuous balconies with solid fronts on alternate runs of bays.
                if (f % 2 == 0 || rng.Randf() < 0.35f)
                {
                    var x0 = bay * rng.RandiRange(0, Mathf.Max(0, Bays / 3));
                    var x1 = w - bay * rng.RandiRange(0, Mathf.Max(0, Bays / 3));
                    m.Box(new Vector3(x0, y - 0.1f, 0), new Vector3(x1, y + 0.08f, 1.05f), K(Plain), default, true, true);
                    m.Box(new Vector3(x0, y + 0.08f, 0.95f), new Vector3(x1, y + 1.0f, 1.05f), K(Plain));
                }
            }
            else
            {
                for (var b = 0; b < Bays; b++)
                {
                    if (f == 1 || rng.Randf() < 0.4f)
                    {
                        var cx = (b + 0.5f) * bay;
                        var hw = f == 1 ? bay * 0.5f : 0.95f;
                        m.Box(new Vector3(cx - hw, y - 0.12f, 0), new Vector3(cx + hw, y + 0.06f, 0.85f), K(Plain), default, true, true);
                        Rail(m, new Vector3(cx - hw + 0.05f, y + 0.06f, 0.8f), new Vector3(cx + hw - 0.05f, y + 0.06f, 0.8f), K(Railing));
                        Rail(m, new Vector3(cx - hw + 0.05f, y + 0.06f, 0.05f), new Vector3(cx - hw + 0.05f, y + 0.06f, 0.8f), K(Railing));
                        Rail(m, new Vector3(cx + hw - 0.05f, y + 0.06f, 0.8f), new Vector3(cx + hw - 0.05f, y + 0.06f, 0.05f), K(Railing));
                    }
                }
            }
        }

        // Art Deco: a stepped tower over the middle bays.
        if (deco && Bays >= 4)
        {
            var tw = Mathf.Max(2, Bays / 3) * bay;
            var tx = (w - tw) / 2f;
            m.Box(new Vector3(tx, h, -d * 0.7f), new Vector3(tx + tw, h + floorH * 1.4f, -0.6f), K(Plain));
            m.Box(new Vector3(tx + 0.8f, h + floorH * 1.4f, -d * 0.6f), new Vector3(tx + tw - 0.8f, h + floorH * 1.9f, -1.4f), K(Plain));
            // Vertical fins up the tower's face.
            for (var i = 0; i <= 2; i++)
            {
                var fx = tx + tw * i / 2f;
                m.Box(new Vector3(fx - 0.12f, groundH, -0.1f), new Vector3(fx + 0.12f, h + floorH * 1.4f, 0.35f), K(Plain));
            }
        }

        // Rooftop clutter: stair housings, water tanks, laundry rooms.
        var huts = rng.RandiRange(1, 3);
        for (var i = 0; i < huts; i++)
        {
            var hx = rng.RandfRange(1f, w - 4f);
            var hz = -rng.RandfRange(3f, Mathf.Max(3.5f, d - 4f));
            m.Box(new Vector3(hx, h, hz - 2.5f), new Vector3(hx + rng.RandfRange(2f, 3.5f), h + rng.RandfRange(2f, 2.8f), hz), K(Plain));
        }

        var mesh = m.Commit(material);
        if (Cupola && !deco)
        {
            mesh = AddCupola(mesh, material, w, h, K(Plain));
        }

        var building = ExteriorMesh.Instance("Building", mesh);
        if (ShopsShut)
        {
            building.SetInstanceShaderParameter("open_shops", 0f);
        }

        AddChild(building);
    }

    private static ShaderMaterial Close(Shader shader)
    {
        const string textures = "res://art/rooms/textures/";
        var m = new ShaderMaterial { Shader = shader };
        m.SetShaderParameter("close_by", 1f);
        m.SetShaderParameter("plaster_tex", GD.Load<Texture2D>(textures + "plaster_worn_diff.jpg"));
        m.SetShaderParameter("plaster_nor", GD.Load<Texture2D>(textures + "plaster_worn_nor.jpg"));
        m.SetShaderParameter("grime_tex", GD.Load<Texture2D>(textures + "grime_noise.png"));
        return m;
    }

    private static void Rail(ExteriorMesh m, Vector3 a, Vector3 b, Color c)
    {
        var up = new Vector3(0, 1.0f, 0);
        var len = a.DistanceTo(b);
        m.Quad(a, b, b + up, a + up, new Vector2(0, 0), new Vector2(len, 0), new Vector2(len, 1f), new Vector2(0, 1f), c);
    }

    private ArrayMesh AddCupola(ArrayMesh mesh, Material material, float w, float h, Color c)
    {
        var m = new ExteriorMesh();
        var left = Windows.HasFlag(Faces.Left) && !Windows.HasFlag(Faces.Right);
        var centre = new Vector3(left ? 2.2f : w - 2.2f, h + 0.9f, -2.2f);
        m.Tube([centre, centre + new Vector3(0, 3.2f, 0)], [2.0f, 2.0f], 16, c);
        var path = new System.Collections.Generic.List<Vector3>();
        var radii = new System.Collections.Generic.List<float>();
        for (var i = 0; i <= 8; i++)
        {
            var a = Mathf.Pi / 2f * i / 8f;
            path.Add(centre + new Vector3(0, 3.2f + Mathf.Sin(a) * 2.6f, 0));
            radii.Add(Mathf.Max(0.05f, Mathf.Cos(a) * 2.25f));
        }

        path.Add(centre + new Vector3(0, 6.4f, 0));
        radii.Add(0.05f);
        m.Tube(path, radii, 16, c);
        return m.Commit(material, mesh);
    }
}
