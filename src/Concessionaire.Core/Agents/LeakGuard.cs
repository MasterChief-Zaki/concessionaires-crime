using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Concessionaire.Core.Localization;

namespace Concessionaire.Core.Agents;

/// <summary>Checks speech against secrets that are still locked.</summary>
public interface ILeakGuard
{
    /// <summary>Returns the leaked secret, or null if the text is safe.</summary>
    AgentSecret? FindLeak(string text, IEnumerable<AgentSecret> lockedSecrets);
}

/// <summary>
/// Flags speech that contains a locked secret's full text or any of its key phrases,
/// ignoring case, accents and punctuation.
/// </summary>
public sealed partial class PhraseLeakGuard : ILeakGuard
{
    public AgentSecret? FindLeak(string text, IEnumerable<AgentSecret> lockedSecrets)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(lockedSecrets);
        var spoken = Normalise(text);
        var unspaced = Unspaced(text);
        foreach (var secret in lockedSecrets)
        {
            var phrases = (secret.KeyPhrases ?? Array.Empty<string>()).Append(secret.Text);
            if (phrases.Any(phrase => Holds(spoken, unspaced, phrase)))
            {
                return secret;
            }
        }

        return null;
    }

    /// <summary>
    /// Whether the normalised speech holds the phrase, as whole words. Chinese puts no spaces between words, and a
    /// quote or a stray space inside one becomes a space here, so a phrase with Chinese in it is matched without any,
    /// but never across the end of a sentence.
    /// </summary>
    private static bool Holds(string spoken, string unspaced, string phrase)
    {
        if (phrase.Any(Han.Is))
        {
            return unspaced.Contains(Unspaced(phrase), StringComparison.Ordinal);
        }

        var words = Normalise(phrase);
        return words.Length > 0 && spoken.Contains(words, StringComparison.Ordinal);
    }

    /// <summary>A trailing off ("…", or a run of stops) is a hesitation inside a sentence, not the end of one.</summary>
    [GeneratedRegex(@"[！？；!?;\n\r]|(?<![.。])[.。](?![.。])", RegexOptions.CultureInvariant)]
    private static partial Regex SentenceEnd();

    /// <summary>The normalised text with no spaces, one line a sentence.</summary>
    private static string Unspaced(string text) => string.Join(
        '\n',
        SentenceEnd().Split(text)
            .Select(s => Normalise(s).Replace(" ", string.Empty, StringComparison.Ordinal))
            .Where(s => s.Length > 0));

    /// <summary>Lower-cases, strips diacritics and collapses everything but letters and digits to single spaces.</summary>
    public static string Normalise(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var builder = new StringBuilder(text.Length + 2);
        builder.Append(' ');
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(c))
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

        return builder.Length <= 1 ? string.Empty : builder.ToString();
    }
}
