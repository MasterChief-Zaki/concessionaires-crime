using System;
using Godot;

namespace Concessionaire.Game.Levels.Annex;

/// <summary>
/// The annex's daylight: one sun over a clear winter day, eight times as fast as the real one until it stops at one
/// o'clock. The sun's shadow map is too coarse for the small round openings in two of the vaults, so narrow lamps that
/// turn with it draw their light: one for each of two openings, and one with a picture for the many in the dome.
/// </summary>
public partial class AnnexSun : Node3D
{
    /// <summary>What the two lamps light, what stops them, and the same for the dome's lamp (render layers).</summary>
    public const uint EyeSees = 1u << 1;
    public const uint EyeStops = 1u << 2;
    public const uint DiscSees = 1u << 3;
    public const uint DiscStops = 1u << 4;

    private const double Start = 10.83;
    private const double End = 13.0;
    private const double Pace = 8.0;
    private const float Energy = 1.97f;
    private const float EyeRadius = 0.12f;
    private const float EyeDistance = 15f;
    private const float DomeRadius = 1.9f;
    private const float DomeDistance = 20f;

    private static readonly Color Warm = new("ffebcb");
    private static readonly Vector3[] Eyes = [new(5.67f, 3.6f, 5.669f), new(6.13f, 3.6f, 5.669f)];

    /// <summary>The face of the wall they fall on, along z.</summary>
    private const float LitWall = 3.004f;

    private static readonly Vector3 Dome = new(16.6f, 2.6f, -1.2f);

    private readonly SpotLight3D[] _eyes = new SpotLight3D[2];
    private DirectionalLight3D _sun = null!;
    private SpotLight3D _discs = null!;

    /// <summary>The time of day, in hours.</summary>
    public double Hour { get; set; } = Start;

    /// <summary>The clock waits, and the sun stands where it is.</summary>
    public bool Held { get; set; }

    /// <summary>The way to the sun at <paramref name="hour"/>, in midwinter at Cairo's latitude.</summary>
    public static Vector3 Towards(double hour)
    {
        var turn = Mathf.DegToRad((hour - 12) * 15);
        var (declination, latitude) = (Mathf.DegToRad(-23.0), Mathf.DegToRad(30.05));
        var up = (Math.Sin(latitude) * Math.Sin(declination)) + (Math.Cos(latitude) * Math.Cos(declination) * Math.Cos(turn));
        var south = (Math.Cos(turn) * Math.Cos(declination) * Math.Sin(latitude)) - (Math.Sin(declination) * Math.Cos(latitude));
        var west = Math.Cos(declination) * Math.Sin(turn);
        return new Vector3((float)-west, (float)up, (float)south).Normalized();
    }

    public override void _Ready()
    {
        _sun = new DirectionalLight3D
        {
            Name = "Sun",
            LightColor = Warm,
            LightEnergy = Energy,
            ShadowEnabled = true,
            ShadowBias = 0.04f,
            ShadowNormalBias = 1.2f,
            DirectionalShadowMaxDistance = 42f,
            DirectionalShadowBlendSplits = true,
        };
        AddChild(_sun);
        for (var i = 0; i < _eyes.Length; i++)
        {
            _eyes[i] = Beam($"Eye{i}", EyeDistance, EyeRadius, EyeSees, EyeStops);

            // These beams are so narrow that the usual offset would look the shadow up beside their own part of the map.
            _eyes[i].ShadowNormalBias = 0f;
        }

        _discs = Beam("Discs", DomeDistance, DomeRadius, DiscSees, DiscStops);
        _discs.LightProjector = GD.Load<Texture2D>("res://art/annex/annex_discs.png");
        Turn();
    }

    public override void _Process(double delta)
    {
        if (!Held)
        {
            Hour = Math.Min(End, Hour + (delta * Pace / 3600));
        }

        Turn();
    }

    /// <summary>The middle of the light that falls through one of the two openings (0 or 1) on the wall across, at this hour.</summary>
    public Vector3 LightOnWall(int opening)
    {
        var sun = Towards(Hour);
        return Eyes[opening] - (sun * ((Eyes[opening].Z - LitWall) / sun.Z));
    }

    private SpotLight3D Beam(string name, float distance, float radius, uint sees, uint stops)
    {
        var lamp = new SpotLight3D
        {
            Name = name,
            LightColor = Warm,
            LightEnergy = Energy * 1.15f,
            LightCullMask = sees,
            SpotRange = distance * 2f,
            SpotAttenuation = 0f,
            SpotAngle = Mathf.RadToDeg(Mathf.Atan(radius / distance)),
            SpotAngleAttenuation = 0.05f,
            ShadowEnabled = true,
            ShadowCasterMask = stops,
            ShadowBias = 0.03f,
        };
        AddChild(lamp);
        return lamp;
    }

    private void Turn()
    {
        var sun = Towards(Hour);
        _sun.LookAtFromPosition(sun * 40f, Vector3.Zero);
        for (var i = 0; i < _eyes.Length; i++)
        {
            _eyes[i].LookAtFromPosition(Eyes[i] + (sun * EyeDistance), Eyes[i]);
        }

        _discs.LookAtFromPosition(Dome + (sun * DomeDistance), Dome);
    }
}
