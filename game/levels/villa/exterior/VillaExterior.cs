using System.Collections.Generic;
using Godot;

namespace Concessionaire.Game.Levels.Villa.Exterior;

/// <summary>
/// Everything seen through the villa's windows on a wet New Year's Eve: the sky, the rain, the
/// lightning, and the hook-up to the rooms' glass. Lives in the villa atmosphere, so it is in
/// every scene that shows the villa. The streets, gardens, river and buildings are its children
/// in <c>villa_exterior.tscn</c>; this node adds what follows the eye.
/// <para>
/// Hooks into the rooms at run time, by name, so the room scenes need no changes:
/// window panes (<c>*_Glass</c>), the glazed terrace and balcony doors (<c>DoorLeaf_terrace_*</c>,
/// <c>DoorLeaf_office_balcony_*</c>) and the hall lantern's sky panels (<c>M_Sky</c>) get the
/// rain-on-glass shader; the old painted backdrops (<c>*Backdrop*</c>) are hidden; interior
/// lights stop lighting the exterior layer; cool lights (the sky key through the windows) swell
/// with each flash of lightning.
/// </para>
/// </summary>
public partial class VillaExterior : Node3D
{
    /// <summary>Render layer of everything outside (layer 18). Only exterior lights light it.</summary>
    public const uint ExteriorLayer = 1u << 17;

    /// <summary>
    /// Render layer of what stands outside below the terrace's edge (layer 19). The lamps up there cast no
    /// shadows and would shine through the terrace on to it, so they leave this layer alone.
    /// </summary>
    public const uint BelowLayer = 1u << 18;

    /// <summary>
    /// Render layer of the parts of the rooms that show on the fronts (layer 17). The lamps outside light it, but
    /// not the beams that throw a room's own light out through its windows: from inside, those would show on it.
    /// </summary>
    public const uint FrontsLayer = 1u << 16;

    private const string ShaderDir = "res://levels/villa/exterior/shaders/";
    private const int MaxLights = 40;
    private const int MaxBoxes = 12;

    private readonly List<ShaderMaterial> _flashMaterials = [];
    private readonly List<ShaderMaterial> _lightMaterials = [];
    private readonly List<(Light3D Light, float Energy)> _skyKeys = [];
    private readonly HashSet<ulong> _seen = [];
    private readonly List<Aabb> _panes = [];
    private readonly List<OccluderInstance3D> _occluders = [];
    private readonly RandomNumberGenerator _rng = new();
    private ShaderMaterial _glass = null!;
    private GpuParticles3D _rain = null!;
    private readonly List<MeshInstance3D> _veils = [];
    private MeshInstance3D _sky = null!;
    private double _nextFlash;
    private double _flashTime = -1;
    private readonly List<(double At, float Strength)> _pulses = [];
    private Vector3 _flashDir = new(0.4f, 0.25f, -0.9f);
    private DirectionalLight3D? _flashLight;

    /// <summary>Raised as lightning flashes, with its strength (0..1) and direction.</summary>
    [Signal]
    public delegate void LightningEventHandler(float strength, Vector3 direction);

    /// <summary>Lower corners of boxes no rain falls in (the house), in world space.</summary>
    [Export]
    public Vector3[] HouseMin { get; set; } = [];

    /// <summary>Upper corners of the boxes in <see cref="HouseMin"/>.</summary>
    [Export]
    public Vector3[] HouseMax { get; set; } = [];

    /// <summary>Raindrops in the air round the eye at any moment.</summary>
    [Export]
    public int RainDrops { get; set; } = 14000;

    /// <summary>Seconds between flashes of lightning, least and most. 0 turns lightning off.</summary>
    [Export]
    public Vector2 LightningInterval { get; set; } = new(24f, 70f);

    /// <summary>How much the sky key lights through the windows swell with a flash.</summary>
    [Export(PropertyHint.Range, "0,4,0.05")]
    public float LightningOnInterior { get; set; } = 0.6f;

    /// <summary>How strongly a flash lights the fronts and the ground outside; 0 leaves it in the sky, for looking out of a window.</summary>
    [Export(PropertyHint.Range, "0,4,0.05")]
    public float LightningOnExterior { get; set; }

    /// <summary>How much rain runs on the window glass (0 dry, 1 a downpour).</summary>
    [Export(PropertyHint.Range, "0,1,0.01")]
    public float RainOnGlass { get; set; } = 0.85f;

