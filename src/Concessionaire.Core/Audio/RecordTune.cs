using System;

namespace Concessionaire.Core.Audio;

/// <summary>
/// The tune on The Slow Record's disc: ten notes made for this game, sung by a small horn over the hiss of the groove,
/// and the last of them held. It is rendered as recorded; the game plays the very same samples slower, so what the
/// player hears is not a second recording but the same waves, further apart.
/// </summary>
public static class RecordTune
{
    /// <summary>How long it lasts at the speed it was recorded at.</summary>
    public const int Seconds = 3;

    /// <summary>The held note, the D above middle C: the one whose waves the strip shows.</summary>
    public const double HeldHertz = 293.665;

    /// <summary>When the held note begins, in seconds.</summary>
    public const double HeldFrom = 12 * Eighth;

    private const double Eighth = Seconds / 16.0;
    private const float RmsDb = -20f;

    /// <summary>Semitones above the held note, and how many eighths each note lasts.</summary>
    private static readonly (int Semitones, int Eighths)[] Notes = [(0, 2), (4, 1), (5, 1), (7, 3), (8, 1), (7, 1), (5, 1), (4, 1), (1, 1), (0, 4)];

    /// <summary>Mono samples at <see cref="Synth.SampleRate"/>, at −20 dBFS on average.</summary>
    public static float[] Render()
    {
        var samples = new float[Synth.SampleRate * Seconds];
        var at = 0.0;
        foreach (var (semitones, eighths) in Notes)
        {
            Add(samples, at, eighths * Eighth, HeldHertz * Math.Pow(2, semitones / 12.0));
            at += eighths * Eighth;
        }

        Groove(samples);
        Level(samples);
        return samples;
    }

    /// <summary>One plucked and sung note. Only whole harmonics, so that every wave is like the last.</summary>
    private static void Add(float[] samples, double from, double seconds, double hertz)
    {
        var start = (int)(from * Synth.SampleRate);
        var length = Math.Min((int)(seconds * Synth.SampleRate), samples.Length - start);
        for (var i = 0; i < length; i++)
        {
            var s = (double)i / Synth.SampleRate;
            var tone = 0.0;
            for (var n = 1; n <= 7; n++)
            {
                // The high ones die first, as on a string.
                tone += Math.Sin(Math.Tau * n * hertz * s) * Math.Pow(n, -1.25) * Math.Exp(-s * (0.7 + 0.8 * n)) * (n % 2 == 0 ? 0.7 : 1);
            }

            var edge = Math.Min(Math.Min(s / 0.012, (seconds - s) / 0.03), 1);
            samples[start + i] += (float)(tone * edge);
        }
    }

    /// <summary>The needle in the groove: a thin hiss and a few ticks.</summary>
    private static void Groove(float[] samples)
    {
        var random = new Random(78);
        var last = 0f;
        for (var i = 0; i < samples.Length; i++)
        {
            var noise = (float)(random.NextDouble() * 2 - 1);
            samples[i] += (noise - last) * 0.006f;
            last = noise;
        }

        for (var tick = 0; tick < 14; tick++)
        {
            var start = random.Next(samples.Length - 200);
            var loud = 0.03f + 0.07f * (float)random.NextDouble();
            for (var i = 0; i < 120; i++)
            {
                samples[start + i] += loud * MathF.Exp(-i / 14f) * MathF.Sin(i * 0.42f);
            }
        }
    }

    private static void Level(float[] samples)
    {
        var sum = 0.0;
        foreach (var sample in samples)
        {
            sum += sample * sample;
        }

        var gain = (float)(Math.Pow(10, RmsDb / 20) / Math.Sqrt(sum / samples.Length));
        var edge = Synth.SampleRate / 100;
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = Math.Clamp(samples[i] * gain * Math.Min(Math.Min(i, samples.Length - 1 - i) / (float)edge, 1f), -0.98f, 0.98f);
        }
    }
}
