using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Concessionaire.Core.Agents;

namespace Concessionaire.Core.Case;

/// <summary>
/// The Notched Cards: six cases, and a rod for each test of a definition. The player marks the cards that will drop,
/// then lifts the rods: a card that meets every test drops, the rest hang on the rods of the tests they fail.
/// </summary>
public sealed class RodsMechanic : MachineMechanic
{
    public const int MaxTest = 32;

    /// <summary>The card meets every test.</summary>
    public const string Drops = "drops";

    /// <summary>A rod holds the card.</summary>
    public const string Hangs = "hangs";

    private static readonly string[] Values = [Hangs, Drops];

    public override string Id => "rods";

    public override bool KeyIsWritten => true;

    public override string Understands => "something counts only when it meets every test of a definition; the best-known test alone is not enough.";

    public override string KeySchema => """
        "tests":{"type":"array","items":{"type":"string"}},
        "grid":{"type":"array","items":{"type":"object","properties":{"part":{"type":"string"},"passes":{"type":"array","items":{"type":"boolean"}}},"required":["part","passes"]}}
        """;

    public override string SolverRule =>
        "Give every card the numbers of the tests it fails, without spaces, as its place: '2', '13', or '0' when it passes them all. ";

    protected override string Writing =>
        $"tests holds the definition's tests, each a question of at most {MaxTest} characters that is answered yes when it is met, the best-known one first: 3 in the original hand, 2 in the remedial. " +
        "The parts are cases, 6 in the original and 4 in the remedial, named as things or events and never as judgements. " +
        "Here the clue is read beside its card from the start: it gives the plain facts needed to judge the case, and never repeats a test or says whether it is met. " +
        "grid has one entry per part with passes, one true or false for each test in order. " +
        "1 to 3 cases pass every test (1 or 2 in the remedial), and each test is the only one that some case fails. Use no case on which experts disagree. " +
        "The turn changes one fact of one case and asks what changes and why. ";

    protected override string Judging =>
        "Hint 1 points at a card that hung, hint 2 asks which rod held it, hint 3 says what the case has and that something is still missing, without naming it. ";

    public override int PartCount(bool easier) => easier ? 4 : 6;

    /// <summary>The numbers, from 0, of the tests the case fails.</summary>
    public static IReadOnlyList<int> Failed(PuzzleHand hand, string partId)
    {
        ArgumentNullException.ThrowIfNull(hand);
        var passes = hand.Grid!.First(r => r.Part == partId).Passes;
        return Enumerable.Range(0, passes.Count).Where(i => !passes[i]).ToList();
    }

    public override IReadOnlyList<MachineMark> Marks(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return hand.Parts.Select(p => new MachineMark(p.Id, Values)).ToList();
    }

    /// <summary>Unmarked, every card is taken to hang.</summary>
    public override HandArrangement Start(PuzzleHand hand) => HandArrangement.Of(Marks(hand).Select(m => (m.Id, Hangs)));

    /// <summary>At least one card must be marked: a forecast in which nothing drops is no forecast.</summary>
    public override bool IsComplete(PuzzleHand hand, HandArrangement arrangement) =>
        base.IsComplete(hand, arrangement) && Marks(hand).Any(m => arrangement.Places[m.Id] == Drops);

    public override IReadOnlyDictionary<string, string> Shows(PuzzleHand hand, HandArrangement arrangement)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return hand.Parts.ToDictionary(p => p.Id, p => Failed(hand, p.Id).Count == 0 ? Drops : Hangs, StringComparer.Ordinal);
    }

    public override IEnumerable<string> KeyFaults(PuzzleHand hand, bool easier)
    {
        foreach (var fault in base.KeyFaults(hand, easier))
        {
            yield return fault;
        }

        var count = easier ? 2 : 3;
        var tests = hand.Tests ?? [];
        if (tests.Count != count || tests.Any(string.IsNullOrWhiteSpace))
        {
            yield return $"tests must hold exactly {count} questions.";
            yield break;
        }

        foreach (var test in tests)
        {
            if (test.Trim().Length > MaxTest)
            {
                yield return $"The test '{test}' has {test.Trim().Length} characters; the limit is {MaxTest}.";
            }

            foreach (var part in hand.Parts.Where(p => HandChecks.Holds(p.Clue, test) || HandChecks.Holds(p.Text, test)))
            {
                yield return $"Part '{part.Id}' repeats the test '{test}'. Give the facts and leave the judging to the learner.";
            }
        }

        if (tests.Select(PhraseLeakGuard.Normalise).Distinct(StringComparer.Ordinal).Count() != count)
        {
            yield return "Two tests are the same.";
        }

        var grid = hand.Grid ?? [];
        if (grid.Count != hand.Parts.Count || hand.Parts.Any(p => grid.Count(r => r?.Part == p.Id && r.Passes?.Count == count) != 1))
        {
            yield return $"grid needs exactly one entry for every part, each with {count} values in passes.";
            yield break;
        }

        var most = easier ? 2 : 3;
        var passing = grid.Count(r => r.Passes.All(p => p));
        if (passing < 1 || passing > most)
        {
            yield return $"{passing} cases pass every test; it must be 1 to {most}.";
        }

        for (var i = 0; i < count; i++)
        {
            if (!grid.Any(r => !r.Passes[i] && r.Passes.Count(p => !p) == 1))
            {
                yield return $"No case fails only the test '{tests[i]}'.";
            }
        }
    }

    public override string SolverData(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return string.Concat(hand.Tests!.Select((t, i) => $"Test {Number(i)}: <test>{PromptText.Quote(t)}</test>\n"))
            + string.Concat(hand.Parts.Select((p, i) => $"Facts of {(char)('a' + i)}: <facts>{PromptText.Quote(p.Clue)}</facts>\n"));
    }

    /// <summary>The whole grid must agree, not only which cards drop.</summary>
    public override bool AgreesWith(PuzzleHand hand, HandArrangement solution)
    {
        ArgumentNullException.ThrowIfNull(hand);
        ArgumentNullException.ThrowIfNull(solution);
        return hand.Parts.All(p =>
        {
            var failed = string.Concat(Failed(hand, p.Id).Select(Number));
            return solution.Places.GetValueOrDefault(p.Id) == (failed.Length == 0 ? "0" : failed);
        });
    }

    public override string DescribeKey(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return $"Tests: {string.Join("; ", hand.Tests!)}. " + string.Join("; ", hand.Parts.Select(p =>
        {
            var failed = Failed(hand, p.Id);
            return $"\"{p.Text}\" " + (failed.Count == 0 ? "meets every test" : "fails " + string.Join(" and ", failed.Select(i => $"\"{hand.Tests![i]}\"")));
        }));
    }

    protected override string Say(PuzzleHand hand, HandArrangement arrangement) =>
        "these meet every test: " + string.Join(", ", hand.Parts.Where(p => arrangement.Places[p.Id] == Drops).Select(p => p.Text));

    private static string Number(int index) => (index + 1).ToString(CultureInfo.InvariantCulture);
}
