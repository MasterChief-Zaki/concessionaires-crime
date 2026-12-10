using System;

namespace Concessionaire.Core.Audio;

/// <summary>
/// Procedural sounds, rendered as float samples in [−1, 1]. Everything is seeded, so a given
/// call always gives the same sound; vary the seed to get variants. Stereo output is
/// interleaved left/right.
/// </summary>
public static class Synth
{
    public const int SampleRate = 44100;

    /// <summary>
    /// A dry brush dragged over a painted board: band-limited noise whose centre sweeps down
    /// as the stroke slows. <paramref name="brightness"/> scales the sweep (about 0.85-1.15).
    /// </summary>
    public static float[] Swish(int seed, float brightness = 1f, float seconds = 0.1f)
    {
        var random = new Random(seed);
        var length = (int)(SampleRate * seconds);
        var samples = new float[length];
        float low = 0, band = 0;
        for (var i = 0; i < length; i++)
        {
            var t = (float)i / length * 0.625f;
            var noise = (float)(random.NextDouble() * 2 - 1);
            var centre = Lerp(3200f, 1400f, t) * brightness;
            var f = 2f * MathF.Sin(MathF.PI * centre / SampleRate);
            low += f * band;
            var high = noise - low - 0.9f * band;
            band += f * high;
            // Clamped at zero: sin(π) is a hair below zero in floats, and a fractional power of that is NaN.
            var envelope = MathF.Pow(Math.Max(MathF.Sin(MathF.PI * Math.Min(t * 1.6f, 1f)), 0f), 1.5f) * (1f - t * 0.4f);
            samples[i] = band * envelope * 0.7f;
        }

        return samples;
    }

    /// <summary>
    /// A rubber stamp on a desk: a low thump falling in pitch, with a papery click on top.
    /// <paramref name="pitch"/> scales the thump (about 0.9-1.1). The phase is integrated
    /// properly so the sweep is clean, and the tail is faded to zero so it never clicks off.
    /// </summary>
    public static float[] Stamp(int seed, float pitch = 1f, float seconds = 0.12f)
    {
        var random = new Random(seed);
        var length = (int)(SampleRate * seconds);
        var samples = new float[length];
        float click = 0;
        double phase = 0;
        for (var i = 0; i < length; i++)
        {
            var s = (float)i / SampleRate;
            phase += Math.Tau * Lerp(120f, 70f, s / seconds) * pitch / SampleRate;
            var thump = (float)Math.Sin(phase) * MathF.Exp(-s * 38f);
            var noise = (float)(random.NextDouble() * 2 - 1);
            click += (noise - click) * 0.45f;
            samples[i] = thump * 0.8f + click * MathF.Exp(-s * 160f) * 0.5f;
        }

        FadeEdges(samples, 1, 0, (int)(SampleRate * 0.01));
        return samples;
    }

    /// <summary>
    /// Rain for a looping bed, stereo. <paramref name="muffled"/> is rain heard from indoors
    /// through walls and shutters (a dark wash with soft patter); otherwise it is rain on the
    /// glass close by (bright, dense droplets). The loop is seamless.
    /// </summary>
    public static float[] Rain(int seed, float seconds, bool muffled)
    {
        var random = new Random(seed);
        var frames = (int)(SampleRate * seconds);
        var fade = SampleRate / 2;
        var total = frames + fade;
        var output = new float[total * 2];
        for (var channel = 0; channel < 2; channel++)
        {
            var wash = new float[total];
            var pink = new PinkNoise(random);
            float lp1 = 0, lp2 = 0, hp = 0;
            var washCut = OnePole(muffled ? 700f : 2600f);
            var lowCut = OnePole(muffled ? 60f : 400f);
            for (var i = 0; i < total; i++)
            {
                var x = pink.Next();
                lp1 += washCut * (x - lp1);
                lp2 += washCut * (lp1 - lp2);
                hp += lowCut * (lp2 - hp);
                wash[i] = lp2 - hp;
            }

            Scale(wash, 0.35f);

            // Droplets: short damped tones at random times, sizes from a power law (many small, few big).
            var rate = muffled ? 35.0 : 140.0;
            var t = 0.0;
            while (true)
            {
                t += -Math.Log(1 - random.NextDouble()) / rate;
                var start = (int)(t * SampleRate);
                if (start >= total)
                {
                    break;
                }

                var size = (float)Math.Pow(random.NextDouble(), 3);
                var freq = muffled ? Lerp(500f, 1400f, (float)random.NextDouble()) : Lerp(1800f, 5200f, (float)random.NextDouble());
                var decay = Lerp(0.003f, 0.012f, size);
                var amp = (muffled ? 0.18f : 0.32f) * (0.15f + size);
                var length = Math.Min((int)(decay * 6 * SampleRate), total - start);
                double phase = 0;
                for (var k = 0; k < length; k++)
                {
                    var s = (float)k / SampleRate;
                    phase += Math.Tau * freq * (1f - 0.25f * s / (decay * 6)) / SampleRate;
                    var attack = Math.Min(k / 24f, 1f);
                    wash[start + k] += amp * attack * MathF.Exp(-s / decay) * (float)Math.Sin(phase);
                }
            }

            if (muffled)
            {
                float lp = 0;
                var cut = OnePole(1600f);
                for (var i = 0; i < total; i++)
                {
                    lp += cut * (wash[i] - lp);
                    wash[i] = lp;
                }
            }

            for (var i = 0; i < total; i++)
            {
                output[i * 2 + channel] = wash[i];
            }
        }

        return LoopCrossfade(output, 2, fade);
    }

