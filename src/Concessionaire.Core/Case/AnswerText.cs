using System;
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

    public static string Normalise(string text)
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
            else if (builder[^1] != ' ' && !(Han.Is(builder[^1]) && HanJoiners.Contains(c)))
            {
                builder.Append(' ');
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

            if (!normalisedText.Contains(whole ? $" {body} " : body, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Like <see cref="Contains"/>, but a part counts only where it is asserted: an occurrence with a denying or
    /// reporting word in the few words before it ("unlike", "not", "he says", "مش", "il prétend") does not. For
    /// misconceptions, so an answer that cites a claim to refute it is not taken as holding it. <paramref name="locale"/>
    /// is the language the term is written in, which adds that language's own denying and reporting words.
    /// </summary>
    public static bool Asserts(string normalisedText, string term, string locale = "")
    {
        ArgumentNullException.ThrowIfNull(normalisedText);
        ArgumentNullException.ThrowIfNull(term);
        ArgumentNullException.ThrowIfNull(locale);
        foreach (var raw in term.Split('+'))
        {
            var part = raw.Trim();
            var whole = part.StartsWith('=');
            var body = Normalise(whole ? part[1..] : part).Trim();
            if (body.Length == 0 || !AssertedOnce(normalisedText, whole ? $" {body} " : body, locale))
            {
                return false;
            }
        }

        return true;
    }

    private static bool AssertedOnce(string text, string needle, string locale)
    {
        for (var at = text.IndexOf(needle, StringComparison.Ordinal); at >= 0; at = text.IndexOf(needle, at + 1, StringComparison.Ordinal))
        {
            if (!AnswerGuards.Cover(text, at, at + needle.Length, locale))
            {
                return true;
            }
        }

        return false;
    }
}
