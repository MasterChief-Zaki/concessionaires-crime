using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Localization;

namespace Concessionaire.Core.Case;

/// <summary>
/// A player's answer folded for matching (<see cref="AnswerText.Normalise"/>), with where its clauses end and which
/// languages' authored terms apply to it.
/// <para>
/// English, French and Arabic terms are pooled: they judge an answer in any of the three, whatever the game's
/// language. Russian and Chinese terms join wherever the answer holds their script. Spanish shares the Latin alphabet,
/// and its stems lie inside ordinary English and French words ("roble" in "problem", "entend" in "entendu"), so Spanish
/// terms apply only when the game is in Spanish; there the English and French terms, which lie inside Spanish words
/// just the same ("dice", "car"), step aside unless the answer reads as English or French.
/// </para>
/// </summary>
public sealed class FoldedAnswer
{
    /// <summary>Common English and French words that Spanish does not have ("la", "un", "que" and "son" are left out).</summary>
    private static readonly HashSet<string> NotSpanish = new(StringComparer.Ordinal)
    {
        "the", "of", "and", "is", "it", "they", "with", "because", "was", "to", "in", "that", "this", "you", "for", "not",
        "less", "more", "but", "he", "his", "its", "on", "are", "have", "has",
        "an", "one", "or", "be", "can", "too", "so", "if", "every", "there", "what", "how", "by", "from",
        "et", "est", "qui", "dans", "pour", "avec", "il", "ils", "elle", "du", "au", "des", "sont", "une", "ce", "cette",
        "plus", "moins", "mais", "sur", "par", "ne", "pas", "leur", "l", "d", "qu",
        "aux", "cela", "nous", "vous", "sans", "comme", "tout", "je", "deux", "chaque", "ces", "quand",
    };

    /// <summary>Common Spanish words, folded, that English and French hardly use.</summary>
    private static readonly HashSet<string> OnlySpanish = new(StringComparer.Ordinal)
    {
        "el", "los", "las", "del", "una", "por", "para", "con", "es", "al", "y", "mas", "su", "sus", "lo", "hay", "como",
        "pero", "cuando", "muy", "menos", "donde", "porque", "esta", "este", "cada", "asi", "todo", "igual", "poco",
    };

    private readonly SortedSet<int> _stops;
    private readonly bool _spanish;
    private readonly bool _cyrillic;
    private readonly bool _han;

    private FoldedAnswer(string text, SortedSet<int> stops, string locale)
    {
        Text = text;
        _stops = stops;
        _spanish = locale == Locales.Spanish.Code && ReadsAsSpanish(text);
        _cyrillic = text.Any(c => c is >= '\u0400' and <= '\u04FF');
        _han = text.Any(Han.Is);
    }

    /// <summary>The folded text; it starts and ends with a space.</summary>
    public string Text { get; }

    /// <param name="text">The answer as typed.</param>
    /// <param name="locale">The game's language.</param>
    public static FoldedAnswer Of(string text, string locale)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(locale);
        var stops = new SortedSet<int>();
        return new FoldedAnswer(AnswerText.Fold(text, stops), stops, locale);
    }

    /// <summary>Whether terms authored in <paramref name="termLocale"/> are looked for in this answer.</summary>
    public bool Takes(string termLocale) => termLocale switch
    {
        "es" => _spanish,
        "en_GB" or "fr" => !_spanish,
        "ru" => _cyrillic,
        "zh_CN" => _han,
        _ => true,
    };

    /// <summary>The text from the start of the clause up to <paramref name="start"/>.</summary>
    internal string ClauseBefore(int start)
    {
        var stop = _stops.GetViewBetween(0, Math.Max(0, start - 1));
        return Text[(stop.Count == 0 ? 0 : stop.Max)..start];
    }

    /// <summary>Where the clause that holds the character before <paramref name="end"/> ends.</summary>
    internal int ClauseEnd(int end)
    {
        var stop = _stops.GetViewBetween(AfterWord(end), Text.Length);
        return stop.Count == 0 ? Text.Length : stop.Min;
    }

    /// <summary>A whole-word match takes in the space after it, which may itself close the clause: step back over it.</summary>
    internal int AfterWord(int end) => Text[end - 1] == ' ' ? end - 1 : end;

    /// <summary>Weighs the two languages' common words, so that one borrowed word does not decide; a tie is Spanish.</summary>
    private static bool ReadsAsSpanish(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Count(OnlySpanish.Contains) >= words.Count(NotSpanish.Contains);
    }
}
