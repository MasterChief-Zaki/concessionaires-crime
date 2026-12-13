using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Concessionaire.Core.Case;

/// <summary>
/// Folds free text for matching authored phrasings: lower case, accents and Arabic diacritics stripped, Arabic letter
/// variants unified (alef forms to bare alef, taa marbuta to haa, alef maqsura to yaa, tatweel removed), Eastern Arabic
/// digits to ASCII, and every run of punctuation or space to one space. The result starts and ends with a space.
/// </summary>
public static class AnswerText
{
    /// <summary>How many words before a match are searched for a word that denies or reports it.</summary>
    private const int GuardWindow = 4;

    /// <summary>
    /// Words that, just before a phrase, deny it or report it as someone else's claim ("not like a film", "he says it
    /// needs no testing", "مش زي الفيلم", "il prétend que"), in every shipped language and Arabizi, already folded.
    /// </summary>
    private static readonly HashSet<string> Guards = new(StringComparer.Ordinal)
    {
        // Denying.
        "not", "no", "never", "t", "unlike", "instead", "rather", "nor",
        "مش", "ما", "مو", "لا", "ليس", "مافيش", "بدل", "mesh", "msh", "mish",
        "pas", "ne", "n", "jamais", "non", "contrairement", "plutot", "lieu",

        // Reporting someone else's claim.
        "says", "said", "say", "claims", "claimed", "claim", "thinks", "thought", "believes", "believed", "writes", "wrote",
        "insists", "insisted", "argues", "argued", "asks", "asked", "wants", "wanted", "requests", "requested",
        "بيقول", "يقول", "قال", "بيدعي", "يدعي", "ادعي", "بيزعم", "زعم", "فاكر", "كاتب", "كتب", "بيطلب", "يطلب", "طلب", "عايز",
        "bey2ol", "bi2ol", "2al",
        "dit", "pretend", "affirme", "croit", "pense", "ecrit", "declare", "assure", "demande", "reclame", "veut",
    };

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
            else if (builder[^1] != ' ')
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
    /// misconceptions, so an answer that cites a claim to refute it is not taken as holding it.
    /// </summary>
    public static bool Asserts(string normalisedText, string term)
    {
        ArgumentNullException.ThrowIfNull(normalisedText);
        ArgumentNullException.ThrowIfNull(term);
        foreach (var raw in term.Split('+'))
        {
            var part = raw.Trim();
            var whole = part.StartsWith('=');
            var body = Normalise(whole ? part[1..] : part).Trim();
            if (body.Length == 0 || !AssertedOnce(normalisedText, whole ? $" {body} " : body))
            {
                return false;
            }
        }

        return true;
    }

    private static bool AssertedOnce(string text, string needle)
    {
        for (var at = text.IndexOf(needle, StringComparison.Ordinal); at >= 0; at = text.IndexOf(needle, at + 1, StringComparison.Ordinal))
        {
            var before = text[..at].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (!before.Skip(Math.Max(0, before.Length - GuardWindow)).Any(Guards.Contains))
            {
                return true;
            }
        }

        return false;
    }
}
