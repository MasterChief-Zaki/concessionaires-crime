using System;
using System.Collections.Generic;
using Godot;

namespace Concessionaire.Game.World;

/// <summary>
/// Brings the imported hall (art/main_menu/hall.glb) to life: places lights on the
/// LightAnchor_* empties, flickers the warm lamps, runs the moonlight and the odd flash of
/// lightning, swings the clock pendulum, sets the hands to the real time, drifts the camera
/// and fills the air with dust.
/// </summary>
public partial class HallAtmosphere : Node3D
{
    private static readonly Color WarmLamp = new(1.0f, 0.6f, 0.3f);
    private static readonly Color Candle = new(1.0f, 0.55f, 0.24f);
    private static readonly Color Moon = new(0.62f, 0.74f, 1.0f);

    /// <summary>Render layer for small props that should not shadow the moonbeam.</summary>
    private const uint PropsLayer = 1u << 1;

    private readonly List<Flicker> _flickers = [];
    private readonly RandomNumberGenerator _rng = new();
    private Node3D _hall = null!;
    private Camera3D _camera = null!;
    private Vector3 _cameraHome;
    private Vector3 _cameraTarget;
    private Vector2 _parallax;
    private SpotLight3D _moon = null!;
    private float _moonEnergy;
    private ShaderMaterial? _window;
    private Node3D? _pendulum;
    private Node3D? _hourHand;
    private Node3D? _minuteHand;
    private HallAmbience _ambience = null!;
    private double _time;
    private double _nextLightning = 9.0;
    private double _lightningAge = -1.0;

    [Export]
    public float PendulumAmplitudeDegrees { get; set; } = 5.5f;

    [Export]
    public float PendulumPeriod { get; set; } = 2.0f;

    [Export]
    public bool CameraDrift { get; set; } = true;

    public override void _Ready()
    {
        _rng.Randomize();
        _hall = GetNode<Node3D>("Hall");
        SetUpMaterials(_hall);
        SetUpLights();
        SetUpCamera();
        SetUpDust();
        _ambience = new HallAmbience { Name = "Ambience", TickInterval = PendulumPeriod / 2.0 };
        AddChild(_ambience);
        _pendulum = _hall.FindChild("Clock_Pendulum", true, false) as Node3D;
        _hourHand = _hall.FindChild("Clock_HandHour", true, false) as Node3D;
        _minuteHand = _hall.FindChild("Clock_HandMinute", true, false) as Node3D;
    }