    /// <summary>A large quiet room: very low, dark noise with a faint hum of the house, mono, seamless.</summary>
    public static float[] RoomTone(int seed, float seconds)
    {
        var random = new Random(seed);
        var frames = (int)(SampleRate * seconds);
        var fade = SampleRate;
        var total = frames + fade;
        var samples = new float[total];
        float brown = 0, lp = 0;
        var cut = OnePole(220f);
        for (var i = 0; i < total; i++)
        {
            brown = (brown + (float)(random.NextDouble() * 2 - 1) * 0.02f) * 0.998f;
            lp += cut * (brown - lp);
            samples[i] = lp;
        }

        return LoopCrossfade(samples, 1, fade);
    }

    /// <summary>
    /// A silver tray dropped on a wooden floor, mono: a hard broadband hit, the tray ringing on
    /// inharmonic metal partials, and the rim chattering faster and faster as it spins down flat.
    /// <paramref name="size"/> scales the pitch the other way (about 0.9-1.1: a bigger tray rings lower).
    /// Peaks just under full scale and fades to silence.
    /// </summary>
    public static float[] TrayCrash(int seed, float size = 1f, float seconds = 2.4f)
    {
        var random = new Random(seed);
        var length = (int)(SampleRate * seconds);
        var samples = new float[length];

        // The hit: a short noise burst over a low body thump.
        float hitLow = 0;
        var hitLength = SampleRate / 8;
        for (var i = 0; i < hitLength; i++)
        {
            var s = (float)i / SampleRate;
            var noise = (float)(random.NextDouble() * 2 - 1);
            hitLow += (noise - hitLow) * 0.35f;
            var thump = MathF.Sin(MathF.Tau * Lerp(150f, 70f, s * 8f) * s) * MathF.Exp(-s * 30f);
            samples[i] += (noise * 0.6f + hitLow * 0.6f) * MathF.Exp(-s * 55f) + thump * 0.9f;
        }

        // The ring: a few inharmonic partials of a thin metal plate, each slightly detuned per variant.
        float[] partials = [410f, 1050f, 1980f, 3240f, 4710f];
        float[] decays = [1.1f, 0.8f, 0.55f, 0.35f, 0.22f];
        for (var p = 0; p < partials.Length; p++)
        {
            var freq = partials[p] / size * (1f + (float)(random.NextDouble() - 0.5) * 0.06f);
            var amp = 0.32f / (1 + p * 0.6f);
            AddRing(samples, 0, freq, decays[p], amp, random.NextDouble() * Math.Tau);
        }

        // The spin-down: rim taps closing in on each other, each a quieter, brighter little ring.
        var t = 0.32;
        var gap = 0.16;
        while (t < seconds - 0.3 && gap > 0.012)
        {
            var at = (int)(t * SampleRate);
            var level = (float)(0.22 * Math.Pow(gap / 0.16, 0.35));
            AddRing(samples, at, partials[1] / size * (1f + (float)random.NextDouble() * 0.05f), 0.09f, level, 0);
            AddRing(samples, at, partials[3] / size * (1f + (float)random.NextDouble() * 0.05f), 0.05f, level * 0.6f, 0);
            t += gap * (0.9 + random.NextDouble() * 0.2);
            gap *= 0.84;
        }

        Finish(samples, 0.89f, (int)(SampleRate * 0.25));
        return samples;
    }

    /// <summary>
    /// Two glasses breaking on the floor, mono: a bright crack, then shards tinkling down, dense at
    /// first and thinning out. Each shard is a short, high damped tone.
    /// </summary>
    public static float[] GlassShatter(int seed, float seconds = 1.1f)
    {
        var random = new Random(seed);
        var length = (int)(SampleRate * seconds);
        var samples = new float[length];

        float high = 0, previous = 0;
        for (var i = 0; i < SampleRate / 20; i++)
        {
            var s = (float)i / SampleRate;
            var noise = (float)(random.NextDouble() * 2 - 1);
            high = 0.6f * (high + noise - previous);
            previous = noise;
            samples[i] += high * MathF.Exp(-s * 70f) * 0.9f;
        }

        var t = 0.0;
        while (true)
        {
            // Shards fall fast at first, then fewer and fewer.
            t += -Math.Log(1 - random.NextDouble()) / (260.0 * Math.Exp(-t * 4.5) + 6.0);
            if (t > seconds - 0.15)
            {
                break;
            }

            var freq = Lerp(2600f, 8800f, (float)random.NextDouble());
            var decay = Lerp(0.004f, 0.035f, (float)Math.Pow(random.NextDouble(), 2));
            var level = (float)(0.35 * Math.Exp(-t * 2.2) * (0.3 + random.NextDouble() * 0.7));
            AddRing(samples, (int)(t * SampleRate), freq, decay, level, random.NextDouble() * Math.Tau);
        }

        Finish(samples, 0.85f, (int)(SampleRate * 0.12));
        return samples;
    }

