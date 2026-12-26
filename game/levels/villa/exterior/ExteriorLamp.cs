using System.Collections.Generic;
using Godot;

namespace Concessionaire.Game.Levels.Villa.Exterior;

/// <summary>
/// A light outside the house: a cast-iron street lamp, a globe on a garden pier, a lantern on
/// a wall bracket, or the spill of a lit window onto the wet ground (no fixture). Builds its own
/// fixture, a light that touches only the exterior layer, and the soft halo the rain makes
/// round it. <see cref="VillaExterior"/> passes every lamp to the rain and the river.
/// </summary>
public partial class ExteriorLamp : Node3D
{
    public enum LampKind
    {
        Post,
        Globe,
        Bracket,
        Spill,
    }

    private static readonly Dictionary<string, Material> Shared = [];

    private bool _lit = true;

    [Export]
    public LampKind Kind { get; set; } = LampKind.Post;

    /// <summary>Height of the lamp's light above this node.</summary>
    [Export]
    public float Height { get; set; } = 4.3f;

    [Export]
    public Color LightColor { get; set; } = new(1f, 0.7f, 0.4f);

    /// <summary>Strength of the light. At 0 it is only a lit lantern, for lamps too far off to light anything one sees.</summary>
    [Export]
    public float Energy { get; set; } = 3f;

    /// <summary>How far the light reaches, in metres.</summary>
    [Export]
    public float Reach { get; set; } = 13f;

    /// <summary>How fast the light dies away: 1 evenly to the end of its reach, more keeps it close to the lamp.</summary>
    [Export(PropertyHint.Range, "0.3,3,0.05")]
    public float Falloff { get; set; } = 1.3f;

    /// <summary>How brightly it lights the rain and shows in the river. A lamp at 0 leaves both alone.</summary>
    [Export]
    public float Glow { get; set; } = 1f;

    /// <summary>Size of the halo; 0 for none.</summary>
    [Export]
    public float Halo { get; set; } = 1.6f;

    /// <summary>Whether what stands outside throws shadows in this light. Costly: leave it off unless it shows.</summary>
    [Export]
    public bool CastsShadow { get; set; }

    /// <summary>Half the opening of a spot, in degrees; 0 shines all round.</summary>
    [Export(PropertyHint.Range, "0,80,1")]
    public float SpotAngle { get; set; }

    /// <summary>What a spot points at, in this node's space.</summary>
    [Export]
    public Vector3 SpotTarget { get; set; } = new(0f, 0f, -5f);

    /// <summary>What a spot throws in place of a plain circle, such as the panes of a lit window.</summary>
    [Export]
    public Texture2D? Projector { get; set; }

    /// <summary>Whether it lights what is below the terrace's edge: for lamps down in the garden and on the quay.</summary>
    [Export]
    public bool LightsBelow { get; set; }

    /// <summary>
    /// Whether it burns. Out, it throws no light and has no halo; its own glass is the scene's to darken, and the rain
    /// and the river follow once <see cref="VillaExterior.PushLights"/> is told.
    /// </summary>
    public bool Lit
    {
        get => _lit;
        set
        {
            _lit = value;
            ShowLit();
        }
    }

    /// <summary>World position of the light.</summary>
    public Vector3 LightPosition => GlobalTransform * new Vector3(0f, Height, 0f);

    public override void _Ready()
    {
        if (Energy > 0f)
        {
            AddLight();
        }

        if (Kind != LampKind.Spill)
        {
            AddChild(ExteriorMesh.Instance("Fixture", BuildFixture(), castShadow: false));
        }

        if (Halo > 0f)
        {
            var halo = new ShaderMaterial { Shader = GD.Load<Shader>("res://levels/villa/exterior/shaders/lamp_halo.gdshader") };
            halo.SetShaderParameter("color", LightColor);
            halo.SetShaderParameter("size", Halo);
            halo.SetShaderParameter("intensity", Kind == LampKind.Globe ? 0.7f : 0.9f);
            var card = ExteriorMesh.Instance("Halo", new QuadMesh { Size = Vector2.One, Material = halo });
            card.Position = new Vector3(0f, Height, 0f);
            card.ExtraCullMargin = Halo * 3f;
            AddChild(card);
        }

        ShowLit();
    }

    private void ShowLit()
    {
        foreach (var name in new[] { "Light", "Halo" })
        {
            if (GetNodeOrNull<Node3D>(name) is { } part)
            {
                part.Visible = _lit;
            }
        }
    }

