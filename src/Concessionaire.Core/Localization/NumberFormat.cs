using System;
using System.Globalization;
using System.Text;

namespace Concessionaire.Core.Localization;

/// <summary>
/// Formats numbers shown in the UI for a shipped locale. Arabic uses Eastern Arabic digits
/// (٠-٩) with the Arabic decimal and thousands separators (٫ ٬) and percent sign (٪);
/// French, Spanish and Russian use a decimal comma and a narrow no-break space before % and
/// between thousands (Spanish and Russian only from five digits: 3000, 12 500); Chinese is
/// written as English. Digits drawn in the world (puzzles, clock faces) never go through here.
/// </summary>
public static class NumberFormat
{
    /// <summary>U+202F NARROW NO-BREAK SPACE, used by French before % : ; ? !, and by Spanish and Russian before %.</summary>
    public const char NarrowNoBreakSpace = ' ';

    public const char ArabicDecimalSeparator = '٫';

    public const char ArabicThousandsSeparator = '٬';

    public const char ArabicPercentSign = '٪';

    private const char EasternZero = '٠';

    /// <summary>Whether UI numbers in this locale use Eastern Arabic digits.</summary>
    public static bool UsesEasternArabicDigits(Locale locale)
    {
        ArgumentNullException.ThrowIfNull(locale);
        return locale.Code.StartsWith("ar", StringComparison.Ordinal);
    }

    /// <summary>A whole percentage, e.g. 80% (en, zh), 80 % (fr, es, ru), ٨٠٪ (ar).</summary>
    public static string Percent(int value, Locale locale)
    {
        ArgumentNullException.ThrowIfNull(locale);
        var digits = value.ToString(CultureInfo.InvariantCulture);
        if (UsesEasternArabicDigits(locale))
        {
            return ToEasternArabic(digits) + ArabicPercentSign;
        }

        return UsesDecimalComma(locale) ? digits + NarrowNoBreakSpace + "%" : digits + "%";
    }

    /// <summary>A number with a fixed count of decimals, e.g. 1.00 (en, zh), 1,00 (fr, es, ru), ١٫٠٠ (ar).</summary>
    public static string Fixed(double value, int decimals, Locale locale)
    {
        ArgumentNullException.ThrowIfNull(locale);
        ArgumentOutOfRangeException.ThrowIfNegative(decimals);
        var text = value.ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        if (UsesEasternArabicDigits(locale))
        {
            return ToEasternArabic(text);
        }

        return UsesDecimalComma(locale) ? text.Replace('.', ',') : text;
    }

    /// <summary>A whole number with thousands grouping, e.g. 12,500 (en, zh), 12 500 (fr, es, ru), ١٢٬٥٠٠ (ar).</summary>
    public static string Integer(long value, Locale locale)
    {
        ArgumentNullException.ThrowIfNull(locale);
        var text = value.ToString("#,0", CultureInfo.InvariantCulture);
        if (UsesEasternArabicDigits(locale))
        {
            return ToEasternArabic(text);
        }

        if (!UsesDecimalComma(locale))
        {
            return text;
        }

        // Spanish and Russian leave four digits together.
        var separator = !IsFrench(locale) && value is > -10_000 and < 10_000 ? string.Empty : NarrowNoBreakSpace.ToString();
        return text.Replace(",", separator, StringComparison.Ordinal);
    }

    /// <summary>Whole minutes and seconds, as a clock counting up: 1:24 (en, fr, es, ru, zh), ١:٢٤ (ar).</summary>
    public static string MinutesSeconds(double seconds, Locale locale)
    {
        ArgumentNullException.ThrowIfNull(locale);
        ArgumentOutOfRangeException.ThrowIfNegative(seconds);
        var whole = (long)seconds;
        var text = string.Create(CultureInfo.InvariantCulture, $"{whole / 60}:{whole % 60:00}");
        return UsesEasternArabicDigits(locale) ? ToEasternArabic(text) : text;
    }

    /// <summary>
    /// Converts an invariant-culture number string to Eastern Arabic: digits become ٠-٩,
    /// '.' the Arabic decimal separator and ',' the Arabic thousands separator. A leading
    /// minus stays as it is. Any other character is left unchanged.
    /// </summary>
    public static string ToEasternArabic(string invariant)
    {
        ArgumentNullException.ThrowIfNull(invariant);
        var sb = new StringBuilder(invariant.Length);
        foreach (var c in invariant)
        {
            sb.Append(c switch
            {
                >= '0' and <= '9' => (char)(EasternZero + (c - '0')),
                '.' => ArabicDecimalSeparator,
                ',' => ArabicThousandsSeparator,
                _ => c,
            });
        }

        return sb.ToString();
    }

    private static bool UsesDecimalComma(Locale locale) =>
        IsFrench(locale)
        || locale.Code.StartsWith("es", StringComparison.Ordinal)
        || locale.Code.StartsWith("ru", StringComparison.Ordinal);

    private static bool IsFrench(Locale locale) => locale.Code.StartsWith("fr", StringComparison.Ordinal);
}