    /// <summary>
    /// Makes a buffer loop without a click: the extra <paramref name="crossfadeFrames"/> at the
    /// end are blended into the start with an equal-power curve, then dropped. The result is
    /// <paramref name="crossfadeFrames"/> frames shorter than the input.
    /// </summary>
    public static float[] LoopCrossfade(float[] samples, int channels, int crossfadeFrames)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var frames = samples.Length / channels;
        if (crossfadeFrames <= 0 || crossfadeFrames * 2 > frames)
        {
            throw new ArgumentOutOfRangeException(nameof(crossfadeFrames), crossfadeFrames, "Crossfade must be shorter than half the buffer.");
        }

        var keep = frames - crossfadeFrames;
        var result = new float[keep * channels];
        Array.Copy(samples, result, result.Length);
        for (var i = 0; i < crossfadeFrames; i++)
        {
            var x = (i + 0.5f) / crossfadeFrames;
            var fadeIn = MathF.Sin(x * MathF.PI / 2);
            var fadeOut = MathF.Cos(x * MathF.PI / 2);
            for (var c = 0; c < channels; c++)
            {
                var head = i * channels + c;
                var tail = (keep + i) * channels + c;
                result[head] = samples[head] * fadeIn + samples[tail] * fadeOut;
            }
        }

        return result;
    }

    /// <summary>Scales a buffer so its RMS sits at <paramref name="rmsDb"/>, then limits the peak to <paramref name="ceilingDb"/>.</summary>
    public static void Normalise(float[] samples, float rmsDb, float ceilingDb = -1f)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var rms = Rms(samples);
        if (rms <= 0f)
        {
            return;
        }

        var gain = AudioMath.DbToGain(rmsDb) / rms;
        var peak = Peak(samples) * gain;
        var ceiling = AudioMath.DbToGain(ceilingDb);
        if (peak > ceiling)
        {
            gain *= ceiling / peak;
        }

        Scale(samples, gain);
    }

    public static float Peak(float[] samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var peak = 0f;
        foreach (var s in samples)
        {
            peak = Math.Max(peak, Math.Abs(s));
        }

        return peak;
    }

    public static float Rms(float[] samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (samples.Length == 0)
        {
            return 0f;
        }

        double sum = 0;
        foreach (var s in samples)
        {
            sum += s * s;
        }

        return (float)Math.Sqrt(sum / samples.Length);
    }

    /// <summary>Linear fades over the first <paramref name="inFrames"/> and last <paramref name="outFrames"/> frames.</summary>
    public static void FadeEdges(float[] samples, int channels, int inFrames, int outFrames)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var frames = samples.Length / channels;
        for (var i = 0; i < frames; i++)
        {
            var g = 1f;
            if (i < inFrames)
            {
                g = (float)i / inFrames;
            }

            if (i >= frames - outFrames)
            {
                g = Math.Min(g, (float)(frames - 1 - i) / outFrames);
            }

            for (var c = 0; c < channels; c++)
            {
                samples[i * channels + c] *= g;
            }
        }
    }

    /// <summary>Adds a damped sine from <paramref name="start"/>, with a few samples of attack so it never clicks.</summary>
    private static void AddRing(float[] samples, int start, float freq, float decay, float amp, double phase)
    {
        var count = Math.Min((int)(decay * 7 * SampleRate), samples.Length - start);
        var step = Math.Tau * freq / SampleRate;
        for (var k = 0; k < count; k++)
        {
            var attack = Math.Min(k / 16f, 1f);
            samples[start + k] += amp * attack * MathF.Exp(-k / (decay * SampleRate)) * (float)Math.Sin(phase + step * k);
        }
    }

    /// <summary>Scales the peak to <paramref name="peak"/>, softens the first 1.5 ms so it never clicks on, and fades the tail out to silence.</summary>
    private static void Finish(float[] samples, float peak, int fadeOutFrames)
    {
        var top = Peak(samples);
        if (top > 0f)
        {
            Scale(samples, peak / top);
        }

        FadeEdges(samples, 1, SampleRate * 3 / 2000, fadeOutFrames);
    }

    private static void Scale(float[] samples, float gain)
    {
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] *= gain;
        }
    }

    private static float OnePole(float cutoffHz) => 1f - MathF.Exp(-MathF.Tau * cutoffHz / SampleRate);

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    /// <summary>Paul Kellet's economy pink-noise filter.</summary>
    private sealed class PinkNoise(Random random)
    {
        private float _b0;
        private float _b1;
        private float _b2;

        public float Next()
        {
            var white = (float)(random.NextDouble() * 2 - 1);
            _b0 = 0.99765f * _b0 + white * 0.0990460f;
            _b1 = 0.96300f * _b1 + white * 0.2965164f;
            _b2 = 0.57000f * _b2 + white * 1.0526913f;
            return (_b0 + _b1 + _b2 + white * 0.1848f) * 0.25f;
        }
    }
}
