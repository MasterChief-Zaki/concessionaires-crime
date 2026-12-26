using System;
using System.Globalization;
using System.Linq;
using Concessionaire.Core.Animation;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Seam;

namespace Concessionaire.Core.Prologue;

/// <summary>
/// What an agent's own line at the reception may be: a few plain words said aloud in the game's language, one or two short
/// sentences at most, so a subtitle reads in one glance and the talk is soon over.
/// </summary>
public static class PrologueLineLimit
{
    public const int MaxCharacters = 100;

    public const int MaxSentences = 2;

    /// <summary>The longest it may take to say, in seconds (<see cref="SpeechTiming"/>).</summary>
    public const double MaxSeconds = 6;

    /// <summary>What may stand between the words. Anything else (quotes, brackets, asterisks, digits) is not speech, or not small talk.</summary>
    private const string Marks = ".,;:!?…'’-–—؟،؛。，、！？；：¿¡";

    private static readonly char[] Ends = ['.', '!', '?', '؟', '…', '。', '！', '？'];

    /// <summary>Null when the line fits, else a rejection that tells the agent what to change.</summary>
    public static MessageRejection? Check(string text, string locale)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(locale);
        var trimmed = text.Trim();
        if (!trimmed.All(c => IsSpoken(c, locale)))
        {
            return new MessageRejection(
                RejectionCode.InvalidCommand,
                $"Give only the words said aloud, in {locale}: no quotation marks, stage directions, numbers or markup.");
        }

        var sentences = Sentences(trimmed);
        if (trimmed.Length <= MaxCharacters && sentences <= MaxSentences && SpeechTiming.NaturalSeconds(trimmed, locale) <= MaxSeconds)
        {
            return null;
        }

        return new MessageRejection(
            RejectionCode.TooLong,
            $"Lines at the reception are one or two short sentences, at most {MaxCharacters} characters and {MaxSeconds} seconds long; " +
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

    private static bool IsSpoken(char c, string locale) => char.IsLetter(c)
        ? locale switch
        {
            "ar_EG" => c is >= '\u0600' and <= '\u06FF',
            "ru" => c is >= '\u0400' and <= '\u04FF',
            "zh_CN" => Han.Is(c),
            _ => c < '\u0250',
        }
        : Marks.Contains(c) || char.GetUnicodeCategory(c) is UnicodeCategory.SpaceSeparator or UnicodeCategory.NonSpacingMark;
}
