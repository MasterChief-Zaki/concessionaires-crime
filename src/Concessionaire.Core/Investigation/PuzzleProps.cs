using System;
using Concessionaire.Core.Case;

namespace Concessionaire.Core.Investigation;

/// <summary>The object from the prop kit that marks a puzzle in the house, by the kind of puzzle it holds.</summary>
public static class PuzzleProps
{
    /// <summary>The scene of the kit's prop called <paramref name="name"/>.</summary>
    public static string Named(string name) => $"res://art/props/{name}/{name}.tscn";

    /// <summary>The prop scene (a <c>res://</c> path) for a <paramref name="type"/> of puzzle.</summary>
    public static string Scene(PuzzleType type) => type switch
    {
        // A cloth-bound ledger: a page to read.
        PuzzleType.Document => "res://art/props/book_stack/book_stack.tscn",

        // The gramophone and its records: things that come in order.
        PuzzleType.Sequence => "res://art/props/gramophone/gramophone.tscn",

        // A suitcase with its labels: things to pair up.
        PuzzleType.Match => "res://art/props/suitcase_small/suitcase_small.tscn",

        // The telephone: what was said against what was done.
        PuzzleType.Contradiction => "res://art/props/rotary_telephone/rotary_telephone.tscn",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown puzzle type."),
    };
}
