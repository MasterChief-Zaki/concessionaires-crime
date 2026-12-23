using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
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
public sealed class PhraseLeakGuard : ILeakGuard
{
    public AgentSecret? FindLeak(string text, IEnumerable<AgentSecret> lockedSecrets)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(lockedSecrets);
        var spoken = Normalise(text);
        foreach (var secret in lockedSecrets)
        {
            var phrases = (secret.KeyPhrases ?? Array.Empty<string>()).Append(secret.Text);
            if (phrases.Select(Needle).Any(phrase => phrase.Length > 0 && spoken.Contains(phrase, StringComparison.Ordinal)))
            {
                return secret;
            }
        }

        return null;
    }

    /// <summary>
    /// A normalised phrase to look for: whole words, except that an end written in Chinese, which puts no spaces
    /// between words, may touch the text around it.
    /// </summary>
    private static string Needle(string phrase)
    {
        var words = Normalise(phrase);
        if (words.Length < 3)
        {
            return words;
        }

        var from = Han.Is(words[1]) ? 1 : 0;
        var to = Han.Is(words[^2]) ? words.Length - 1 : words.Length;
        return words[from..to];
    }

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
