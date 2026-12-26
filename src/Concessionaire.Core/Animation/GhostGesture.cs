using System;

namespace Concessionaire.Core.Animation;

/// <summary>Something the ghost spectacles do once, over whatever mood they are in.</summary>
public enum GhostGesture
{
    /// <summary>Yes: two dips, the second smaller.</summary>
    Nod,

    /// <summary>No: three turns, dying away.</summary>
    Shake,

    /// <summary>A short lean to one side and back: a question.</summary>
    Tilt,

    /// <summary>A silent laugh: three bounces with the glints in crescents.</summary>
    Bob,

    /// <summary>A start: thrown back, temples splayed, glints wide, then gathering itself.</summary>
    Recoil,

    /// <summary>One slow, deliberate blink.</summary>
    Blink,
}

/// <summary>
/// The shape of each <see cref="GhostGesture"/> over time, as an offset on the pose beneath. Every gesture begins and
/// ends at rest and stays inside <see cref="Seconds"/>.
/// </summary>
public static class GhostGestures
{
    /// <summary>How long a gesture lasts.</summary>
    public static double Seconds(GhostGesture gesture) => gesture switch
    {
        GhostGesture.Nod => 1.05,
        GhostGesture.Shake => 1.25,
        GhostGesture.Tilt => 1.5,
        GhostGesture.Bob => 1.35,
        GhostGesture.Recoil => 1.9,
        GhostGesture.Blink => 0.5,
        _ => 0,
    };

    /// <summary>The gesture's offset <paramref name="t"/> seconds in; rest before it begins and after it ends.</summary>
    public static GhostPose At(GhostGesture gesture, double t)
    {
        var seconds = Seconds(gesture);
        if (!(t > 0) || t >= seconds)
        {
            return GhostPose.Rest;
        }

        var u = t / seconds;
        switch (gesture)
        {
            case GhostGesture.Nod:
                // Down first, twice, the second dip two thirds of the first; the temples follow a moment late.
                var dip = (float)(Math.Sin(Math.Tau * 2 * u) >= 0 ? Math.Sin(Math.Tau * 2 * u) : 0.35 * Math.Sin(Math.Tau * 2 * u));
                var size = (float)(u < 0.5 ? 1.0 : 0.62);
                return new GhostPose(Y: -0.007f * dip * size, Pitch: -15f * dip * size, UpperLid: 0.32f * Math.Max(0f, dip) * size, GlanceY: -0.15f * dip * size);
            case GhostGesture.Shake:
                var swing = (float)(Math.Sin(Math.Tau * 3 * u) * Fall(u, 1.4) * Math.Min(1, u * 12));
                return new GhostPose(X: 0.006f * swing, Yaw: 17f * swing, Roll: -2.5f * swing, GlanceX: -0.35f * swing, UpperLid: 0.18f * (float)Bump(u, 0.12, 0.8));
            case GhostGesture.Tilt:
                var lean = (float)Bump(u, 0.24, 0.62);
                return new GhostPose(X: -0.008f * lean, Z: 0.012f * lean, Yaw: 5f * lean, Pitch: -2f * lean, Roll: 17f * lean, Widen: 0.12f * lean, TempleRight: 6f * lean);
            case GhostGesture.Bob:
                var hop = (float)(Math.Abs(Math.Sin(Math.PI * 3 * u)) * Fall(u, 0.9));
                var smile = (float)Bump(u, 0.14, 0.78);
                return new GhostPose(
                    Y: 0.013f * hop, Pitch: 5f * hop, Roll: 3.5f * (float)(Math.Sin(Math.PI * 3 * u) * Fall(u, 0.9)),
                    TempleLeft: 7f * hop, TempleRight: 7f * hop, LowerLid: 0.5f * smile, Widen: 0.08f * smile, Slant: -6f * smile, Warmth: 0.45f * smile);
            case GhostGesture.Recoil:
                // Thrown back in a tenth of a second, held a moment, then a wary return with a tremble in it.
                var thrown = (float)Bump(u, 0.075, 0.34);
                var tremble = (float)(Math.Sin(Math.Tau * 9.5 * t) * Bump(u, 0.1, 0.12) * 0.8);
                return new GhostPose(
                    X: 0.0012f * tremble, Y: 0.020f * thrown, Z: -0.085f * thrown, Pitch: 13f * thrown, Roll: (-5f * thrown) + (1.2f * tremble),
                    TempleLeft: -20f * thrown, TempleRight: -20f * thrown, Widen: 0.42f * thrown, Slant: 9f * thrown, GlanceY: 0.1f * thrown,
                    Warmth: 0.5f * thrown, Mist: 0.35f * (float)Bump(u, 0.3, 0.45));
            case GhostGesture.Blink:
                return new GhostPose(UpperLid: 0.86f * (float)Bump(u, 0.3, 0.46), LowerLid: 0.14f * (float)Bump(u, 0.3, 0.46));
            default:
                return GhostPose.Rest;
        }
    }

    /// <summary>Rises to 1 by <paramref name="up"/>, holds until <paramref name="down"/>, and is back at 0 by 1.</summary>
    private static double Bump(double u, double up, double down) =>
        u < up ? Smooth(u / up) : u <= down ? 1 : 1 - Smooth((u - down) / (1 - down));

    /// <summary>Dies away from 1 to 0 over the gesture; a larger power dies sooner.</summary>
    private static double Fall(double u, double power) => Math.Pow(1 - u, power);

    private static double Smooth(double x)
    {
        x = Math.Clamp(x, 0, 1);
        return x * x * (3 - (2 * x));
    }
}