    public override void _Process(double delta)
    {
        _time += delta;
        var t = (float)_time;

        foreach (var f in _flickers)
        {
            f.Update(t, delta, _rng);
        }

        if (_pendulum is not null)
        {
            var phase = Mathf.Tau * t / PendulumPeriod;
            _pendulum.Rotation = new Vector3(Mathf.DegToRad(PendulumAmplitudeDegrees) * Mathf.Sin(phase), 0, 0);
        }

        UpdateClockHands();
        UpdateLightning(delta);
        UpdateCamera(t, delta);
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion)
        {
            var size = GetViewport().GetVisibleRect().Size;
            _parallax = new Vector2(motion.Position.X / size.X - 0.5f, motion.Position.Y / size.Y - 0.5f);
        }
    }

    private void SetUpMaterials(Node root)
    {
        var rain = GD.Load<Shader>("res://art/main_menu/window_rain.gdshader");
        foreach (var node in root.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mi = (MeshInstance3D)node;
            // The lantern's chain would draw a stray line across the table in the moonlight;
            // its pierced panels (a separate mesh) still throw their pattern.
            // Dust, grime and cobweb layers (Overlay_*) are films over other surfaces.
            var meshName = mi.Name.ToString();
            mi.CastShadow = meshName == "Lantern" || meshName.StartsWith("Overlay_", StringComparison.Ordinal)
                ? GeometryInstance3D.ShadowCastingSetting.Off
                : GeometryInstance3D.ShadowCastingSetting.DoubleSided;
            if (mi.Name == "Kursi_Table")
            {
                mi.Layers |= PropsLayer;
            }

            var mesh = mi.Mesh;
            for (var s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                var material = mesh.SurfaceGetMaterial(s);
                var name = material?.ResourceName ?? string.Empty;
                switch (name)
                {
                    case "M_WindowGlass":
                        _window = new ShaderMaterial { Shader = rain };
                        mi.SetSurfaceOverrideMaterial(s, _window);
                        mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                        break;
                    case "M_ClockGlass":
                        mi.SetSurfaceOverrideMaterial(s, new StandardMaterial3D
                        {
                            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                            AlbedoColor = new Color(0.75f, 0.8f, 0.85f, 0.1f),
                            Roughness = 0.04f,
                            MetallicSpecular = 0.9f,
                        });
                        mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                        break;
                    case "M_Mashrabiya":
                    case "M_LanternPanel":
                        if (material is StandardMaterial3D lattice)
                        {
                            var copy = (StandardMaterial3D)lattice.Duplicate();
                            copy.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
                            copy.AlphaScissorThreshold = 0.5f;
                            copy.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
                            mi.SetSurfaceOverrideMaterial(s, copy);
                        }

                        break;
                    case "M_Floor":
                        if (material is StandardMaterial3D boards)
                        {
                            // Dust banked along the walls, a worn path and scuffs, mapped once
                            // across the room on the second UV set.
                            var copy = (StandardMaterial3D)boards.Duplicate();
                            copy.DetailEnabled = true;
                            copy.DetailUVLayer = BaseMaterial3D.DetailUV.UV2;
                            copy.DetailBlendMode = BaseMaterial3D.BlendModeEnum.Mix;
                            copy.DetailAlbedo = GD.Load<Texture2D>("res://art/main_menu/hall_floor_overlay.png");
                            mi.SetSurfaceOverrideMaterial(s, copy);
                        }

                        break;
                    case "M_Wallpaper":
                    case "M_Wood":
                    case "M_Frieze":
                        if (material is StandardMaterial3D aged)
                        {
                            // Old varnish and old paper: duller and darker than the raw scans.
                            var copy = (StandardMaterial3D)aged.Duplicate();
                            copy.AlbedoColor = name == "M_Wallpaper" ? new Color(0.9f, 0.9f, 0.9f) : new Color(0.8f, 0.7f, 0.62f);
                            mi.SetSurfaceOverrideMaterial(s, copy);
                        }

                        break;
                    default:
                        break;
                }
            }
        }
    }

    private Node3D? Anchor(string name) => _hall.FindChild(name, true, false) as Node3D;

    private void SetUpLights()
    {
        AddLamp("Sconce_FarL", 3.2f, 6.5f, shadows: true, dead: false);
        AddLamp("Sconce_FarR", 3.0f, 6.5f, shadows: true, dead: false);
        AddLamp("Sconce_Right", 3.4f, 7.0f, shadows: true, dead: false);
        AddLamp("Sconce_RightNear", 1.8f, 5.0f, shadows: false, dead: false);
        AddLamp("Sconce_Left", 0.7f, 3.2f, shadows: false, dead: true);
        AddLamp("Sconce_Corridor", 1.6f, 4.5f, shadows: false, dead: false);

        var lantern = Anchor("LightAnchor_Lantern");
        if (lantern is not null)
        {
            var light = Omni(lantern.GlobalPosition, WarmLamp, 5.0f, 12f, shadows: true);
            light.LightVolumetricFogEnergy = 0.6f;
            _flickers.Add(new Flicker(light, GlowMaterial("Lantern_Glow", "M_LanternGlow", 5f), 0.06f, 1.7f));

            // The pierced brass hides most of the flame; this unshadowed fill stands in for the
            // light that spills through and bounces off the ceiling.
            var spill = Omni(lantern.GlobalPosition + new Vector3(0, -0.4f, 0), WarmLamp, 1.6f, 9f, shadows: false);
            spill.OmniAttenuation = 1.0f;
            spill.LightVolumetricFogEnergy = 0.3f;
            _flickers.Add(new Flicker(spill, null, 0.06f, 1.7f));
        }

        var candle = Anchor("LightAnchor_Candle");
        if (candle is not null)
        {
            var light = Omni(candle.GlobalPosition, Candle, 1.2f, 3.6f, shadows: false);
            _flickers.Add(new Flicker(light, GlowMaterial("Kursi_Table", "M_Flame", 9f), 0.22f, 6.5f));
        }

        var niche = Anchor("LightAnchor_Niche");
        if (niche is not null)
        {
            var light = Omni(niche.GlobalPosition, Candle, 0.55f, 2.6f, shadows: true);
            _flickers.Add(new Flicker(light, null, 0.18f, 3.0f));
        }

        var corridor = Anchor("LightAnchor_Corridor");
        if (corridor is not null)
        {
            // Strong enough to throw a wedge of warm light through the ajar door into the hall.
            var light = Omni(corridor.GlobalPosition, WarmLamp, 7.5f, 7.5f, shadows: true);
            light.LightVolumetricFogEnergy = 1.3f;
            _flickers.Add(new Flicker(light, null, 0.08f, 1.2f));
        }

        // Moonlight: a spot outside the high window, aimed through it at the floor.
        var target = Anchor("MoonTarget")?.GlobalPosition ?? new Vector3(0, 0, -1);
        var glass = _hall.FindChild("Window_Glass", true, false) as MeshInstance3D;
        var windowCentre = glass is not null ? glass.GlobalTransform * glass.GetAabb().GetCenter() : new Vector3(4.5f, 5.9f, -2.2f);
        var dir = (target - windowCentre).Normalized();
        _moon = new SpotLight3D
        {
            Name = "Moonlight",
            LightColor = Moon,
            LightEnergy = 11f,
            SpotRange = 22f,
            SpotAngle = 17f,
            SpotAngleAttenuation = 0.6f,
            SpotAttenuation = 0.5f,
            ShadowEnabled = true,
            ShadowBlur = 1.2f,
            LightVolumetricFogEnergy = 2.6f,
            LightSpecular = 0.6f,
        };
        // Small props on the table would cut hard black streaks through the moonlit fog.
        _moon.ShadowCasterMask = ~PropsLayer;
        AddChild(_moon);
        _moon.GlobalPosition = windowCentre - dir * 3.5f;
        _moon.LookAt(target, Vector3.Up);
        _moonEnergy = _moon.LightEnergy;
    }

    private void AddLamp(string sconce, float energy, float range, bool shadows, bool dead)
    {
        var anchor = Anchor("LightAnchor_" + sconce);
        if (anchor is null)
        {
            return;
        }

        var light = Omni(anchor.GlobalPosition, WarmLamp, energy, range, shadows);
        var glow = GlowMaterial(sconce, "M_MilkGlass", dead ? 0.6f : 3.2f);
        _flickers.Add(dead
            ? new Flicker(light, glow, 0.0f, 1.0f) { Dying = true }
            : new Flicker(light, glow, 0.05f, 1.4f));
    }

    private OmniLight3D Omni(Vector3 position, Color color, float energy, float range, bool shadows)
    {
        var light = new OmniLight3D
        {
            LightColor = color,
            LightEnergy = energy,
            OmniRange = range,
            OmniAttenuation = 1.4f,
            ShadowEnabled = shadows,
            ShadowBlur = 1.5f,
            LightVolumetricFogEnergy = 0.9f,
            LightSize = 0.05f,
        };
        AddChild(light);
        light.GlobalPosition = position;
        return light;
    }

    /// <summary>Gives one mesh its own emissive copy of a material, so it can flicker alone.</summary>
    private StandardMaterial3D? GlowMaterial(string meshName, string materialName, float energy)
    {
        if (_hall.FindChild(meshName, true, false) is not MeshInstance3D mi)
        {
            return null;
        }

        for (var s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
        {
            if (mi.Mesh.SurfaceGetMaterial(s) is StandardMaterial3D m && m.ResourceName == materialName)
            {
                var copy = (StandardMaterial3D)m.Duplicate();
                copy.EmissionEnabled = true;
                copy.Emission = materialName == "M_MilkGlass" ? new Color(1.0f, 0.72f, 0.45f) : copy.Emission;
                copy.EmissionEnergyMultiplier = energy;
                mi.SetSurfaceOverrideMaterial(s, copy);
                return copy;
            }
        }

        return null;
    }

    private void SetUpCamera()
    {
        _camera = GetNode<Camera3D>("Camera");
        _cameraHome = Anchor("CameraAnchor")?.GlobalPosition ?? new Vector3(-0.35f, 1.62f, 5.9f);
        _cameraTarget = Anchor("CameraTarget")?.GlobalPosition ?? new Vector3(0.55f, 2.75f, -2.6f);
        _camera.GlobalPosition = _cameraHome + new Vector3(0, 0.05f, 0.6f);
        _camera.LookAt(_cameraTarget, Vector3.Up);
    }

    private void UpdateCamera(float t, double delta)
    {
        if (!CameraDrift)
        {
            _camera.GlobalPosition = _cameraHome;
            _camera.LookAt(_cameraTarget, Vector3.Up);
            return;
        }

        // Ease in from a little way back, then breathe: slow, small, never repeating exactly.
        var intro = 1f - Mathf.Pow(1f - Mathf.Clamp(t / 7f, 0f, 1f), 3f);
        var back = new Vector3(0, 0.05f, 0.6f) * (1f - intro);
        var drift = new Vector3(
            0.07f * Mathf.Sin(t * 0.071f) + 0.03f * Mathf.Sin(t * 0.13f + 1.1f),
            0.025f * Mathf.Sin(t * 0.093f + 2.0f),
            0.05f * Mathf.Sin(t * 0.057f + 0.4f));
        var look = new Vector3(
            0.12f * Mathf.Sin(t * 0.043f + 0.7f) + _parallax.X * 0.35f,
            0.06f * Mathf.Sin(t * 0.061f) - _parallax.Y * 0.2f,
            0);
        var w = 1f - Mathf.Exp(-(float)delta * 2.5f);
        var pos = _camera.GlobalPosition.Lerp(_cameraHome + back + drift, w);
        _camera.GlobalPosition = pos;
        _camera.LookAt(_cameraTarget + look, Vector3.Up);
    }

    private void UpdateClockHands()
    {
        if (_hourHand is null || _minuteHand is null)
        {
            return;
        }

        var now = DateTime.Now;
        var minutes = now.Minute + now.Second / 60f;
        var hours = now.Hour % 12 + minutes / 60f;
        _minuteHand.Rotation = new Vector3(Mathf.Tau * minutes / 60f, 0, 0);
        _hourHand.Rotation = new Vector3(Mathf.Tau * hours / 12f, 0, 0);
    }

    private void UpdateLightning(double delta)
    {
        _nextLightning -= delta;
        if (_nextLightning <= 0)
        {
            _lightningAge = 0;
            _nextLightning = _rng.RandfRange(14f, 32f);
            _ambience.Thunder(_rng.RandfRange(1.2f, 3.5f));
        }

        var flash = 0f;
        if (_lightningAge >= 0)
        {
            _lightningAge += delta;
            var a = (float)_lightningAge;
            // A double flicker, then a long fade.
            flash = a < 0.06f ? a / 0.06f
                : a < 0.14f ? Mathf.Lerp(1f, 0.15f, (a - 0.06f) / 0.08f)
                : a < 0.2f ? Mathf.Lerp(0.15f, 0.8f, (a - 0.14f) / 0.06f)
                : Mathf.Max(0f, 0.8f * (1f - (a - 0.2f) / 0.9f));
            if (a > 1.2f)
            {
                _lightningAge = -1;
            }
        }

        _moon.LightEnergy = _moonEnergy * (1f + flash * 2.2f);
        _window?.SetShaderParameter("flash", flash);
    }

    private void SetUpDust()
    {
        var process = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(4.2f, 3.4f, 6.5f),
            Gravity = new Vector3(0, -0.004f, 0),
            Direction = new Vector3(0.3f, 0.1f, 0.2f),
            Spread = 180f,
            InitialVelocityMin = 0.005f,
            InitialVelocityMax = 0.03f,
            TurbulenceEnabled = true,
            TurbulenceNoiseStrength = 0.6f,
            TurbulenceNoiseScale = 6f,
            TurbulenceNoiseSpeed = new Vector3(0.02f, 0.01f, 0.02f),
            TurbulenceInfluenceMin = 0.01f,
            TurbulenceInfluenceMax = 0.04f,
            ScaleMin = 0.6f,
            ScaleMax = 1.4f,
        };
        var fade = new Gradient();
        fade.SetColor(0, new Color(1, 1, 1, 0));
        fade.SetColor(1, new Color(1, 1, 1, 0));
        fade.AddPoint(0.15f, Colors.White);
        fade.AddPoint(0.85f, Colors.White);
        process.ColorRamp = new GradientTexture1D { Gradient = fade };

        var mote = new StandardMaterial3D
        {
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.95f, 0.9f, 0.8f, 0.55f),
            VertexColorUseAsAlbedo = true,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.PerVertex,
            Roughness = 1f,
            AlbedoTexture = SoftDot(),
        };
        var quad = new QuadMesh { Size = new Vector2(0.02f, 0.02f), Material = mote };
        var dust = new GpuParticles3D
        {
            Name = "Dust",
            Amount = 900,
            Lifetime = 24,
            Preprocess = 24,
            ProcessMaterial = process,
            DrawPass1 = quad,
            VisibilityAabb = new Aabb(new Vector3(-5, -4, -8), new Vector3(10, 8, 16)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(dust);
        dust.GlobalPosition = new Vector3(0.3f, 3.5f, -0.5f);
    }

    private static ImageTexture SoftDot()
    {
        const int n = 32;
        var img = Image.CreateEmpty(n, n, false, Image.Format.Rgba8);
        for (var y = 0; y < n; y++)
        {
            for (var x = 0; x < n; x++)
            {
                var d = new Vector2(x - n / 2f + 0.5f, y - n / 2f + 0.5f).Length() / (n / 2f);
                var a = Mathf.Clamp(1f - d, 0f, 1f);
                img.SetPixel(x, y, new Color(1, 1, 1, a * a));
            }
        }

        return ImageTexture.CreateFromImage(img);
    }

    /// <summary>Drives one light (and optionally its glowing shade) with smooth noise.</summary>
    private sealed class Flicker
    {
        private readonly Light3D _light;
        private readonly StandardMaterial3D? _glow;
        private readonly float _baseEnergy;
        private readonly float _baseGlow;
        private readonly float _amount;
        private readonly float _speed;
        private readonly FastNoiseLite _noise;
        private double _sputter;

        public Flicker(Light3D light, StandardMaterial3D? glow, float amount, float speed)
        {
            _light = light;
            _glow = glow;
            _baseEnergy = light.LightEnergy;
            _baseGlow = glow?.EmissionEnergyMultiplier ?? 0f;
            _amount = amount;
            _speed = speed;
            _noise = new FastNoiseLite
            {
                Seed = (int)(GD.Randi() % 100000),
                Frequency = 1f,
                FractalOctaves = 3,
            };
        }

        /// <summary>A failing bulb: mostly dark, with the occasional sputter.</summary>
        public bool Dying { get; init; }

        public void Update(float t, double delta, RandomNumberGenerator rng)
        {
            float k;
            if (Dying)
            {
                _sputter -= delta;
                if (_sputter < -rng.RandfRange(6f, 16f))
                {
                    _sputter = rng.RandfRange(0.2f, 0.7f);
                }

                k = _sputter > 0 ? (rng.Randf() < 0.55f ? rng.RandfRange(0.4f, 1f) : 0.05f) : 0.04f;
            }
            else
            {
                var n = _noise.GetNoise1D(t * _speed);
                k = 1f + _amount * n * 2f;
            }

            _light.LightEnergy = _baseEnergy * k;
            if (_glow is not null)
            {
                _glow.EmissionEnergyMultiplier = _baseGlow * k;
            }
        }
    }
}
