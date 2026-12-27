using System.Collections.Generic;
using System.Linq;

namespace Concessionaire.Core.Case;

/// <summary>What can be told, in any language, of the two texts a model writes for a machine whose results are calculated.</summary>
internal static class TurnChecks
{
    /// <summary>The Latin, Arabic and full-width question marks.</summary>
    private static readonly char[] QuestionMarks = ['?', '؟', '？'];

    /// <summary>The turn must ask something, and its answer must be more than the turn said again.</summary>
    public static IEnumerable<string> Faults(PuzzleHand hand)
    {
        if (string.IsNullOrWhiteSpace(hand.Turn) || string.IsNullOrWhiteSpace(hand.TurnAnswer))
        {
            // Named by HandChecks.
            yield break;
        }

        if (!hand.Turn.Any(QuestionMarks.Contains))
        {
            yield return "The turn asks nothing: it must end in a question.";
        }

        if (HandChecks.Holds(hand.TurnAnswer, hand.Turn))
        {
            yield return "The turnAnswer only repeats the turn: it must answer it and say why.";
        }
    }
}