    /// <summary>Corners of the boxes of open air outside the house, kept clear of the rooms' haze.</summary>
    [Export]
    public Vector3[] ClearAirMin { get; set; } =
    [
        new(-120f, -12f, -160f), new(-120f, -12f, 5.8f), new(-120f, -12f, -18.6f), new(26.4f, -12f, -18.6f),
        new(-17.95f, 12.6f, -18.6f), new(-17.95f, -12f, -18.6f), new(6.95f, -12f, -18.6f),
        new(-17.95f, -12f, -0.05f), new(6.95f, 4f, -0.05f), new(-6.95f, 9.3f, -18.6f),
    ];

    /// <summary>Far corners matching <see cref="ClearAirMin"/>.</summary>
    [Export]
    public Vector3[] ClearAirMax { get; set; } =
    [
        new(120f, 60f, -18.6f), new(120f, 60f, 120f), new(-17.95f, 60f, 5.8f), new(120f, 60f, 5.8f),
        new(26.4f, 60f, 5.8f), new(-6.95f, 12.6f, -16.45f), new(26.4f, 12.6f, -17.05f),
        new(-6.95f, 12.6f, 5.8f), new(26.4f, 12.6f, 5.8f), new(6.95f, 12.6f, -16.4f),
    ];

    /// <summary>
    /// Whether what stands outside throws shadows in the rooms' own lights, the storm keys at the
    /// windows among them. Off where the house has shutters and eaves that would dim the rooms.
    /// </summary>
    [Export]
    public bool ShadesRooms { get; set; } = true;

    /// <summary>
    /// Parts of the rooms that show on the fronts, by the start of their names: door leaves, window frames, the
    /// balcony. The lamps outside light them too. Empty where the house is only looked out of.
    /// </summary>
    [Export]
    public string[] LitFromOutside { get; set; } = [];

    /// <summary>Strength of the cold light from the clouds on the exterior.</summary>
    [Export]
    public float SkyLightEnergy { get; set; } = 0.12f;

    /// <summary>Brightness of the sky dome. The rooms' windows keep it at 1; outdoors roofs need to stand out against it.</summary>
    [Export]
    public float SkyExposure { get; set; } = 1f;

    public override void _Ready()
    {
        _rng.Seed = 1951;
        _nextFlash = LightningInterval.X > 0 ? _rng.RandfRange(8f, LightningInterval.X) : double.MaxValue;
        _glass = new ShaderMaterial { Shader = GD.Load<Shader>(ShaderDir + "window_rain.gdshader"), RenderPriority = 10 };
        _glass.SetShaderParameter("rain", RainOnGlass);

        AddSky();
        AddSkyLight();
        AddFlashLight();
        AddClearAir();
        AddRain();
        CollectMaterials(this);
        PushLights();
        PushHouse();

        GetTree().NodeAdded += OnNodeAdded;
        Callable.From(ScanScene).CallDeferred();
    }

    public override void _ExitTree()
    {
        GetTree().NodeAdded -= OnNodeAdded;
        foreach (var (light, energy) in _skyKeys)
        {
            if (IsInstanceValid(light))
            {
                light.LightEnergy = energy; // not the flash's, for the outside that may take over
            }
        }
    }

    public override void _Process(double delta)
    {
        if (GetViewport().GetCamera3D() is { } camera)
        {
            var eye = camera.GlobalPosition;
            _rain.GlobalPosition = eye + new Vector3(0f, 4f, 0f);
            foreach (var veil in _veils)
            {
                veil.GlobalPosition = new Vector3(eye.X, 8f, eye.Z);
            }
        }

        UpdateLightning(delta);
    }

