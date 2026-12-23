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
            if (phrases.Any(phrase => Holds(spoken, phrase)))
            {
                return secret;
            }
        }

        return null;
    }

    /// <summary>
    /// Whether the normalised speech holds the phrase, as whole words. Chinese puts no spaces between words, and a
    /// quote or a stray space inside one becomes a space here, so a phrase with Chinese in it is matched without any.
    /// </summary>
    private static bool Holds(string spoken, string phrase)
    {
        var words = Normalise(phrase);
        if (words.Any(Han.Is))
        {
            return Unspaced(spoken).Contains(Unspaced(words), StringComparison.Ordinal);
        }

        return words.Length > 0 && spoken.Contains(words, StringComparison.Ordinal);
    }

    private static string Unspaced(string text) => text.Replace(" ", string.Empty, StringComparison.Ordinal);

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
