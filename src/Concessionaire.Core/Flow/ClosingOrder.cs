using System;

namespace Concessionaire.Core.Flow;

/// <summary>The steps between the accusation and the menu.</summary>
public enum ClosingStep
{
    /// <summary>The case told as a chapter, up to its page with the report.</summary>
    Chapter,

    /// <summary>The verdict and the truth.</summary>
    Verdict,

    /// <summary>What was learnt: a page of the chapter, or a sheet after the verdict.</summary>
    Report,

    /// <summary>The walk through the annex.</summary>
    Annex,

    Menu,
}

/// <summary>
/// The order of the closing steps, the same for the Campaign and the Tutorial. Only the name decides it, never how well
/// it was explained: <c>nameIsRight</c> is <see cref="ClosedCase.NameIsRight"/>.
/// </summary>
public static class ClosingOrder
{
    public static ClosingStep First(bool nameIsRight) => nameIsRight ? ClosingStep.Chapter : ClosingStep.Verdict;

    /// <summary>The step after <paramref name="step"/>; the menu has none and stays.</summary>
    /// <exception cref="ArgumentOutOfRangeException">This order does not pass <paramref name="step"/>.</exception>
    public static ClosingStep Next(ClosingStep step, bool nameIsRight) => (step, nameIsRight) switch
    {
        (ClosingStep.Menu, _) => ClosingStep.Menu,
        (ClosingStep.Chapter, true) or (ClosingStep.Verdict, false) => ClosingStep.Report,
        (ClosingStep.Report, true) => ClosingStep.Menu,
        (ClosingStep.Report, false) => ClosingStep.Annex,
        (ClosingStep.Annex, false) => ClosingStep.Menu,
        _ => throw new ArgumentOutOfRangeException(nameof(step), step, "The closing does not pass this step."),
    };

    /// <summary>
    /// Whether a player who has come to <paramref name="step"/> has seen the closing through, so that nothing of the case
    /// is kept to go on with: a right name with its report shown, a wrong one only back at the menu.
    /// </summary>
    public static bool IsReached(ClosingStep step, bool nameIsRight) =>
        step == ClosingStep.Menu || (nameIsRight && step == ClosingStep.Report);
}
