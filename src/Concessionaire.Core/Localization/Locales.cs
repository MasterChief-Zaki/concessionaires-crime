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

    public static Locale Spanish { get; } = new("es", "Español", IsRightToLeft: false);

    public static Locale Russian { get; } = new("ru", "Русский", IsRightToLeft: false);

    public static Locale ChineseSimplified { get; } = new("zh_CN", "简体中文", IsRightToLeft: false);

    public static IReadOnlyList<Locale> All { get; } = [EnglishGb, ArabicEg, French, Spanish, Russian, ChineseSimplified];

    public static Locale Default => EnglishGb;

    /// <summary>
    /// Maps any locale string to a shipped locale: exact match first, then the same language
    /// (so <c>fr_CA</c> gets French, <c>ar</c> gets Egyptian Arabic and <c>zh_Hans_SG</c> gets
    /// Simplified Chinese), else the default.
    /// </summary>
    public static Locale Resolve(string? code) => Resolve(code, All);

    /// <summary>As <see cref="Resolve(string?)"/>, among the given locales.</summary>
    internal static Locale Resolve(string? code, IReadOnlyList<Locale> shipped)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return Default;
        }

        var normalized = code.Trim().Replace('-', '_');
        var exact = shipped.FirstOrDefault(l => string.Equals(l.Code, normalized, StringComparison.OrdinalIgnoreCase));
        if (exact is not null)
        {
            return exact;
        }

        var language = Language(normalized);
        return shipped.FirstOrDefault(l => string.Equals(Language(l.Code), language, StringComparison.OrdinalIgnoreCase))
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
