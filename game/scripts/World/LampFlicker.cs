using System.Collections.Generic;
using Godot;

namespace Concessionaire.Game.World;

/// <summary>
/// Makes a prop lamp feel alive: drives its light, and the emissive glass of the mesh named
/// <see cref="GlowMesh"/>, with the same smooth-noise flicker as the hall's lamps. Sits in a
/// prop's wrapper scene next to the light (see art/props/*/*.tscn).
/// </summary>
public partial class LampFlicker : Node
{
    private static readonly StringName EnergyParameter = "energy";
    private readonly List<(StandardMaterial3D Material, float Energy)> _glow = [];
    private readonly List<(ShaderMaterial Material, float Energy)> _shaderGlow = [];
    private Light3D? _light;
    private float _baseEnergy;
    private FastNoiseLite _noise = null!;
    private double _time;

    /// <summary>The light to drive.</summary>
    [Export]
    public NodePath Light { get; set; } = new("../Light");

    /// <summary>Name of the mesh whose emissive surfaces glow with the light.</summary>
    [Export]
    public string GlowMesh { get; set; } = "Glow";

    /// <summary>How far the energy swings either way, as a fraction (0 holds it steady).</summary>
    [Export(PropertyHint.Range, "0,1,0.01")]
    public float Amount { get; set; } = 0.05f;

    /// <summary>Speed of the flicker; a candle is about 6, an electric bulb about 1.4.</summary>
    [Export(PropertyHint.Range, "0,10,0.1")]
    public float Speed { get; set; } = 1.4f;

    public override void _Ready()
    {
        _light = GetNodeOrNull<Light3D>(Light);
        _baseEnergy = _light?.LightEnergy ?? 0f;
        _noise = new FastNoiseLite
        {
            Seed = (int)(GD.Randi() % 100000),
            Frequency = 1f,
            FractalOctaves = 3,
        };

        if (GetParent()?.FindChild(GlowMesh, true, false) is not MeshInstance3D mesh || mesh.Mesh is null)
        {
            return;
        }

        // Each lamp gets its own copy of the glowing material, so lamps flicker independently.
        for (var s = 0; s < mesh.Mesh.GetSurfaceCount(); s++)
        {
            var material = mesh.Mesh.SurfaceGetMaterial(s);
            if (material is StandardMaterial3D m && m.EmissionEnabled)
            {
                var copy = (StandardMaterial3D)m.Duplicate();
                mesh.SetSurfaceOverrideMaterial(s, copy);
                _glow.Add((copy, copy.EmissionEnergyMultiplier));
            }
            else if (material is ShaderMaterial shader && shader.GetShaderParameter(EnergyParameter).VariantType == Variant.Type.Float)
            {
                // Lamp glass shaders (art/shaders/lamp_glass.gdshader) glow by an energy parameter.
                var copy = (ShaderMaterial)shader.Duplicate();
                mesh.SetSurfaceOverrideMaterial(s, copy);
                _shaderGlow.Add((copy, (float)copy.GetShaderParameter(EnergyParameter)));
            }
        }
    }

    public override void _Process(double delta)
    {
        _time += delta;
        var k = 1f + Amount * _noise.GetNoise1D((float)_time * Speed) * 2f;
        if (_light is not null)
        {
            _light.LightEnergy = _baseEnergy * k;
        }

        foreach (var (material, energy) in _glow)
        {
            material.EmissionEnergyMultiplier = energy * k;
        }

        foreach (var (material, energy) in _shaderGlow)
        {
            material.SetShaderParameter(EnergyParameter, energy * k);
        }
    }
}
