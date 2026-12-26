using System;

namespace Concessionaire.Core.Animation;

/// <summary>
/// How the ghost spectacles hold themselves at one moment. With no face behind them, everything they express is in
/// here: where an unseen head would be, how far each temple is folded, and what the two glints on the lenses do.
/// Every value is an offset from the plain resting pose (all zero), so poses can be added, scaled and blended.
/// </summary>
/// <param name="X">Metres towards its own left.</param>
/// <param name="Y">Metres up.</param>
/// <param name="Z">Metres forward, towards whatever it faces.</param>
/// <param name="Yaw">Degrees the head turns to its own left.</param>
/// <param name="Pitch">Degrees the head tips back; negative looks down.</param>
/// <param name="Roll">Degrees the head leans towards its own right shoulder.</param>
/// <param name="TempleLeft">Degrees the left temple is folded in, 90 for shut; negative splays it.</param>
/// <param name="TempleRight">Degrees the right temple is folded in.</param>
/// <param name="GlanceX">Where the glints sit across the lenses, -1 to 1 towards its own left.</param>
/// <param name="GlanceY">Where the glints sit up the lenses, -1 to 1.</param>
/// <param name="UpperLid">How far the glints are covered from above, 0 to 1.</param>
/// <param name="LowerLid">How far they are covered from below, 0 to 1: a smile.</param>
/// <param name="Widen">How much larger the glints are, 0.2 for a fifth.</param>
/// <param name="Slant">Degrees the glints' inner ends rise beyond their usual slope.</param>
/// <param name="Warmth">Extra lamplight inside the frame, 0 to 1.</param>
/// <param name="Mist">Breath on the lenses, 0 to 1.</param>
public readonly record struct GhostPose(
    float X = 0,
    float Y = 0,
    float Z = 0,
    float Yaw = 0,
    float Pitch = 0,
    float Roll = 0,
    float TempleLeft = 0,
    float TempleRight = 0,
    float GlanceX = 0,
    float GlanceY = 0,
    float UpperLid = 0,
    float LowerLid = 0,
    float Widen = 0,
    float Slant = 0,
    float Warmth = 0,
    float Mist = 0)
{
    /// <summary>Hanging still, open, looking straight ahead.</summary>
    public static readonly GhostPose Rest = default;

    public static GhostPose operator +(GhostPose a, GhostPose b) => new(
        a.X + b.X, a.Y + b.Y, a.Z + b.Z,
        a.Yaw + b.Yaw, a.Pitch + b.Pitch, a.Roll + b.Roll,
        a.TempleLeft + b.TempleLeft, a.TempleRight + b.TempleRight,
        a.GlanceX + b.GlanceX, a.GlanceY + b.GlanceY,
        a.UpperLid + b.UpperLid, a.LowerLid + b.LowerLid, a.Widen + b.Widen, a.Slant + b.Slant,
        a.Warmth + b.Warmth, a.Mist + b.Mist);

    public static GhostPose operator -(GhostPose a, GhostPose b) => a + (b * -1f);

    public static GhostPose operator *(GhostPose p, float k) => new(
        p.X * k, p.Y * k, p.Z * k,
        p.Yaw * k, p.Pitch * k, p.Roll * k,
        p.TempleLeft * k, p.TempleRight * k,
        p.GlanceX * k, p.GlanceY * k,
        p.UpperLid * k, p.LowerLid * k, p.Widen * k, p.Slant * k,
        p.Warmth * k, p.Mist * k);

    /// <summary>The body's movement alone scaled by <paramref name="k"/>; the glints, warmth and breath stay as they are.</summary>
    public GhostPose Calmed(float k) => this with
    {
        X = X * k,
        Y = Y * k,
        Z = Z * k,
        Yaw = Yaw * k,
        Pitch = Pitch * k,
        Roll = Roll * k,
        TempleLeft = TempleLeft * k,
        TempleRight = TempleRight * k,
    };

    /// <summary>The same pose with everything that has a natural limit held inside it.</summary>
    public GhostPose Limited() => this with
    {
        Pitch = Math.Clamp(Pitch, -60f, 60f),
        Roll = Math.Clamp(Roll, -45f, 45f),
        TempleLeft = Math.Clamp(TempleLeft, -12f, 92f),
        TempleRight = Math.Clamp(TempleRight, -12f, 92f),
        GlanceX = Math.Clamp(GlanceX, -1f, 1f),
        GlanceY = Math.Clamp(GlanceY, -1f, 1f),
        UpperLid = Math.Clamp(UpperLid, 0f, 1f),
        LowerLid = Math.Clamp(LowerLid, 0f, 1f),
        Widen = Math.Clamp(Widen, -0.6f, 0.6f),
        Slant = Math.Clamp(Slant, -30f, 30f),
        Warmth = Math.Clamp(Warmth, 0f, 1f),
        Mist = Math.Clamp(Mist, 0f, 1f),
    };
}
