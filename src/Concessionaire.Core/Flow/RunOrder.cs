using System;
using Concessionaire.Core.Save;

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

    /// <summary>The topic is chosen and its case is being written. A scene that covers this wait goes here.</summary>
    Case,

    Investigation,
}

/// <summary>
/// The order of a run, the same in the Campaign and the Tutorial: the prologue, the door, what to learn, its case, the
/// investigation. A saved case is continued at the investigation and passes none of the steps before it.
/// </summary>
public static class RunOrder
{
    /// <summary>Where a new game begins.</summary>
    public const RunStep NewGame = RunStep.Prologue;

    /// <summary>Where a saved case is continued.</summary>
    public const RunStep Continued = RunStep.Investigation;

    /// <summary>The step after <paramref name="step"/>, once it is played to its end.</summary>
    public static RunStep Next(RunStep step) => step switch
    {
        RunStep.Menu => NewGame,
        RunStep.Prologue => RunStep.Door,
        RunStep.Door => RunStep.Topic,
        RunStep.Topic => RunStep.Case,
        RunStep.Case => RunStep.Investigation,
        _ => RunStep.Menu,
    };

    /// <summary>Back from <paramref name="step"/>: a case being written is given up for its topic, anything else for the menu.</summary>
    public static RunStep Back(RunStep step) => step == RunStep.Case ? RunStep.Topic : RunStep.Menu;

    /// <summary>Whether <paramref name="step"/> belongs to the prologue, and is passed over when it is skipped.</summary>
    public static bool IsPrologue(RunStep step) => step is RunStep.Prologue or RunStep.Door;

    /// <summary>Where a skipped prologue leads.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="step"/> is not part of the prologue.</exception>
    public static RunStep Skip(RunStep step) => IsPrologue(step)
        ? RunStep.Topic
        : throw new ArgumentOutOfRangeException(nameof(step), step, "Only the prologue can be skipped.");

    /// <summary>The skip is there for a player who has finished the prologue once, and only while it plays or loads.</summary>
    public static bool OffersSkip(RunStep step, bool finishedOnce) => finishedOnce && IsPrologue(step);

    /// <summary>
    /// Whether the model must answer before <paramref name="step"/> begins: in the Campaign before the prologue, so
    /// nobody plays it only to learn that no case can be written, and again before the case. The Tutorial needs none.
    /// </summary>
    public static bool ChecksModel(SaveMode mode, RunStep step) =>
        mode == SaveMode.Campaign && step is (RunStep.Prologue or RunStep.Case);
}
