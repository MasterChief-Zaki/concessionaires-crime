using System;

namespace Concessionaire.Core.Animation;

/// <summary>
/// Whether the ghost spectacles are here and whether they are open, each as one value that runs forwards and back, so
/// a change of mind half way through never jumps. Arriving: the two glints open in the dark, the wire draws itself out
/// from the bridge, the tortoiseshell fills in behind it and the temples unfold. Vanishing is the same, backwards: the
/// glints are the last to go. Folding shuts the temples and the glints and leaves the frame hanging there asleep.
/// </summary>
public sealed class GhostPresence(bool present = true)
{
    public const double AppearSeconds = 1.9;
    public const double VanishSeconds = 1.5;
    public const double FoldSeconds = 1.2;
    public const double UnfoldSeconds = 1.0;

    /// <summary>How far each temple turns to lie shut; they differ so one lies over the other.</summary>
    public const float FoldedLeft = 90f;
    public const float FoldedRight = 85.5f;

    private double _here = present ? 1 : 0;
    private double _shut;

    /// <summary>On its way to being here, or here.</summary>
    public bool Wanted { get; private set; } = present;

    /// <summary>On its way to being folded, or folded.</summary>
    public bool Folded { get; private set; }

    /// <summary>Wholly here.</summary>
    public bool Arrived => _here >= 1;

    /// <summary>Wholly gone: nothing need be drawn.</summary>
    public bool Gone => _here <= 0;

    /// <summary>Folding or unfolding has finished.</summary>
    public bool Settled => _shut is <= 0 or >= 1;

    /// <summary>How much of the frame is here, 0 to 1, for the shaders.</summary>
    public float Body => (float)Ramp(_here, 0.16, 0.82);

    /// <summary>How bright the glints are, 0 to 1: first to come and last to go.</summary>
    public float Glints => (float)Ramp(_here, 0.0, 0.14);

    /// <summary>What arriving, leaving and folding do to the pose.</summary>
    public GhostPose Pose
    {
        get
        {
            if (Arrived && _shut <= 0)
            {
                return GhostPose.Rest;
            }

            var lids = 1 - Ramp(_here, 0.03, 0.3);
            var away = 1 - Ramp(_here, 0.48, 1.0);
            var closed = Smooth(away);
            // A breath leaves it as it gathers.
            var breath = Math.Sin(Math.PI * Ramp(_here, 0.2, 1.0));
            var asleep = Smooth(Ramp(_shut, 0.35, 0.95));
            // However they come to shut, the temples go one after the other: together, they would pass through each other.
            var shut = Math.Max(_shut, away);
            return new GhostPose(
                Y: (float)((-0.014 * closed) - (0.010 * asleep)),
                Pitch: (float)((-8 * closed) - (9 * asleep)),
                UpperLid: (float)Math.Max(lids, asleep),
                TempleLeft: (float)(FoldedLeft * Smooth(Ramp(shut, 0.0, 0.7))),
                TempleRight: (float)(FoldedRight * Smooth(Ramp(shut, 0.22, 1.0))),
                Warmth: (float)(0.7 * breath),
                Mist: (float)(0.75 * breath));
        }
    }

    public void Appear() => Wanted = true;

    public void Vanish() => Wanted = false;

    public void Fold() => Folded = true;

    public void Unfold() => Folded = false;

    /// <summary>Here, or gone, at once.</summary>
    public void Snap(bool present)
    {
        Wanted = present;
        _here = present ? 1 : 0;
    }

    public void Advance(double dt)
    {
        _here = Math.Clamp(_here + (Wanted ? dt / AppearSeconds : -dt / VanishSeconds), 0, 1);
        _shut = Math.Clamp(_shut + (Folded ? dt / FoldSeconds : -dt / UnfoldSeconds), 0, 1);
    }

    private static double Ramp(double x, double from, double to) => Math.Clamp((x - from) / (to - from), 0, 1);

    private static double Smooth(double x) => x * x * (3 - (2 * x));
}
