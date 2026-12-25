using System;

namespace Concessionaire.Core.Animation;

/// <summary>How the ghost spectacles hold themselves until told otherwise.</summary>
public enum GhostMood
{
    /// <summary>Hanging in the air, a little tilted, temples half open and trailing.</summary>
    Idle,

    /// <summary>Upright and leaning in, temples open, glints wide.</summary>
    Attentive,

    /// <summary>Head on one side, one lens nearer.</summary>
    Curious,

    /// <summary>Tipped back and rocking slightly, the glints pushed up into crescents.</summary>
    Amused,

    /// <summary>Looking up and away at nothing, slowly circling.</summary>
    Thinking,

    /// <summary>Slid down an unseen nose, looking over the top of its own rims.</summary>
    Peering,
}

/// <summary>The held pose of each <see cref="GhostMood"/>, and how it stirs while it is held.</summary>
public static class GhostMoods
{
    /// <summary>The pose a mood settles into.</summary>
    public static GhostPose Held(GhostMood mood) => mood switch
    {
        GhostMood.Attentive => new GhostPose(Y: 0.006f, Z: 0.022f, Pitch: -2f, TempleLeft: 1f, TempleRight: 1f, Widen: 0.14f, Slant: -3f),
        GhostMood.Curious => new GhostPose(
            X: -0.008f, Z: 0.018f, Yaw: 7f, Pitch: -4f, Roll: 15f, TempleLeft: 3f, TempleRight: 13f, GlanceY: 0.12f, Widen: 0.08f),
        GhostMood.Amused => new GhostPose(
            Y: 0.004f, Pitch: 5f, Roll: -5f, TempleLeft: 8f, TempleRight: 8f, LowerLid: 0.52f, Widen: 0.1f, Slant: -8f, Warmth: 0.25f),
        GhostMood.Thinking => new GhostPose(
            Y: 0.004f, Z: -0.012f, Yaw: 16f, Pitch: 11f, Roll: 4f, TempleLeft: 16f, TempleRight: 11f, GlanceX: 0.55f, GlanceY: 0.55f,
            UpperLid: 0.24f, Slant: 5f),
        GhostMood.Peering => new GhostPose(
            Y: -0.016f, Z: 0.026f, Pitch: -21f, TempleLeft: 4f, TempleRight: 4f, GlanceY: 0.95f, UpperLid: 0.3f, Widen: -0.05f, Slant: -14f),
        _ => new GhostPose(Roll: 3.5f, TempleLeft: 10f, TempleRight: 2f),
    };

    /// <summary>How the mood moves while it is held: <paramref name="t"/> is seconds since it began. Starts from rest.</summary>
    public static GhostPose Stir(GhostMood mood, double t)
    {
        var ease = (float)Math.Clamp(t / 0.8, 0, 1);
        switch (mood)
        {
            case GhostMood.Amused:
                // A quiet chuckle: a few quick bobs, then a pause.
                var bout = t % 3.4;
                var shake = bout < 1.3 ? (float)(Math.Pow(Math.Sin(Math.PI * bout / 1.3), 0.7) * Math.Sin(Math.Tau * 3.1 * bout)) : 0f;
                return new GhostPose(Y: 0.0035f * shake, Pitch: 1.4f * shake, LowerLid: 0.05f * shake) * ease;
            case GhostMood.Thinking:
                var turn = Math.Tau * t / 5.2;
                return new GhostPose(
                    X: 0.006f * (float)Math.Sin(turn),
                    Y: 0.004f * (float)Math.Cos(turn),
                    Yaw: 4f * (float)Math.Sin(turn),
                    GlanceX: 0.25f * (float)Math.Sin(turn * 1.5),
                    GlanceY: 0.1f * (float)Math.Cos(turn * 1.5)) * ease;
            case GhostMood.Curious:
                return new GhostPose(Roll: 2.2f * (float)Math.Sin(Math.Tau * t / 4.1), Z: 0.004f * (float)Math.Sin(Math.Tau * t / 2.9)) * ease;
            case GhostMood.Peering:
                return new GhostPose(Yaw: 2.5f * (float)Math.Sin(Math.Tau * t / 6.3), Y: 0.0015f * (float)Math.Sin(Math.Tau * t / 3.7)) * ease;
            default:
                return GhostPose.Rest;
        }
    }

    /// <summary>
    /// The hover under every mood: slow waves whose periods never line up, so it does not visibly repeat.
    /// <paramref name="phase"/> sets where in them it starts.
    /// </summary>
    public static GhostPose Hover(double t, double phase = 0)
    {
        static float Wave(double t, double period, double at) => (float)Math.Sin(Math.Tau * ((t / period) + at));
        return new GhostPose(
            X: (0.0034f * Wave(t, 6.1, phase)) + (0.0012f * Wave(t, 2.7, phase + 0.3)),
            Y: (0.0060f * Wave(t, 4.3, phase + 0.1)) + (0.0018f * Wave(t, 1.9, phase + 0.7)),
            Z: 0.0030f * Wave(t, 7.3, phase + 0.4),
            Yaw: 1.7f * Wave(t, 8.9, phase + 0.2),
            Pitch: (1.3f * Wave(t, 4.3, phase - 0.12)) + (0.4f * Wave(t, 2.3, phase)),
            Roll: 1.5f * Wave(t, 5.7, phase + 0.55),
            TempleLeft: 2.4f * Wave(t, 4.3, phase - 0.08),
            TempleRight: 2.4f * Wave(t, 4.9, phase + 0.2),
            GlanceX: 0.05f * Wave(t, 3.7, phase),
            GlanceY: 0.04f * Wave(t, 5.3, phase));
    }
}
