using System;

namespace Concessionaire.Core.Animation;

/// <summary>
/// How long a line takes to say, estimated from its text when nothing else gives its length (no recorded voice, no
/// subtitle timing): its syllables at a conversational pace, plus its pauses, within <see cref="MinSeconds"/> and
/// <see cref="MaxSeconds"/>. A line longer than that keeps its pace and is cut (<see cref="Track"/>), rather than
/// squeezed into the time.
/// </summary>
public static class SpeechTiming
{
    public const double MinSeconds = 1.0;
    public const double MaxSeconds = 24.0;

    /// <summary>Syllables a second: Egyptian Arabic is spoken a little faster than English or French.</summary>
    public const double LatinRate = 4.6;
    public const double ArabicRate = 5.0;

    /// <summary>How long the line is shown and acted: its natural length, at most <see cref="MaxSeconds"/>.</summary>
    public static double EstimateSeconds(string text, string locale) => Math.Min(NaturalSeconds(text, locale), MaxSeconds);

    /// <summary>How long the line takes at a conversational pace, however long that is (at least <see cref="MinSeconds"/>).</summary>
    public static double NaturalSeconds(string text, string locale)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(locale);
        var rate = locale.StartsWith("ar", StringComparison.Ordinal) ? ArabicRate : LatinRate;
        var syllables = VisemeTrack.Syllables(text, locale);
        var seconds = (syllables + VisemeTrack.PauseWeight(text, locale)) / rate;
        return Math.Max(seconds, MinSeconds);
    }

    /// <summary>The mouth over the line at its natural pace, cut at <see cref="MaxSeconds"/>.</summary>
    public static VisemeTrack Track(string text, string locale) =>
        VisemeTrack.FromText(text, locale, NaturalSeconds(text, locale)).Cut(MaxSeconds);
}
