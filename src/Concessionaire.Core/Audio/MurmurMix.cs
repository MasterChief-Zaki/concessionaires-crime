using System;

namespace Concessionaire.Core.Audio;

/// <summary>
/// How a table's murmur sounds from where the player stands. Outside its hearing ring it is a
/// dull far-off burble; stepping into the ring opens it up, as if leaning in, and it is fullest
/// near the table. While a subtitled line is up, the tables she is not listening to step back
/// so the one she is reads clearly; a table that has told her everything only murmurs faintly.
/// </summary>
public static class MurmurMix
{
    /// <summary>Low-pass cutoff far from the table, where only the burble carries.</summary>
    public const float FarCutoffHz = 650f;

    /// <summary>Low-pass cutoff at the table, open enough to hear the voices' shape.</summary>
    public const float NearCutoffHz = 6000f;

    /// <summary>How far the other tables step back under a subtitled line.</summary>
    public const float OthersDuckDb = -8f;

    /// <summary>How quiet a table is once it has nothing more to tell her.</summary>
    public const float ToldDb = -12f;

    /// <summary>
    /// The low-pass cutoff at <paramref name="distance"/> from a table whose ring is
    /// <paramref name="radius"/>: closed until she reaches about twice the ring, fully open at its inner half.
    /// </summary>
    public static float CutoffHz(float distance, float radius)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(radius);
        var t = 1f - SmoothStep(radius * 0.5f, radius * 2f, Math.Max(distance, 0f));

        // Move on a log scale so the opening sounds even.
        return FarCutoffHz * MathF.Pow(NearCutoffHz / FarCutoffHz, t);
    }

    /// <summary>The table's level offset, in dB, on top of its distance roll-off.</summary>
    /// <param name="focused">Whether she is listening to this table.</param>
    /// <param name="told">Whether the table has told her all its beats.</param>
    /// <param name="speech">How present a subtitled line is now, 0 to 1.</param>
    public static float LevelDb(bool focused, bool told, float speech)
    {
        var db = told ? ToldDb : 0f;
        if (!focused)
        {
            db += OthersDuckDb * Math.Clamp(speech, 0f, 1f);
        }

        return db;
    }

    private static float SmoothStep(float from, float to, float x)
    {
        var t = Math.Clamp((x - from) / (to - from), 0f, 1f);
        return t * t * (3 - (2 * t));
    }
}
