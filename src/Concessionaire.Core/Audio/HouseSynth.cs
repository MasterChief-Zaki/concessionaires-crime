using System;

namespace Concessionaire.Core.Audio;

/// <summary>
/// Sounds of the villa's working rooms, rendered like <see cref="Synth"/>: seeded float samples in [−1, 1], mono and
/// seamless, so a room can loop them at a point.
/// </summary>
public static class HouseSynth
{
    /// <summary>A lit range: a soft gassy hiss, a low roar in the flue under it, and the odd tick of settling coals.</summary>
    public static float[] StoveHiss(int seed, float seconds)
    {
        var random = new Random(seed);
        var fade = Synth.SampleRate / 2;
        var samples = new float[(int)(Synth.SampleRate * seconds) + fade];
        float low = 0, band = 0, roar = 0;
        for (var i = 0; i < samples.Length; i++)
        {
            var white = (float)(random.NextDouble() * 2 - 1);
            low += 0.35f * (white - low);
            band += 0.06f * (low - band);
            roar += 0.012f * (white - roar);
            var breath = 0.85f + (0.15f * MathF.Sin(i * MathF.Tau * 0.31f / Synth.SampleRate));
            samples[i] = ((low - band) * 0.16f * breath) + (roar * 0.9f);
        }

        for (var at = NextGap(random, 0.5f); at < samples.Length; at += NextGap(random, 0.5f))
        {
            AddTick(samples, at, 1400f + (1800f * (float)random.NextDouble()), 0.05f + (0.12f * (float)random.NextDouble()));
        }

        return Synth.LoopCrossfade(samples, 1, fade);
    }

    /// <summary>Water dripping into water, a drop every second or two, no two at quite the same pitch.</summary>
    public static float[] Drips(int seed, float seconds)
    {
        var random = new Random(seed);
        var samples = new float[(int)(Synth.SampleRate * seconds)];

        // A drop's ring dies in a tenth of a second; none starts too near the seam to finish.
        var last = samples.Length - (Synth.SampleRate / 4);
        for (var at = NextGap(random, 0.4f); at < last; at += Synth.SampleRate + NextGap(random, 0.7f))
        {
            var pitch = 900f + (700f * (float)random.NextDouble());
            var level = 0.35f + (0.4f * (float)random.NextDouble());
            for (var i = 0; i < Synth.SampleRate / 5; i++)
            {
                var t = (float)i / Synth.SampleRate;

                // The closing bubble under a drop rises in pitch as it shrinks.
                var phase = MathF.Tau * pitch * (t + (2.2f * t * t));
                samples[at + i] += MathF.Sin(phase) * MathF.Exp(-t * 42f) * Math.Min(1f, i / 60f) * level;
            }
        }

        return samples;
    }

    private static int NextGap(Random random, float seconds) => (int)(Synth.SampleRate * seconds * (0.4 + (1.6 * random.NextDouble())));

    private static void AddTick(float[] samples, int at, float freq, float amp)
    {
        var length = Math.Min(samples.Length - at, Synth.SampleRate / 40);
        for (var i = 0; i < length; i++)
        {
            var t = (float)i / Synth.SampleRate;
            samples[at + i] += MathF.Sin(MathF.Tau * freq * t) * MathF.Exp(-t * 260f) * amp;
        }
    }
}
