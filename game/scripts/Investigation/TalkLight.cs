using System;
using System.Collections.Generic;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// A soft light on the face of whoever the investigator is talking to, for places lit from behind. It casts no shadow
/// and reaches that person alone, so the room stays as it is, and it is on only during the talk. How much of it a
/// place needs is the <c>talk_fill</c> of the person's marker, 0 (none, the default) to 1.
/// </summary>
public partial class TalkLight : OmniLight3D
{
    // Not one of the exterior's layers: the exterior takes those out of the cull mask of every light indoors.
    private const uint PersonLayer = 1u << 5;
    private const float FullEnergy = 3.2f;
    private const double FadeTime = 0.45;

    private readonly List<VisualInstance3D> _lit = [];
    private Tween? _fade;

    public TalkLight()
    {
        Name = "TalkLight";
        LightColor = new Color(1f, 0.87f, 0.72f);
        LightEnergy = 0f;
        LightSpecular = 0.015f; // a glint in the eye, not a veil of glow over it
        LightSize = 0.25f;
        LightCullMask = PersonLayer;
        OmniRange = 2.4f;
        OmniAttenuation = 0.8f;
        ShadowEnabled = false;
        Visible = false;
    }

    /// <summary>Lights <paramref name="npc"/>'s face from the side of <paramref name="camera"/>, a little above and beside it.</summary>
    public void Shine(CaseNpc npc, Camera3D camera)
    {
        ArgumentNullException.ThrowIfNull(npc);
        ArgumentNullException.ThrowIfNull(camera);
        Darken();
        if (npc.TalkFill <= 0f)
        {
            return;
        }

        foreach (var node in npc.FindChildren("*", nameof(VisualInstance3D), true, false))
        {
            if (node is VisualInstance3D part)
            {
                part.Layers |= PersonLayer;
                _lit.Add(part);
            }
        }

        var face = npc.FacePoint;
        var towards = camera.GlobalPosition - face;
        towards.Y = 0f;
        towards = towards.LengthSquared() > 0.0001f ? towards.Normalized() : Vector3.Back;
        GlobalPosition = face + (towards * 0.95f) + (towards.Cross(Vector3.Up) * 0.45f) + (Vector3.Up * 0.3f);
        Visible = true;
        Fade(FullEnergy * npc.TalkFill);
    }

    /// <summary>The talk is over: the light goes out as softly as it came.</summary>
    public void Leave()
    {
        if (Visible)
        {
            Fade(0f).Finished += Darken;
        }
    }

    private Tween Fade(float energy)
    {
        _fade?.Kill();
        _fade = CreateTween();
        _fade.TweenProperty(this, "light_energy", energy, FadeTime).SetTrans(Tween.TransitionType.Sine);
        return _fade;
    }

    private void Darken()
    {
        _fade?.Kill();
        foreach (var part in _lit)
        {
            if (IsInstanceValid(part))
            {
                part.Layers &= ~PersonLayer;
            }
        }

        _lit.Clear();
        LightEnergy = 0f;
        Visible = false;
    }
}
