using System;
using System.Collections.Generic;
using System.Linq;

namespace Concessionaire.Core.Localization;

/// <summary>The languages the game ships in, in picker order.</summary>
public static class Locales
{
    public static Locale EnglishGb { get; } = new("en_GB", "English (UK)", IsRightToLeft: false);

    public static Locale ArabicEg { get; } = new("ar_EG", "العربية (مصر)", IsRightToLeft: true);

    public static Locale French { get; } = new("fr", "Français", IsRightToLeft: false);

    public static IReadOnlyList<Locale> All { get; } = [EnglishGb, ArabicEg, French];

    public static Locale Default => EnglishGb;

    /// <summary>
    /// Maps any locale string to a shipped locale: exact match first, then the same language
    /// (so <c>fr_CA</c> gets French and <c>ar</c> gets Egyptian Arabic), else the default.
    /// </summary>
    public static Locale Resolve(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return Default;
        }

        var normalized = code.Trim().Replace('-', '_');
        var exact = All.FirstOrDefault(l => string.Equals(l.Code, normalized, StringComparison.OrdinalIgnoreCase));
        if (exact is not null)
        {
            return exact;
        }

        var language = Language(normalized);
        return All.FirstOrDefault(l => string.Equals(Language(l.Code), language, StringComparison.OrdinalIgnoreCase))
            ?? Default;
    }

    /// <summary>Returns the locale after <paramref name="current"/>, wrapping round (step may be negative).</summary>
    public static Locale Cycle(Locale current, int step)
    {
        ArgumentNullException.ThrowIfNull(current);
        var index = -1;
        for (var i = 0; i < All.Count; i++)
        {
            if (All[i].Code == current.Code)
            {
                index = i;
                break;
            }
        }

        var count = All.Count;
        var next = ((Math.Max(index, 0) + step) % count + count) % count;
        return All[next];
    }

    private static string Language(string code)
    {
        var cut = code.IndexOf('_', StringComparison.Ordinal);
        return cut < 0 ? code : code[..cut];
    }
}
