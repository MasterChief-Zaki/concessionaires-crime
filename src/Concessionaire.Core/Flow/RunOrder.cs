using System;

namespace Concessionaire.Core.Flow;

/// <summary>Where a player is in the game, from the main menu to the investigation.</summary>
public enum RunStep
{
    Menu,

    /// <summary>The reception, up to the head of the stair.</summary>
    Prologue,

    /// <summary>The study door, up to the card of the sealed house.</summary>
    Door,

    /// <summary>What to learn: the topic in the Campaign, the list of offline cases in the Tutorial.</summary>
    Topic,

    /// <summary>The walk from the street to the front door, while the case is being written.</summary>
    Arrival,

    /// <summary>The topic is chosen and its case is waited for on a card.</summary>
    Case,

    Investigation,
}

/// <summary>
/// The order of a new game: the prologue, the door, what to learn, the arrival at the house, its case, the
/// investigation. A case that is ready at once (the Tutorial's), or a card too weak to show the house's front, passes
/// the arrival over (<see cref="AfterTopic"/>). A saved case is continued at the investigation and passes none of the
/// steps before it.
/// </summary>
public static class RunOrder
{
    /// <summary>Where a new game begins.</summary>
    public const RunStep NewGame = RunStep.Prologue;

    /// <summary>The step after <paramref name="step"/>, once it is played to its end.</summary>
    public static RunStep Next(RunStep step) => step switch
    {
        RunStep.Menu => NewGame,
        RunStep.Prologue => RunStep.Door,
        RunStep.Door => RunStep.Topic,
        RunStep.Topic => RunStep.Arrival,
        RunStep.Arrival => RunStep.Case,
        RunStep.Case => RunStep.Investigation,
        _ => RunStep.Menu,
    };

    /// <summary>
    /// What follows a topic that is sent: the arrival, if there is a case to wait for and a house front to walk up to;
    /// otherwise the case itself.
    /// </summary>
    public static RunStep AfterTopic(bool caseReady, bool showsHouse) =>
        caseReady || !showsHouse ? RunStep.Case : RunStep.Arrival;

    /// <summary>Whether <paramref name="step"/> belongs to the prologue, and is passed over when it is skipped.</summary>
    public static bool IsPrologue(RunStep step) => step is RunStep.Prologue or RunStep.Door;

    /// <summary>Where a skipped prologue or arrival leads.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="step"/> cannot be skipped.</exception>
    public static RunStep Skip(RunStep step) => step switch
    {
        RunStep.Prologue or RunStep.Door => RunStep.Topic,
        RunStep.Arrival => RunStep.Case,
        _ => throw new ArgumentOutOfRangeException(nameof(step), step, "Only the prologue and the arrival can be skipped."),
    };

    /// <summary>
    /// The prologue can be skipped by a player who has finished it once, only while it plays or loads; the arrival by
    /// anyone.
    /// </summary>
    public static bool OffersSkip(RunStep step, bool finishedOnce) =>
        step == RunStep.Arrival || (finishedOnce && IsPrologue(step));
}
