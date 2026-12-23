using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Concessionaire.Core.Localization;

namespace Concessionaire.Core.Case;

/// <summary>
/// Folds free text for matching authored phrasings: lower case, accents and Arabic diacritics stripped, Arabic letter
/// variants unified (alef forms to bare alef, taa marbuta to haa, alef maqsura to yaa, tatweel removed), Eastern Arabic
/// digits to ASCII, and every run of punctuation or space to one space. Cyrillic й and ё fold to и and е with the other
/// marks, as they are often typed. Quotes, colons and list commas after a Chinese character are dropped, so a Chinese
/// clause stays in one piece. The result starts and ends with a space.
/// </summary>
public static class AnswerText
{
    /// <summary>Marks inside a Chinese clause: quotes, colons, the list comma and the middle dot.</summary>
    private const string HanJoiners = "“”‘’\"'「」『』《》〈〉：:、·";

    /// <summary>Marks that end a clause.</summary>
    private const string ClauseMarks = ".,;:!?…—–()\n。，；！？（）";

    public static string Normalise(string text) => Fold(text, null);

    /// <summary>As <see cref="Normalise"/>, adding to <paramref name="stops"/> the index of each space that stands for the end of a clause.</summary>
    internal static string Fold(string text, ISet<int>? stops)
    {
        ArgumentNullException.ThrowIfNull(text);
        var builder = new StringBuilder(text.Length + 2);
        builder.Append(' ');
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark)
            {
                continue;
            }

            switch (c)
            {
                case 'ـ': // tatweel
                    continue;
                case 'ٱ': // alef wasla
                    builder.Append('ا');
                    continue;
                case 'ة': // taa marbuta
                    builder.Append('ه');
                    continue;
                case 'ى': // alef maqsura
                case 'ی': // Farsi yeh
                    builder.Append('ي');
                    continue;
                case 'ک': // keheh
                    builder.Append('ك');
                    continue;
                case 'ء': // lone hamza
                    continue;
                case 'œ':
                case 'Œ':
                    builder.Append("oe");
                    continue;
                case 'æ':
                case 'Æ':
                    builder.Append("ae");
                    continue;
                case 'ß':
                    builder.Append("ss");
                    continue;
            }

            if (char.IsDigit(c))
            {
                builder.Append((char)('0' + (int)CharUnicodeInfo.GetNumericValue(c)));
            }
            else if (char.IsLetter(c))
            {
                builder.Append(char.ToLowerInvariant(c));
            }
            else
            {
                if (builder[^1] != ' ' && !(Han.Is(builder[^1]) && HanJoiners.Contains(c)))
                {
                    builder.Append(' ');
                }

                if (builder[^1] == ' ' && ClauseMarks.Contains(c))
                {
                    stops?.Add(builder.Length - 1);
                }
            }
        }

        if (builder[^1] != ' ')
        {
            builder.Append(' ');
        }

        return builder.ToString();
    }

    /// <summary>
    /// Whether the normalised <paramref name="normalisedText"/> holds an authored <paramref name="term"/>. A term matches
    /// as a substring, so a stem such as <c>repet</c> covers its inflections; a term starting with <c>=</c> must be
    /// whole words; parts joined by <c>+</c> must all be present, in any order.
    /// </summary>
    public static bool Contains(string normalisedText, string term)
    {
        ArgumentNullException.ThrowIfNull(normalisedText);
        ArgumentNullException.ThrowIfNull(term);
        foreach (var raw in term.Split('+'))
        {
            var part = raw.Trim();
            var whole = part.StartsWith('=');
            var body = Normalise(whole ? part[1..] : part).Trim();
            if (body.Length == 0)
            {
                return false;
            }

            if (Find(normalisedText, whole ? $" {body} " : body, 0) < 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Like <see cref="Contains"/>, but a part counts only where it is asserted: an occurrence with a denying or
    /// reporting word in the few words before it ("unlike", "not", "he says", "مش", "il prétend") does not. For
    /// misconceptions, so an answer that cites a claim to refute it is not taken as holding it. <paramref name="termLocale"/>
    /// is the language the term is written in, which adds that language's own ways of denying and reporting.
    /// </summary>
    public static bool Asserts(FoldedAnswer answer, string term, string termLocale)
    {
        ArgumentNullException.ThrowIfNull(answer);
        ArgumentNullException.ThrowIfNull(term);
        ArgumentNullException.ThrowIfNull(termLocale);
        foreach (var raw in term.Split('+'))
        {
            var part = raw.Trim();
            var whole = part.StartsWith('=');
            var body = Normalise(whole ? part[1..] : part).Trim();
            if (body.Length == 0 || !AssertedOnce(answer, whole ? $" {body} " : body, termLocale))
            {
                return false;
            }
        }

        return true;
    }

    private static bool AssertedOnce(FoldedAnswer answer, string needle, string termLocale)
    {
        for (var at = Find(answer.Text, needle, 0); at >= 0; at = Find(answer.Text, needle, at + 1))
        {
            if (!AnswerGuards.Cover(answer, at, at + needle.Length, termLocale))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The next occurrence of the needle that is not a piece of another Chinese word, or -1.</summary>
    private static int Find(string text, string needle, int from)
    {
        var at = text.IndexOf(needle, from, StringComparison.Ordinal);
        while (at >= 0 && CutsHanWord(text, at, at + needle.Length))
        {
            at = text.IndexOf(needle, at + 1, StringComparison.Ordinal);
        }

        return at;
    }

    /// <summary>功 (work) is also a piece of 成功 (success), 功夫 (effort), 功能 (function) and 功劳 (credit).</summary>
    private static bool CutsHanWord(string text, int start, int end) =>
        (text[start] == '功' && start > 0 && text[start - 1] == '成')
        || (text[end - 1] == '功' && end < text.Length && text[end] is '夫' or '能' or '劳');
}
