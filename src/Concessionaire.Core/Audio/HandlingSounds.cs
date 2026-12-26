using System;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;

namespace Concessionaire.Core.Audio;

/// <summary>The sound of picking something up or working it.</summary>
public enum HandlingSound
{
    Paper,
    Book,
    Lid,
    Metal,
    Glass,
    Cloth,
    Receiver,
}

/// <summary>Which sound an object makes.</summary>
public static class HandlingSounds
{
    /// <summary>A puzzle's prop as it is examined: a stack of books, a gramophone, a small suitcase, a telephone.</summary>
    public static HandlingSound ForPuzzle(PuzzleType type) => type switch
    {
        PuzzleType.Document => HandlingSound.Book,
        PuzzleType.Sequence => HandlingSound.Metal,
        PuzzleType.Match => HandlingSound.Lid,
        PuzzleType.Contradiction => HandlingSound.Receiver,
        _ => HandlingSound.Paper,
    };

    /// <summary>
    /// A piece of evidence as it comes to hand, by its model: <c>ev_cigarette_case.glb</c> is metal, a register is a
    /// book, a thread is cloth. Most evidence is a sheet of paper, and so is anything unknown.
    /// </summary>
    public static HandlingSound ForEvidence(string? model)
    {
        var name = model ?? string.Empty;
        return Has(name, "case") || Has(name, "earring") ? HandlingSound.Metal
            : Has(name, "glass") || Has(name, "coupe") ? HandlingSound.Glass
            : Has(name, "ledger") || Has(name, "register") ? HandlingSound.Book
            : Has(name, "thread") ? HandlingSound.Cloth
            : HandlingSound.Paper;
    }

    /// <summary>
    /// Finding a detail, by how it was worked: unfolding is the object's own sound again (paper opens, a case clicks);
    /// turning it, the lamp and the mirror are silent.
    /// </summary>
    public static HandlingSound? ForDetail(string? model, InspectionAction action) =>
        action == InspectionAction.Unfold ? ForEvidence(model) : null;

    private static bool Has(string name, string word) => name.Contains(word, StringComparison.OrdinalIgnoreCase);
}
