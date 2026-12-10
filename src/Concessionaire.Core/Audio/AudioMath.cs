using System;

namespace Concessionaire.Core.Audio;

/// <summary>
/// The mixing maths, kept free of the engine so it can be tested. Levels are in decibels;
/// gains are linear amplitude factors (1 = unity). Chaining buses multiplies gains, which is
/// the same as adding decibels.
/// </summary>
public static class AudioMath
{
    /// <summary>The level treated as silence (Godot's own floor for <c>linear_to_db</c>-style maths).</summary>
    public const float SilenceDb = -80f;

    /// <summary>
    /// Volume sliders and fades move along a loudness axis of 0 to 1 and map to amplitude by
    /// this power. Perceived loudness roughly doubles for every +10 dB, so loudness ∝ amplitude^0.6
    /// (Stevens); a square law (40·log10 x dB) is the usual close, simple fit. A linear slider
    /// fed straight into <c>linear_to_db</c> puts half the travel inside the top 6 dB.
    /// </summary>
    public const float LoudnessExponent = 2f;

    /// <summary>Linear amplitude to decibels, floored at <see cref="SilenceDb"/>.</summary>
    public static float GainToDb(float gain) =>
        float.IsFinite(gain) && gain > 0f ? Math.Max(20f * MathF.Log10(gain), SilenceDb) : SilenceDb;

    /// <summary>Decibels to linear amplitude; anything at or below <see cref="SilenceDb"/> is exactly 0.</summary>
    public static float DbToGain(float db) =>
        float.IsNaN(db) || db <= SilenceDb ? 0f : MathF.Pow(10f, db / 20f);

    /// <summary>A position on the 0-1 loudness axis to linear amplitude (square law).</summary>
    public static float LoudnessToGain(float loudness) =>
        float.IsFinite(loudness) ? MathF.Pow(Math.Clamp(loudness, 0f, 1f), LoudnessExponent) : 0f;

    /// <summary>
    /// A 0-1 volume slider to a bus level: 1 is 0 dB, 0.5 is about −12 dB (roughly half as loud),
    /// 0.1 is −40 dB, and 0 is true silence at <see cref="SilenceDb"/> (callers also mute the bus).
    /// </summary>
    public static float SliderToDb(float slider) => GainToDb(LoudnessToGain(slider));

    /// <summary>True when a slider value should mute its bus outright.</summary>
    public static bool IsSilent(float slider) => !float.IsFinite(slider) || slider <= 0f;

    /// <summary>The level at the end of a chain of gain stages (player → bus → master): their sum in dB.</summary>
    public static float ChainDb(params float[] stagesDb)
    {
        ArgumentNullException.ThrowIfNull(stagesDb);
        var total = 0f;
        foreach (var db in stagesDb)
        {
            if (float.IsNaN(db) || db <= SilenceDb)
            {
                return SilenceDb;
            }

            total += db;
        }

        return Math.Max(total, SilenceDb);
    }

    /// <summary>
    /// The level of a fade at <paramref name="progress"/> (0 = start, 1 = end). The fade eases
    /// in and out along the loudness axis (smoothstep, then the square law), so it neither
    /// lurches at the start nor drops off a cliff at the end, as a linear-gain ramp does.
    /// </summary>
    public static float FadeDb(float progress, bool fadingIn)
    {
        var p = float.IsFinite(progress) ? Math.Clamp(progress, 0f, 1f) : 1f;
        var eased = p * p * (3f - 2f * p);
        return GainToDb(LoudnessToGain(fadingIn ? eased : 1f - eased));
    }

    /// <summary>
    /// Godot's <c>ATTENUATION_INVERSE_DISTANCE</c> model: −6 dB per doubling of distance,
    /// 0 dB at <paramref name="unitSize"/> metres, never louder than <paramref name="maxDb"/>.
    /// This is the free-field point-source law and the right default for voices and props.
    /// </summary>
    public static float InverseDistanceDb(float distance, float unitSize, float maxDb = 3f)
    {
        if (!(unitSize > 0f))
        {
            throw new ArgumentOutOfRangeException(nameof(unitSize), unitSize, "Unit size must be positive.");
        }

        var d = Math.Max(distance, 0f) / unitSize;
        return Math.Min(GainToDb(1f / (d + 1e-6f)), maxDb);
    }

    /// <summary>
    /// The unit size that makes an inverse-distance source sit at <paramref name="levelDb"/>
    /// when heard from <paramref name="distance"/> metres; lets a source be tuned by intent
    /// ("−12 dB from across the table") rather than by trial.
    /// </summary>
    public static float UnitSizeFor(float distance, float levelDb)
    {
        if (!(distance > 0f))
        {
            throw new ArgumentOutOfRangeException(nameof(distance), distance, "Distance must be positive.");
        }

        return distance * MathF.Pow(10f, levelDb / 20f);
    }

    /// <summary>
    /// One step of an attack/release follower towards <paramref name="targetDb"/>: an
    /// exponential approach with time constant <paramref name="attackSeconds"/> while the level
    /// falls (ducking in) and <paramref name="releaseSeconds"/> while it rises (recovering).
    /// Frame-rate independent.
    /// </summary>
    public static float FollowDb(float currentDb, float targetDb, double deltaSeconds, double attackSeconds, double releaseSeconds)
    {
        var tau = targetDb < currentDb ? attackSeconds : releaseSeconds;
        if (tau <= 0 || deltaSeconds <= 0)
        {
            return tau <= 0 ? targetDb : currentDb;
        }

        var k = (float)Math.Exp(-deltaSeconds / tau);
        return targetDb + (currentDb - targetDb) * k;
    }

    /// <summary>
    /// The ducking applied to music or ambience under speech: <paramref name="depthDb"/>
    /// (negative) scaled by how present the speech is, 0 to 1.
    /// </summary>
    public static float DuckDb(float speechPresence, float depthDb) =>
        float.IsFinite(speechPresence) ? Math.Clamp(speechPresence, 0f, 1f) * Math.Min(depthDb, 0f) : 0f;

    /// <summary>
    /// Slow, smooth drift in [−1, 1] for gently varying a level over time: value noise on a
    /// lattice every <paramref name="periodSeconds"/>, cosine-interpolated so there are no
    /// corners. The same seed and time always give the same value.
    /// </summary>
    public static float Drift(double seconds, double periodSeconds, int seed)
    {
        if (!(periodSeconds > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(periodSeconds), periodSeconds, "Period must be positive.");
        }

        var x = seconds / periodSeconds;
        var i = (long)Math.Floor(x);
        var f = (float)(x - i);
        var t = (1f - MathF.Cos(f * MathF.PI)) * 0.5f;
        var a = Lattice(i, seed);
        var b = Lattice(i + 1, seed);
        return a + (b - a) * t;
    }

    private static float Lattice(long i, int seed)
    {
        unchecked
        {
            var h = (ulong)i * 0x9E3779B97F4A7C15UL ^ (ulong)(uint)seed * 0xC2B2AE3D27D4EB4FUL;
            h ^= h >> 31;
            h *= 0xBF58476D1CE4E5B9UL;
            h ^= h >> 29;
            return (h >> 40) / (float)(1UL << 24) * 2f - 1f;
        }
    }
}