    private void AddSky()
    {
        var material = new ShaderMaterial { Shader = GD.Load<Shader>(ShaderDir + "night_sky.gdshader") };
        material.SetShaderParameter("exposure", SkyExposure);
        _sky = new MeshInstance3D
        {
            Name = "SkyDome",
            Mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 48, Rings = 24, Material = material },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            GIMode = GeometryInstance3D.GIModeEnum.Disabled,
            CustomAabb = new Aabb(new Vector3(-1e5f, -1e5f, -1e5f), new Vector3(2e5f, 2e5f, 2e5f)),
        };
        AddChild(_sky);
    }

    private void AddFlashLight()
    {
        if (LightningOnExterior <= 0f)
        {
            return;
        }

        _flashLight = new DirectionalLight3D
        {
            Name = "FlashLight",
            LightColor = new Color(0.72f, 0.82f, 1f),
            LightCullMask = ExteriorLayer | BelowLayer,
            LightBakeMode = Light3D.BakeMode.Disabled,
            LightVolumetricFogEnergy = 0f,
            LightSpecular = 0.1f, // a whole cloud of light, with no point to mirror
            SkyMode = DirectionalLight3D.SkyModeEnum.LightOnly,
            Visible = false,
        };
        AddChild(_flashLight);
    }

    /// <summary>
    /// The rooms' volumetric haze must stop at the walls: lit by the window lights, outdoor
    /// haze would turn every pane into a white card. Negative fog volumes clear the air outside
    /// the house; the exterior shaders carry their own atmospheric perspective.
    /// </summary>
    private void AddClearAir()
    {
        var clear = new FogMaterial { Density = -0.04f };
        for (var i = 0; i < ClearAirMin.Length && i < ClearAirMax.Length; i++)
        {
            var min = ClearAirMin[i];
            var max = ClearAirMax[i];
            AddChild(new FogVolume
            {
                Name = $"ClearAir{i}",
                Shape = RenderingServer.FogVolumeShape.Box,
                Size = max - min,
                Material = clear,
                Position = (min + max) / 2f,
            });
        }
    }

    /// <summary>The cold glow of the clouds on everything outside; it brightens with lightning.</summary>
    private void AddSkyLight()
    {
        var light = new DirectionalLight3D
        {
            Name = "SkyLight",
            LightColor = new Color(0.56f, 0.64f, 0.82f),
            LightEnergy = SkyLightEnergy,
            LightCullMask = ExteriorLayer | BelowLayer,
            ShadowEnabled = false,
            LightVolumetricFogEnergy = 0f,
            LightBakeMode = Light3D.BakeMode.Disabled,
            LightSpecular = 0.6f,
        };
        AddChild(light);
        light.LookAtFromPosition(Vector3.Zero, new Vector3(-0.35f, -1f, 0.45f), Vector3.Forward);
        _skyKeys.Add((light, light.LightEnergy));
    }

    private void AddRain()
    {
        var streak = new ShaderMaterial { Shader = GD.Load<Shader>(ShaderDir + "rain_streak.gdshader") };
        var process = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(18f, 8f, 18f),
            Direction = new Vector3(0.1f, -1f, 0.05f),
            Spread = 3f,
            InitialVelocityMin = 8.5f,
            InitialVelocityMax = 10.5f,
            Gravity = Vector3.Zero,
            ParticleFlagAlignY = true,
        };
        _rain = new GpuParticles3D
        {
            Name = "Rain",
            Amount = RainDrops,
            Lifetime = 2.0,
            Preprocess = 2.0,
            LocalCoords = false,
            ProcessMaterial = process,
            DrawPass1 = new QuadMesh { Size = Vector2.One, Material = streak },
            VisibilityAabb = new Aabb(new Vector3(-24f, -30f, -24f), new Vector3(48f, 44f, 48f)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Layers = ExteriorLayer,
        };
        AddChild(_rain);

        // Veils of rain further out, where single drops are too small to see.
        var veilShader = GD.Load<Shader>(ShaderDir + "rain_veil.gdshader");
        var rings = new (float Radius, float Intensity, float Columns)[] { (22f, 0.55f, 5f), (38f, 0.45f, 3.5f), (70f, 0.4f, 2.2f) };
        for (var i = 0; i < rings.Length; i++)
        {
            var (radius, intensity, columns) = rings[i];
            var material = new ShaderMaterial { Shader = veilShader };
            material.SetShaderParameter("radius", radius);
            material.SetShaderParameter("intensity", intensity);
            material.SetShaderParameter("columns", columns);
            material.SetShaderParameter("seed", i + 1f);
            var veil = new MeshInstance3D
            {
                Name = $"RainVeil{i + 1}",
                Mesh = new CylinderMesh
                {
                    TopRadius = radius,
                    BottomRadius = radius,
                    Height = 40f,
                    RadialSegments = 64,
                    Rings = 1,
                    CapTop = false,
                    CapBottom = false,
                    Material = material,
                },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                GIMode = GeometryInstance3D.GIModeEnum.Disabled,
                Layers = ExteriorLayer,
            };
            AddChild(veil);
            _veils.Add(veil);
        }
    }

    /// <summary>Finds every exterior shader material that takes the flash or the light list.</summary>
    private void CollectMaterials(Node root)
    {
        var found = new HashSet<ShaderMaterial>();
        void Consider(Material? m)
        {
            if (m is ShaderMaterial sm && sm.Shader is not null && found.Add(sm))
            {
                foreach (var u in sm.Shader.GetShaderUniformList())
                {
                    var name = (string)u.AsGodotDictionary()["name"];
                    if (name == "flash")
                    {
                        _flashMaterials.Add(sm);
                    }
                    else if (name == "light_count")
                    {
                        _lightMaterials.Add(sm);
                    }
                }
            }
        }

        foreach (var node in root.FindChildren("*", "GeometryInstance3D", true, false))
        {
            var g = (GeometryInstance3D)node;
            Consider(g.MaterialOverride);
            if (g is MeshInstance3D mi && mi.Mesh is not null)
            {
                for (var s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
                {
                    Consider(mi.GetSurfaceOverrideMaterial(s) ?? mi.Mesh.SurfaceGetMaterial(s));
                }
            }

            if (g is GpuParticles3D p && p.DrawPass1 is { } pass)
            {
                Consider(pass.SurfaceGetMaterial(0));
            }
        }
    }

    /// <summary>Gives the rain, the veils and the river the lamps they catch.</summary>
    /// <summary>Tells the rain and the river which lamps burn: once at the start, and again when one is lit or put out.</summary>
    public void PushLights()
    {
        var positions = new List<Vector4>();
        var colors = new List<Vector4>();
        foreach (var node in FindChildren("*", nameof(ExteriorLamp), true, false))
        {
            if (node is ExteriorLamp { Glow: > 0f, Lit: true } lamp && positions.Count < MaxLights)
            {
                var p = lamp.LightPosition;
                positions.Add(new Vector4(p.X, p.Y, p.Z, lamp.Glow));
                colors.Add(new Vector4(lamp.LightColor.R, lamp.LightColor.G, lamp.LightColor.B, lamp.Reach));
            }
        }

        var count = positions.Count;
        while (positions.Count < MaxLights)
        {
            positions.Add(Vector4.Zero);
            colors.Add(Vector4.Zero);
        }

        foreach (var m in _lightMaterials)
        {
            m.SetShaderParameter("lights", positions.ToArray());
            m.SetShaderParameter("light_colors", colors.ToArray());
            m.SetShaderParameter("light_count", count);
        }
    }

    private void PushHouse()
    {
        var count = Mathf.Min(MaxBoxes, Mathf.Min(HouseMin.Length, HouseMax.Length));
        var min = new Vector4[MaxBoxes];
        var max = new Vector4[MaxBoxes];
        for (var i = 0; i < count; i++)
        {
            min[i] = new Vector4(HouseMin[i].X, HouseMin[i].Y, HouseMin[i].Z, 0f);
            max[i] = new Vector4(HouseMax[i].X, HouseMax[i].Y, HouseMax[i].Z, 0f);
        }

        foreach (var m in _lightMaterials)
        {
            m.SetShaderParameter("box_min", min);
            m.SetShaderParameter("box_max", max);
            m.SetShaderParameter("box_count", count);
        }
    }

    private void ScanScene()
    {
        var root = GetTree().CurrentScene ?? GetTree().Root;
        Visit(root);
        foreach (var node in root.FindChildren("*", "Node", true, false))
        {
            Visit(node);
        }
    }

    private void OnNodeAdded(Node node)
    {
        if (node is MeshInstance3D or Light3D or OccluderInstance3D)
        {
            Callable.From(() => Visit(node)).CallDeferred();
        }
    }

    private void Visit(Node node)
    {
        if (!IsInstanceValid(node) || !node.IsInsideTree() || IsAncestorOf(node) || !_seen.Add(node.GetInstanceId()))
        {
            return;
        }

        if (node is Light3D light)
        {
            light.LightCullMask &= ~(ExteriorLayer | BelowLayer);
            light.ShadowCasterMask = ShadesRooms ? light.ShadowCasterMask | ExteriorLayer : light.ShadowCasterMask & ~ExteriorLayer;

            var c = light.LightColor;
            if (c.B > c.R * 1.3f && light.LightEnergy > 0f)
            {
                _skyKeys.Add((light, light.LightEnergy));
            }

            return;
        }

        if (node is OccluderInstance3D occluder)
        {
            _occluders.Add(occluder);
            OpenOccluders();
            return;
        }

        if (node is not MeshInstance3D mesh || mesh.Mesh is null)
        {
            return;
        }

        var name = mesh.Name.ToString();
        if (System.Array.Exists(LitFromOutside, start => name.StartsWith(start, System.StringComparison.Ordinal)))
        {
            mesh.Layers |= FrontsLayer;
        }

        if (name.Contains("Backdrop", System.StringComparison.Ordinal))
        {
            mesh.Visible = false;
            return;
        }

        if (name.EndsWith("_Glass", System.StringComparison.Ordinal))
        {
            mesh.MaterialOverride = _glass;
            AddPane(mesh);
            return;
        }

        var door = name.StartsWith("DoorLeaf_terrace", System.StringComparison.Ordinal)
            || name.StartsWith("DoorLeaf_office_balcony", System.StringComparison.Ordinal);
        for (var s = 0; s < mesh.Mesh.GetSurfaceCount(); s++)
        {
            var path = mesh.Mesh.SurfaceGetMaterial(s)?.ResourcePath ?? string.Empty;
            var isSky = path.EndsWith("/M_Sky.tres", System.StringComparison.Ordinal);
            var isGlass = door && path.Contains("Glass", System.StringComparison.Ordinal);
            if (isSky || isGlass)
            {
                mesh.SetSurfaceOverrideMaterial(s, _glass);
                AddPane(mesh);
            }
        }
    }

    private void AddPane(MeshInstance3D mesh)
    {
        var bounds = mesh.GlobalTransform * mesh.GetAabb();
        if (bounds.Size.X > 0.6f && bounds.Size.Z > 0.6f && mesh.Name.ToString().Contains("_Window", System.StringComparison.Ordinal))
        {
            return; // the windows of several walls in one: their room's occluders already leave them open
        }

        _panes.Add(bounds.Grow(0.35f));
        OpenOccluders();
    }

    /// <summary>
    /// The rooms' occluder boxes are whole walls, windows and all, and would cull everything
    /// outside. Any occluder that covers a window pane is switched off.
    /// </summary>
    private void OpenOccluders()
    {
        foreach (var occluder in _occluders)
        {
            if (!IsInstanceValid(occluder) || occluder.Occluder is not BoxOccluder3D box)
            {
                continue;
            }

            var bounds = occluder.GlobalTransform * new Aabb(-box.Size / 2f, box.Size);
            foreach (var pane in _panes)
            {
                if (bounds.Intersects(pane))
                {
                    occluder.Occluder = null;
                    break;
                }
            }
        }
    }

    /// <summary>Lightning now: a soft flicker of two to four pulses inside the cloud, somewhere off over the town or the river.</summary>
    public void Strike()
    {
        _flashTime = 0;
        _pulses.Clear();
        var count = _rng.RandiRange(2, 4);
        var at = 0.0;
        var strength = _rng.RandfRange(0.45f, 1f);
        for (var i = 0; i < count; i++)
        {
            _pulses.Add((at, strength * _rng.RandfRange(0.5f, 1f)));
            at += _rng.RandfRange(0.07f, 0.22f);
        }

        var angle = _rng.RandfRange(-Mathf.Pi, Mathf.Pi);
        _flashDir = new Vector3(Mathf.Cos(angle), _rng.RandfRange(0.12f, 0.35f), Mathf.Sin(angle)).Normalized();
        EmitSignal(SignalName.Lightning, strength, _flashDir);
    }

    private void UpdateLightning(double delta)
    {
        _nextFlash -= delta;
        if (_nextFlash <= 0 && LightningInterval.Y > 0)
        {
            _nextFlash = _rng.RandfRange(LightningInterval.X, LightningInterval.Y);
            Strike();
        }

        if (_flashTime < 0)
        {
            return;
        }

        _flashTime += delta;
        var flash = 0f;
        foreach (var (start, s) in _pulses)
        {
            var t = _flashTime - start;
            if (t >= 0)
            {
                // Quick rise, slow fall: no hard strobe.
                flash += s * (float)(Mathf.Min(t / 0.05, 1.0) * Mathf.Exp(-t * 4.5));
            }
        }

        flash = Mathf.Min(flash, 1.2f);
        if (_flashTime > 3.0)
        {
            flash = 0f;
            _flashTime = -1;
        }

        foreach (var m in _flashMaterials)
        {
            m.SetShaderParameter("flash", flash);
            m.SetShaderParameter("flash_dir", _flashDir);
        }

        if (_flashLight is not null)
        {
            // It comes from the lit cloud, which hangs higher than the horizon the sky shows it on.
            _flashLight.Visible = flash > 0.002f;
            _flashLight.LightEnergy = flash * LightningOnExterior;
            _flashLight.LookAt(_flashLight.GlobalPosition - (_flashDir + (Vector3.Up * 0.45f)), Vector3.Up);
        }

        foreach (var (light, energy) in _skyKeys)
        {
            if (IsInstanceValid(light))
            {
                light.LightEnergy = energy * (1f + flash * LightningOnInterior);
            }
        }
    }
}
