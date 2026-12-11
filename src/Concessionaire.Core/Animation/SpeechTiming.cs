using System;

namespace Concessionaire.Core.Animation;

/// <summary>
/// How long a line takes to say, estimated from its text when nothing else gives its length (no recorded voice, no
/// subtitle timing): its syllables at a conversational pace, plus its pauses, within <see cref="MinSeconds"/> and
/// <see cref="MaxSeconds"/>.
/// </summary>
public static class SpeechTiming
{
    public const double MinSeconds = 1.0;
    public const double MaxSeconds = 24.0;

    /// <summary>Syllables a second: Egyptian Arabic is spoken a little faster than English or French.</summary>
    public const double LatinRate = 4.6;
    public const double ArabicRate = 5.0;

    public static double EstimateSeconds(string text, string locale)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(locale);
        var rate = locale.StartsWith("ar", StringComparison.Ordinal) ? ArabicRate : LatinRate;
        var syllables = VisemeTrack.Syllables(text, locale);
        var seconds = (syllables + VisemeTrack.PauseWeight(text, locale)) / rate;
        return Math.Clamp(seconds, MinSeconds, MaxSeconds);
    }
}
