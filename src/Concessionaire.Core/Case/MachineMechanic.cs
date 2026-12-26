using System;
using System.Collections.Generic;
using System.Linq;

namespace Concessionaire.Core.Case;

/// <summary>One thing the player sets or forecasts on a machine, and the ready values it can take.</summary>
public sealed record MachineMark(string Id, IReadOnlyList<string> Values);

/// <summary>
/// A machine: the player marks a forecast, the machine shows what happens, and the player explains the difference. In
/// a <see cref="HandArrangement"/> the "parts" are the ids of its settings and marks, the "places" their values. What
/// the machine does is always calculated here (<see cref="Shows"/>); an arrangement is accepted when its forecast is
/// what the machine shows, which nothing in the game ever tells the player.
/// </summary>
public abstract class MachineMechanic : HandMechanic
{
    /// <summary>The key under which an arrangement tells the judge that the machine has been run.</summary>
    public const string Ran = "ran";

    public override bool OneCardAPlace => false;

    /// <summary>Calculated, unless the machine says otherwise.</summary>
    public override bool KeyIsWritten => false;

    public override string KeySchema => string.Empty;

    /// <summary>The one idea this machine teaches. The case writer may offer it for no other.</summary>
    public abstract string Understands { get; }

    /// <summary>What the writer adds for this machine, after the rule of when to offer it.</summary>
    protected abstract string Writing { get; }

    /// <summary>What the judge should know of it, and where its three hints lead.</summary>
    protected abstract string Judging { get; }

    public sealed override string WriterRule =>
        $"Mechanic '{Id}' is a machine: the learner marks a forecast, runs it and explains the difference. " +
        $"Offer it only when the slot's idea itself is this: {Understands} The same subject is not enough; for any other idea leave hand out. " +
        Writing;

    public sealed override string JudgeRule =>
        "Before answering, the learner could mark a forecast, run a machine and compare the two; the question is about a new situation the machine never showed. " +
        "The forecast proves nothing, right or wrong: judge the written answer. A result stated without a reason is at most 'partial'. " +
        "An answer that only repeats a text from <shown_to_learner> is at most 'partial'. " +
        $"The machine teaches this: {Understands} " + Judging +
        (KeyIsWritten
            ? "The key was written by a model and may be wrong. If the answer gives a sound reason against it, the verdict is 'correct' and keyWrong is true; otherwise keyWrong is false. "
            : "The key is calculated and right, so keyWrong is always false. ") +
        "Never quote the key in the feedback or hint. ";

    public override string SolverRule =>
        $"This hand has no cards. Give one placement with the card 'turn': place 'yes' if its question is rightly answered by this idea and needs it, and the answer given is true; otherwise 'no'. The idea: {Understands} ";

    /// <summary>What the player sets before running it, such as a pivot's place.</summary>
    public virtual IReadOnlyList<MachineMark> Settings(PuzzleHand hand) => [];

    /// <summary>What the player forecasts.</summary>
    public abstract IReadOnlyList<MachineMark> Marks(PuzzleHand hand);

    /// <summary>What the machine shows with these settings: a value for each mark.</summary>
    public abstract IReadOnlyDictionary<string, string> Shows(PuzzleHand hand, HandArrangement arrangement);

    /// <summary>How the machine stands before the player touches it.</summary>
    public virtual HandArrangement Start(PuzzleHand hand) => HandArrangement.Empty;

    public override int PartCount(bool easier) => 0;

    public override int MaxAccepted(bool easier) => 1;

    public override IReadOnlyList<string> Places(PuzzleHand hand) =>
        Settings(hand).Concat(Marks(hand)).SelectMany(m => m.Values).Distinct(StringComparer.Ordinal).ToList();

    /// <summary>Whether a forecast is marked: until then the handle is latched.</summary>
    public override bool IsComplete(PuzzleHand hand, HandArrangement arrangement)
    {
        ArgumentNullException.ThrowIfNull(arrangement);
        return Settings(hand).Concat(Marks(hand)).All(m => arrangement.Places.TryGetValue(m.Id, out var value) && m.Values.Contains(value));
    }

    public override bool Accepts(PuzzleHand hand, HandArrangement arrangement)
    {
        if (!IsComplete(hand, arrangement))
        {
            return false;
        }

        var shown = Shows(hand, arrangement);
        return Marks(hand).All(m => arrangement.Places[m.Id] == shown[m.Id]);
    }

    public override IEnumerable<HandArrangement> Arrangements(PuzzleHand hand)
    {
        IEnumerable<IReadOnlyList<(string, string)>> all = [[]];
        foreach (var mark in Settings(hand).Concat(Marks(hand)))
        {
            all = all.SelectMany(a => mark.Values.Select(v => (IReadOnlyList<(string, string)>)[.. a, (mark.Id, v)]));
        }

        return all.Select(HandArrangement.Of).Where(a => IsComplete(hand, a));
    }

    public override IEnumerable<string> KeyFaults(PuzzleHand hand, bool easier)
    {
        ArgumentNullException.ThrowIfNull(hand);
        if (hand.Easier != easier)
        {
            yield return $"easier must be {(easier ? "true" : "false")} here.";
        }
    }

    /// <summary>The checking call sees a machine without cards by its question and answer.</summary>
    public override string SolverData(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return $"turn: <turn>{PromptText.Quote(hand.Turn)}</turn>\nanswer: <answer>{PromptText.Quote(hand.TurnAnswer)}</answer>\n";
    }

    public override bool AgreesWith(PuzzleHand hand, HandArrangement solution)
    {
        ArgumentNullException.ThrowIfNull(solution);
        return solution.Places.GetValueOrDefault("turn") == "yes";
    }

    public sealed override string Describe(PuzzleHand hand, HandArrangement arrangement)
    {
        ArgumentNullException.ThrowIfNull(arrangement);
        return (IsComplete(hand, arrangement) ? "Forecast: " + Say(hand, arrangement) : "The learner has marked no forecast")
            + (arrangement.Places.ContainsKey(Ran) ? "; the machine has been run" : "; the machine has not been run")
            + Beside(arrangement) + ".";
    }

    /// <summary>A complete arrangement in words.</summary>
    protected abstract string Say(PuzzleHand hand, HandArrangement arrangement);

    /// <summary>Anything else the player did on the machine.</summary>
    protected virtual string Beside(HandArrangement arrangement) => string.Empty;
}
