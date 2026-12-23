using System;
using System.Linq;
using Concessionaire.Core.Seam;

namespace Concessionaire.Core.Prologue;

/// <summary>
/// How long an agent's own line may be at the reception: one or two short sentences, so a
/// subtitle reads in one glance and a table never holds the floor for long.
/// </summary>
public static class PrologueLineLimit
{
    public const int MaxCharacters = 140;

    public const int MaxSentences = 2;

    private static readonly char[] Ends = ['.', '!', '?', '؟', '…', '。', '！', '？'];

    /// <summary>Null when the line fits, else a rejection that tells the agent what to change.</summary>
    public static MessageRejection? Check(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var trimmed = text.Trim();
        var sentences = Sentences(trimmed);
        if (trimmed.Length <= MaxCharacters && sentences <= MaxSentences)
        {
            return null;
        }

        return new MessageRejection(
            RejectionCode.TooLong,
            $"Lines at the reception are one or two short sentences, at most {MaxCharacters} characters; " +
            $"yours had {sentences} sentences and {trimmed.Length} characters.");
    }

    /// <summary>Counts sentences: runs of text closed by . ! ? ؟ … or the full-width 。！？, a final unclosed run counting as one.</summary>
    public static int Sentences(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var count = 0;
        var open = false;
        for (var i = 0; i < text.Length; i++)
        {
            if (Ends.Contains(text[i]))
            {
                if (open)
                {
                    count++;
                    open = false;
                }
            }
            else if (!char.IsWhiteSpace(text[i]) && !char.IsPunctuation(text[i]))
            {
                open = true;
            }
        }

        return open ? count + 1 : count;
    }
}
