using System;
using Concessionaire.Core.Localization;

namespace Concessionaire.Core.Animation;

/// <summary>
/// How far the jaw is open (0 shut, 1 fully open) over a line, precomputed per frame so <see cref="At"/> never allocates.
/// From audio it follows loudness; from text (when there is no audio) it follows letters and closes on spaces and
/// punctuation, in every script. The jaw opens faster than it closes.
/// </summary>
public sealed class JawTrack : IMouthTrack
{
    /// <summary>Loudness that just starts to open the jaw, and loudness that opens it fully (dBFS RMS).</summary>
    public const double FloorDb = -50;
    public const double FullDb = -15;

    /// <summary>Per-frame smoothing at 60 fps: the share of the gap closed each frame when opening and closing.</summary>
    public const double Attack = 0.6;
    public const double Release = 0.3;

    private const float OpenVowel = 0.85f;
    private const float OpenConsonant = 0.5f;
    private const int PunctuationWeight = 3;

    private readonly float[] _frames;
    private readonly int _frameRate;

    private JawTrack(float[] frames, int frameRate, double seconds)
    {
        _frames = frames;
        _frameRate = frameRate;
        Seconds = seconds;
    }

    public double Seconds { get; }

    public static JawTrack FromPcm(ReadOnlySpan<short> pcm, int sampleRate, int frameRate = 60)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frameRate);
        // Frame f covers samples [f * sampleRate / frameRate, (f + 1) * sampleRate / frameRate): exact boundaries, so
        // rates that do not divide evenly (22050 Hz at 60 fps) do not drift over a long line.
        var count = (int)(((long)pcm.Length * frameRate + sampleRate - 1) / sampleRate);
        var targets = new float[count];
        for (var f = 0; f < count; f++)
        {
            var start = (int)((long)f * sampleRate / frameRate);
            var end = (int)Math.Min(pcm.Length, (long)(f + 1) * sampleRate / frameRate);
            var slice = pcm[start..Math.Max(end, Math.Min(start + 1, pcm.Length))];
            double sum = 0;
            foreach (var sample in slice)
            {
                var v = sample / 32768.0;
                sum += v * v;
            }

            var rms = Math.Sqrt(sum / slice.Length);
            var db = rms > 0 ? 20 * Math.Log10(rms) : double.NegativeInfinity;
            targets[f] = (float)Math.Clamp((db - FloorDb) / (FullDb - FloorDb), 0, 1);
        }

        return new JawTrack(Smooth(targets, frameRate), frameRate, (double)pcm.Length / sampleRate);
    }

    public static JawTrack FromText(string text, string locale, double seconds)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(locale);
        const int FrameRate = 60;
        if (seconds <= 0 || text.Length == 0)
        {
            return new JawTrack([], FrameRate, Math.Max(0, seconds));
        }

        var count = (int)Math.Ceiling(seconds * FrameRate);
        var targets = new float[count];
        var total = TotalWeight(text);
        var index = 0;
        var unitsBefore = 0;
        for (var f = 0; f < count; f++)
        {
            var units = (f + 0.5) / count * total;
            while (index < text.Length - 1 && units >= unitsBefore + Weight(text[index]))
            {
                unitsBefore += Weight(text[index]);
                index++;
            }

            targets[f] = Openness(text[index]);
        }

        var frames = Smooth(targets, FrameRate);
        frames[^1] = 0f;
        return new JawTrack(frames, FrameRate, seconds);
    }

    /// <summary>When character <paramref name="index"/> of <paramref name="text"/> is said, in a text track of that length.</summary>
    public static (double Start, double End) TextSpan(string text, int index, double seconds)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, text.Length);
        var total = TotalWeight(text);
        var before = 0;
        for (var i = 0; i < index; i++)
        {
            before += Weight(text[i]);
        }

        return (seconds * before / total, seconds * (before + Weight(text[index])) / total);
    }

    /// <summary>The jaw alone: loudness carries no lip shape.</summary>
    MouthShape IMouthTrack.At(double t) => new(At(t), 0f, 0f);

    /// <summary>Jaw opening at <paramref name="t"/> seconds, interpolated between frames; 0 outside the line.</summary>
    public float At(double t)
    {
        if (_frames.Length == 0 || !(t >= 0) || t >= Seconds)
        {
            return 0f;
        }

        var position = (t * _frameRate) - 0.5;
        if (position <= 0)
        {
            return _frames[0];
        }

        var i = (int)position;
        if (i >= _frames.Length - 1)
        {
            return _frames[^1];
        }

        var frac = (float)(position - i);
        return _frames[i] + ((_frames[i + 1] - _frames[i]) * frac);
    }

    private static float[] Smooth(float[] targets, int frameRate)
    {
        // Rates are tuned per 60 fps frame and rescaled so other frame rates give the same timing.
        var scale = 60.0 / frameRate;
        var attack = (float)(1 - Math.Pow(1 - Attack, scale));
        var release = (float)(1 - Math.Pow(1 - Release, scale));
        var frames = new float[targets.Length];
        var value = 0f;
        for (var i = 0; i < targets.Length; i++)
        {
            var target = targets[i];
            value += (target - value) * (target > value ? attack : release);
            frames[i] = value < 1e-3f ? 0f : Math.Clamp(value, 0f, 1f);
        }

        return frames;
    }

    private static int TotalWeight(string text)
    {
        var total = 0;
        foreach (var c in text)
        {
            total += Weight(c);
        }

        return total;
    }

    private static int Weight(char c) => char.IsPunctuation(c) ? PunctuationWeight : 1;

    private static float Openness(char c)
    {
        if (char.IsWhiteSpace(c) || char.IsPunctuation(c) || char.IsSymbol(c) || char.IsControl(c))
        {
            return 0f;
        }

        return IsVowel(c) ? OpenVowel : OpenConsonant;
    }

    /// <summary>
    /// Latin vowels (with accents), Cyrillic vowels, and Arabic long vowels (alef forms, waw, yeh, alef maksura) and
    /// short-vowel marks. A Chinese character, a whole syllable, counts as one.
    /// </summary>
    private static bool IsVowel(char c) =>
        char.ToLowerInvariant(c) switch
        {
            'a' or 'e' or 'i' or 'o' or 'u' or 'y' or 'à' or 'â' or 'é' or 'è' or 'ê' or 'ë' or 'î' or 'ï' or 'ô' or 'ù' or 'û' or 'ü' or 'á' or 'í' or 'ó' or 'ú' or 'ä' or 'ö' => true,
            'а' or 'е' or 'ё' or 'и' or 'о' or 'у' or 'ы' or 'э' or 'ю' or 'я' => true,
            'ا' or 'آ' or 'أ' or 'إ' or 'و' or 'ي' or 'ى' => true,
            >= 'ً' and <= 'ِ' => true,
            _ => Han.Is(c),
        };
}
