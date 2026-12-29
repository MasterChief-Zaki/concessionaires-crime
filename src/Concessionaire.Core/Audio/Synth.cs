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

    /// <summary>The water a shoe throws off wet paving: a short bright splash and a few drops falling back. Mono.</summary>
    public static float[] StepSplash(int seed, float seconds = 0.26f)
    {
        var random = new Random(seed);
        var samples = new float[(int)(SampleRate * seconds)];
        float low = 0, wash = 0;
        var (bright, dark) = (OnePole(4200f), OnePole(700f));
        for (var i = 0; i < samples.Length; i++)
        {
            var s = (float)i / SampleRate;
            wash += bright * ((float)(random.NextDouble() * 2 - 1) - wash);
            low += dark * (wash - low);
            samples[i] = (wash - low) * Math.Min(s / 0.006f, 1f) * MathF.Exp(-s / 0.045f) * 0.6f;
        }

        for (var drop = 0; drop < 7; drop++)
        {
            var at = 0.02f + (0.16f * (float)random.NextDouble());
            Grain(samples, at, Lerp(1500f, 3800f, (float)random.NextDouble()), Lerp(0.003f, 0.008f, (float)random.NextDouble()), 0.16f * (float)random.NextDouble());
        }

        FadeEdges(samples, 1, 8, SampleRate / 50);
        return samples;
    }

    /// <summary>A step on wet gravel: many small stones shifting, first under the heel, then under the toe. Mono.</summary>
    public static float[] StepGravel(int seed, float seconds = 0.34f)
    {
        var random = new Random(seed);
        var samples = new float[(int)(SampleRate * seconds)];
        for (var stone = 0; stone < 90; stone++)
        {
            var toe = stone % 5 >= 3;
            var spread = MathF.Pow((float)random.NextDouble(), 1.6f);
            var at = toe ? 0.12f + (0.13f * spread) : 0.004f + (0.09f * spread);
            var size = (float)Math.Pow(random.NextDouble(), 2.5);
            Grain(samples, at, Lerp(4600f, 1100f, size) * Lerp(0.8f, 1.2f, (float)random.NextDouble()), Lerp(0.0012f, 0.005f, size), (0.08f + (0.4f * size)) * (toe ? 0.7f : 1f));
        }

        float grit = 0;
        var cut = OnePole(2400f);
        double phase = 0;
        for (var i = 0; i < samples.Length; i++)
        {
            var s = (float)i / SampleRate;
            grit += cut * ((float)(random.NextDouble() * 2 - 1) - grit);
            phase += Math.Tau * 82f / SampleRate;
            samples[i] += (grit * 0.22f * MathF.Exp(-s / 0.07f)) + ((float)Math.Sin(phase) * 0.18f * MathF.Exp(-s / 0.03f));
        }

        FadeEdges(samples, 1, 32, SampleRate / 40);
        return samples;
    }

    /// <summary>A lantern coming on some way off: a soft click, and a glow of a note that swells and dies. Mono.</summary>
    public static float[] LampLit(float seconds = 1.6f)
    {
        var samples = new float[(int)(SampleRate * seconds)];
        for (var i = 0; i < samples.Length; i++)
        {
            var s = (float)i / SampleRate;
            var swell = Math.Min(s / 0.09f, 1f) * MathF.Exp(-s / 0.38f);
            var tone = (0.6f * MathF.Sin(MathF.Tau * 392f * s)) + (0.25f * MathF.Sin(MathF.Tau * 587.3f * s)) + (0.12f * MathF.Sin(MathF.Tau * 1177f * s));
            samples[i] = tone * swell * 0.4f;
        }

        Grain(samples, 0.004f, 950f, 0.004f, 0.35f);
        Grain(samples, 0.018f, 420f, 0.009f, 0.25f);
        FadeEdges(samples, 1, 32, SampleRate / 5);
        return samples;
    }

    /// <summary>Adds one small damped knock.</summary>
    private static void Grain(float[] samples, float at, float hertz, float decay, float amplitude)
    {
        var start = (int)(at * SampleRate);
        var length = Math.Min((int)(decay * 6 * SampleRate), samples.Length - start);
        for (var k = 0; k < length; k++)
        {
            var s = (float)k / SampleRate;
            samples[start + k] += amplitude * Math.Min(k / 12f, 1f) * MathF.Exp(-s / decay) * MathF.Sin(MathF.Tau * hertz * s);
        }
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

    /// <summary>
    /// Water running over stone and into a basin, made of the same rain (<see cref="Rain"/>): its wash goes through a few
    /// narrow throats that wander in pitch, so that it runs and gurgles rather than falls. Mono, seamless.
    /// </summary>
    public static float[] RunningWater(int seed, float seconds)
    {
        const int PitchEvery = 32;
        var random = new Random(seed);
        var fade = SampleRate;
        var total = (int)(SampleRate * seconds) + fade;
        var rain = Rain(seed, (float)total / SampleRate, muffled: false);
        var samples = new float[total];
        for (var throat = 0; throat < 4; throat++)
        {
            var centre = 420f * MathF.Pow(1.75f, throat);
            var glide = OnePole((3f + (2f * throat)) * PitchEvery);
            float low = 0, band = 0, pitch = 0, aim = 0, f = 0;
            var turn = 0;
            for (var i = 0; i < total; i++)
            {
                if (--turn < 0)
                {
                    aim = Lerp(-0.7f, 0.7f, (float)random.NextDouble());
                    turn = (int)(SampleRate * Lerp(0.05f, 0.3f, (float)random.NextDouble()));
                }

                if (i % PitchEvery == 0)
                {
                    pitch += glide * (aim - pitch);
                    f = 2f * MathF.Sin(MathF.PI * centre * MathF.Pow(2f, pitch) / SampleRate);
                }

                low += f * band;
                band += f * (rain[(i * 2) + (throat % 2)] - low - (0.28f * band));
                samples[i] += band * (1f - (0.17f * throat));
            }
        }

        // A little of the plain wash holds the throats together.
        for (var i = 0; i < total; i++)
        {
            samples[i] += 0.35f * rain[i * 2];
        }

        return LoopCrossfade(samples, 1, fade);
    }

    /// <summary>
    /// The same sound through a shut door: only its low part comes through. A mono loop stays seamless, and runs in step
    /// with the one it is made of.
    /// </summary>
    public static float[] BehindDoor(float[] loop)
    {
        ArgumentNullException.ThrowIfNull(loop);
        var dull = new float[loop.Length];
        float first = 0, second = 0;
        var cut = OnePole(480f);

        // Once round before it counts, so that the end runs on into the start.
        for (var i = -loop.Length; i < loop.Length; i++)
        {
            first += cut * (loop[i < 0 ? i + loop.Length : i] - first);
            second += cut * (first - second);
            dull[Math.Max(i, 0)] = second;
        }

        return dull;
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
    /// A table's conversation heard as murmur: <paramref name="voices"/> voices (1 to 4) taking
    /// turns in phrases of syllables, each a buzzing source through two moving vowel formants,
    /// with pauses between phrases. Voice-like but wordless, so it never competes with the
    /// subtitles. Mono, seamless.
    /// </summary>
    public static float[] Murmur(int seed, float seconds, int voices = 2)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(voices, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(voices, 4);
        var random = new Random(seed);
        var frames = (int)(SampleRate * seconds);
        var fade = SampleRate;
        var total = frames + fade;
        var mix = new float[total];

        // Turns: one voice talks a phrase, then another answers; now and then they overlap.
        var speaker = new int[total];
        Array.Fill(speaker, -1);
        var t = (int)(random.NextDouble() * 0.4 * SampleRate);
        var current = random.Next(voices);
        while (t < total)
        {
            var phrase = (int)(Lerp(0.9f, 2.6f, (float)random.NextDouble()) * SampleRate);
            for (var i = t; i < Math.Min(t + phrase, total); i++)
            {
                speaker[i] = current;
            }

            t += phrase + (int)(Lerp(0.15f, 0.7f, (float)random.NextDouble()) * SampleRate);
            current = voices == 1 ? 0 : (current + 1 + random.Next(voices - 1)) % voices;
        }

        for (var v = 0; v < voices; v++)
        {
            var voice = Voice(random, total, i => speaker[i] == v);
            for (var i = 0; i < total; i++)
            {
                mix[i] += voice[i];
            }
        }

        return LoopCrossfade(mix, 1, fade);
    }

    /// <summary>
    /// A hall full of guests talking, far off: many murmured voices spread across the stereo
    /// field and darkened, with no one voice standing out. Stereo, seamless.
    /// </summary>
    public static float[] Crowd(int seed, float seconds, int voices = 10)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(voices, 2);
        var random = new Random(seed);
        var frames = (int)(SampleRate * seconds);
        var fade = SampleRate;
        var total = frames + fade;
        var output = new float[total * 2];
        for (var v = 0; v < voices; v++)
        {
            // Each guest talks in phrases of their own, at their own place in the room.
            var talking = new bool[total];
            var t = (int)(random.NextDouble() * SampleRate);
            while (t < total)
            {
                var phrase = (int)(Lerp(0.8f, 2.4f, (float)random.NextDouble()) * SampleRate);
                for (var i = t; i < Math.Min(t + phrase, total); i++)
                {
                    talking[i] = true;
                }

                t += phrase + (int)(Lerp(0.6f, 2.5f, (float)random.NextDouble()) * SampleRate);
            }

            var voice = Voice(random, total, i => talking[i]);
            var pan = Lerp(0.15f, 0.85f, (float)random.NextDouble());
            var left = MathF.Cos(pan * MathF.PI / 2);
            var right = MathF.Sin(pan * MathF.PI / 2);
            for (var i = 0; i < total; i++)
            {
                output[i * 2] += voice[i] * left;
                output[i * 2 + 1] += voice[i] * right;
            }
        }

        // Far off: the room takes the top end away.
        for (var c = 0; c < 2; c++)
        {
            float lp1 = 0, lp2 = 0;
            var cut = OnePole(1100f);
            for (var i = 0; i < total; i++)
            {
                lp1 += cut * (output[i * 2 + c] - lp1);
                lp2 += cut * (lp1 - lp2);
                output[i * 2 + c] = lp2;
            }
        }

        return LoopCrossfade(output, 2, fade);
    }

    /// <summary>
    /// One wordless voice, speaking while <paramref name="talking"/> says so: syllables at about
    /// five a second on a buzzing source with a falling, wandering pitch, through two vowel formants.
    /// </summary>
    private static float[] Voice(Random random, int total, Func<int, bool> talking)
    {
        // Low or high voice: about 95-130 Hz or 175-230 Hz.
        var low = random.NextDouble() < 0.5;
        var basePitch = low ? Lerp(95f, 130f, (float)random.NextDouble()) : Lerp(175f, 230f, (float)random.NextDouble());
        (float F1, float F2)[] vowels = [(730, 1090), (270, 2290), (300, 870), (530, 1840), (570, 840), (660, 1720)];
        var samples = new float[total];
        double phase = 0;
        float env = 0, f1 = 500, f2 = 1500, targetF1 = 500, targetF2 = 1500;
        float y1a = 0, y2a = 0, y1b = 0, y2b = 0;
        var syllableLeft = 0;
        var syllableLength = 1;
        var stressed = 1f;
        var contour = 0f;
        var smooth = OnePole(30f);
        var glide = OnePole(18f);
        for (var i = 0; i < total; i++)
        {
            var on = talking(i);
            if (syllableLeft <= 0)
            {
                syllableLength = (int)(Lerp(0.13f, 0.28f, (float)random.NextDouble()) * SampleRate);
                syllableLeft = syllableLength;
                var vowel = vowels[random.Next(vowels.Length)];
                targetF1 = vowel.F1 * (low ? 1f : 1.15f);
                targetF2 = vowel.F2 * (low ? 1f : 1.12f);
                stressed = random.NextDouble() < 0.3 ? 1f : 0.65f;
                contour = Lerp(-0.08f, 0.12f, (float)random.NextDouble());
            }

            var progress = 1f - ((float)syllableLeft / syllableLength);
            syllableLeft--;

            // Each syllable swells and closes; between phrases the voice is silent.
            var shape = on ? MathF.Sin(MathF.PI * progress) * stressed : 0f;
            env += smooth * (shape - env);
            f1 += glide * (targetF1 - f1);
            f2 += glide * (targetF2 - f2);

            var pitch = basePitch * (1f + contour * (1f - progress)) * (1f + 0.01f * (float)(random.NextDouble() * 2 - 1));
            phase += pitch / SampleRate;
            phase -= Math.Floor(phase);
            var source = (float)(1 - 2 * phase) * 0.6f + (float)(random.NextDouble() * 2 - 1) * 0.08f;

            var a = Resonate(source, f1, 90f, ref y1a, ref y2a);
            var b = Resonate(source, f2, 140f, ref y1b, ref y2b);
            samples[i] = (a + 0.6f * b) * env;
        }

        return samples;
    }

    /// <summary>A two-pole resonator at <paramref name="frequency"/> with the given bandwidth, unity gain at its peak.</summary>
    private static float Resonate(float x, float frequency, float bandwidth, ref float y1, ref float y2)
    {
        var r = MathF.Exp(-MathF.PI * bandwidth / SampleRate);
        var y = (1 - r) * x + 2 * r * MathF.Cos(MathF.Tau * frequency / SampleRate) * y1 - r * r * y2;
        y2 = y1;
        y1 = y;
        return y;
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
    /// A mantel clock, one beat a second: a dry escapement click with a little of the wooden case under it, the tock
    /// a shade lower and softer than the tick. Mono, two seconds, seamless (each beat has died away long before the next).
    /// </summary>
    public static float[] ClockTick()
    {
        var samples = new float[SampleRate * 2];
        for (var beat = 0; beat < 2; beat++)
        {
            var pitch = beat == 0 ? 1f : 0.89f;
            var level = beat == 0 ? 1f : 0.8f;
            var at = (beat * SampleRate) + (SampleRate / 20);

            // The pallet lands twice, a few milliseconds apart.
            foreach (var (offset, share) in new[] { (0f, 0.55f), (0.011f, 1f) })
            {
                var start = at + (int)(offset * SampleRate);
                AddRing(samples, start, 2350f * pitch, 0.0035f, 0.5f * level * share, 0);
                AddRing(samples, start, 4100f * pitch, 0.0022f, 0.35f * level * share, 0);
                AddRing(samples, start, 430f * pitch, 0.014f, 0.3f * level * share, 0);
            }
        }

        return samples;
    }

    /// <summary>
    /// A low fire in a grate, for a looping bed: a faint breath of air, small dry crackles in loose bunches, and now and
    /// then a soft knock as a log settles. Mono, seamless.
    /// </summary>
    public static float[] LowFire(int seed, float seconds)
    {
        const int Crossfade = SampleRate / 2;
        var random = new Random(seed);
        var samples = new float[(int)(SampleRate * seconds) + Crossfade];
        var low = 0f;
        var lower = 0f;
        for (var i = 0; i < samples.Length; i++)
        {
            var s = (float)i / SampleRate;
            low += ((random.NextSingle() * 2f) - 1f - low) * OnePole(420f);
            lower += (low - lower) * OnePole(70f);
            samples[i] = (low - lower) * 0.05f * (1f + (0.35f * MathF.Sin(s * 1.9f)) + (0.2f * MathF.Sin(s * 4.3f)));
        }

        for (var at = 0.2f; at < seconds; at += 0.15f + (1.1f * random.NextSingle()))
        {
            var grains = 1 + random.Next(5);
            var t = at;
            for (var g = 0; g < grains && t < seconds; g++, t += 0.012f + (0.09f * random.NextSingle()))
            {
                var loud = random.NextSingle();
                Grain(samples, t, 1500f + (3200f * random.NextSingle()), 0.0008f + (0.0018f * random.NextSingle()), 0.04f + (0.2f * loud * loud * loud));
            }
        }

        for (var at = 2.5f; at < seconds; at += 4f + (5f * random.NextSingle()))
        {
            Grain(samples, at, 210f + (120f * random.NextSingle()), 0.012f, 0.09f);
        }

        return LoopCrossfade(samples, 1, Crossfade);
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