    private void AddLight()
    {
        Light3D light = SpotAngle > 0f
            ? new SpotLight3D { SpotRange = Reach, SpotAngle = SpotAngle, SpotAttenuation = Falloff, SpotAngleAttenuation = 0.8f }
            : new OmniLight3D { OmniRange = Reach, OmniAttenuation = Falloff };
        light.Name = "Light";
        light.Position = new Vector3(0f, Height - (Kind == LampKind.Spill ? 0f : 0.15f), 0f);
        light.LightColor = LightColor;
        light.LightEnergy = Energy;
        light.LightCullMask = VillaExterior.ExteriorLayer | (LightsBelow ? VillaExterior.BelowLayer : 0) | (Projector is null ? VillaExterior.FrontsLayer : 0);
        light.ShadowEnabled = CastsShadow;
        light.ShadowCasterMask = VillaExterior.ExteriorLayer;
        light.ShadowBlur = 1.5f;
        light.LightVolumetricFogEnergy = 0f;
        light.LightBakeMode = Light3D.BakeMode.Disabled;
        light.LightSpecular = 1f;
        AddChild(light);
        if (Projector is not null && light is SpotLight3D)
        {
            // The renderer projects only through lights with shadows; without casters they cost next to nothing.
            light.LightProjector = Projector;
            light.ShadowEnabled = true;
            light.ShadowCasterMask = CastsShadow ? VillaExterior.ExteriorLayer : 0;
        }

        if (SpotAngle > 0f)
        {
            light.LookAt(GlobalTransform * SpotTarget, Vector3.Up);
        }
    }

    private ArrayMesh BuildFixture()
    {
        var iron = new ExteriorMesh();
        var glass = new ExteriorMesh();
        var white = Colors.White;
        var h = Height;
        switch (Kind)
        {
            case LampKind.Post:
                // Stepped base, fluted shaft, a collar and a six-sided lantern with a crown.
                iron.Tube([new Vector3(0, 0, 0), new Vector3(0, 0.25f, 0), new Vector3(0, 0.55f, 0), new Vector3(0, 0.9f, 0)],
                    [0.2f, 0.18f, 0.12f, 0.085f], 8, white);
                iron.Tube([new Vector3(0, 0.9f, 0), new Vector3(0, h - 0.75f, 0)], [0.065f, 0.05f], 8, white);
                iron.Tube([new Vector3(0, h - 0.8f, 0), new Vector3(0, h - 0.62f, 0), new Vector3(0, h - 0.5f, 0)],
                    [0.08f, 0.12f, 0.15f], 8, white);
                glass.Tube([new Vector3(0, h - 0.5f, 0), new Vector3(0, h + 0.15f, 0)], [0.15f, 0.21f], 6, white);
                iron.Tube([new Vector3(0, h + 0.15f, 0), new Vector3(0, h + 0.22f, 0), new Vector3(0, h + 0.42f, 0), new Vector3(0, h + 0.55f, 0)],
                    [0.25f, 0.24f, 0.1f, 0.02f], 6, white);
                break;
            case LampKind.Globe:
                // A square stone pier is the scene's; this is the iron cup and the globe on it.
                iron.Tube([new Vector3(0, h - 0.45f, 0), new Vector3(0, h - 0.3f, 0), new Vector3(0, h - 0.2f, 0)], [0.05f, 0.1f, 0.13f], 8, white);
                var ring = new List<Vector3>();
                var radii = new List<float>();
                for (var i = 0; i <= 8; i++)
                {
                    var a = Mathf.Pi * i / 8f;
                    ring.Add(new Vector3(0, h - 0.2f + 0.2f - Mathf.Cos(a) * 0.2f, 0));
                    radii.Add(Mathf.Max(0.01f, Mathf.Sin(a) * 0.2f));
                }

                glass.Tube(ring, radii, 12, white);
                break;
            case LampKind.Bracket:
                // A wall arm reaching out (along +Z) to a hanging lantern.
                iron.Tube([new Vector3(0, h + 0.5f, -0.05f), new Vector3(0, h + 0.55f, 0.35f), new Vector3(0, h + 0.45f, 0.6f)],
                    [0.03f, 0.025f, 0.02f], 6, white);
                glass.Tube([new Vector3(0, h - 0.25f, 0.6f), new Vector3(0, h + 0.2f, 0.6f)], [0.11f, 0.15f], 6, white);
                iron.Tube([new Vector3(0, h + 0.2f, 0.6f), new Vector3(0, h + 0.35f, 0.6f), new Vector3(0, h + 0.45f, 0.6f)],
                    [0.18f, 0.08f, 0.02f], 6, white);
                break;
            case LampKind.Spill:
            default:
                break;
        }

        var mesh = iron.Commit(SharedMaterial("iron", () => new StandardMaterial3D
        {
            AlbedoColor = new Color(0.035f, 0.035f, 0.032f),
            Metallic = 0.6f,
            Roughness = 0.28f,
            DisableAmbientLight = true,
        }));
        var lit = LightColor;
        return glass.Commit(SharedMaterial($"glass{lit.ToHtml()}", () => new StandardMaterial3D
        {
            AlbedoColor = lit,
            EmissionEnabled = true,
            Emission = lit,
            EmissionEnergyMultiplier = Kind == LampKind.Globe ? 5f : 7f,
            Roughness = 0.2f,
        }), mesh);
    }

    private static Material SharedMaterial(string key, System.Func<Material> make)
    {
        if (!Shared.TryGetValue(key, out var m))
        {
            m = make();
            Shared[key] = m;
        }

        return m;
    }
}
