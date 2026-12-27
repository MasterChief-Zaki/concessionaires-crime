using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;

namespace Concessionaire.Core.Tests.Case;

/// <summary>A sound original and easier hand of every other card puzzle, from the examples they were designed with.</summary>
internal static class CardHandSamples
{
    public static readonly PuzzleHand Trays = new(
        "trays",
        [
            new("whale", "Whale", "It must come up for air."),
            new("dolphin", "Dolphin", "Its young swim close beside her."),
            new("mouse", "Mouse", "A litter lies blind in the nest."),
            new("hen", "Hen", "Her young hatch."),
            new("lizard", "Lizard", "It lies on a warm stone all morning."),
        ],
        "A bat flies all night. Which tray does it belong in, and by what rule?",
        "With the dog, because a bat feeds its young on milk; flying does not matter.")
    {
        Shown = [new("Dog", "a", "a"), new("Camel", "a", "a"), new("Herring", "b", "b"), new("Shark", "b", "b")],
        Tray = [new("whale", "a"), new("dolphin", "a"), new("mouse", "a"), new("hen", "b"), new("lizard", "b")],
        Surface = [new("whale", "b"), new("dolphin", "b"), new("mouse", "a"), new("hen", "a"), new("lizard", "a")],
    };

    public static readonly PuzzleHand EasierTrays = Trays with
    {
        Parts = [Trays.Parts[0], Trays.Parts[2], new("frog", "Frog", "It lays its eggs in the pond."), new("carp", "Carp", "It breathes with gills.")],
        Tray = [new("whale", "a"), new("mouse", "a"), new("frog", "b"), new("carp", "b")],
        Surface = [new("whale", "b"), new("mouse", "a"), new("frog", "b"), new("carp", "b")],
    };

    public static readonly PuzzleHand Remove = new(
        "remove",
        [
            new("yeast", "Yeast", "It feeds on sugar and gives off gas."),
            new("flour", "Strong flour", "Kneaded, it makes a net that stretches."),
            new("water", "Water", "Dry powder does nothing at all."),
            new("warm", "A warm kitchen", "In a cellar the baker simply waits."),
            new("tin", "A loaf tin", "Round loaves are baked on the bare stone."),
        ],
        "The kitchen is cold and there is no tin. What becomes of the loaf, and why?",
        "It still rises, only later: the cold slows the yeast, and the tin gives nothing but a shape.")
    {
        About = "The loaf rises",
        Value = [new("yeast", "fails"), new("flour", "fails"), new("water", "fails"), new("warm", "weaker"), new("tin", "same")],
        Also = [new("flour", "weaker")],
    };

    public static readonly PuzzleHand EasierRemove = Remove with
    {
        Parts = [Remove.Parts[0], Remove.Parts[3], Remove.Parts[4]],
        Value = [new("yeast", "fails"), new("warm", "weaker"), new("tin", "same")],
        Also = [],
        Given = "yeast",
    };

    public static readonly PuzzleHand Sheets = new(
        "sheets",
        [
            new("meaning", "What the word means", "Cooks on both shores buy the same thing."),
            new("k", "Its k sound", "Say both words aloud and listen to the middle."),
            new("letters", "The letters it is written in", "Each shore reads in its own direction."),
            new("double", "The double s", "One tongue holds the sound longer."),
            new("the", "The article as its own word", "Nobody at the market hears two words any more."),
        ],
        "Why did the meaning last when the article did not?",
        "People went on buying the same sugar, so they needed the meaning; they did not know Arabic grammar, so the article stuck to the word.")
    {
        About = "as-sukkar becomes azúcar",
        Value = [new("meaning", "kept"), new("k", "kept"), new("letters", "changed"), new("double", "changed"), new("the", "gone")],
        Also = [new("the", "changed")],
    };

    public static readonly PuzzleHand EasierSheets = Sheets with
    {
        Parts = [Sheets.Parts[0], Sheets.Parts[2], Sheets.Parts[4]],
        Value = [new("meaning", "kept"), new("letters", "changed"), new("the", "gone")],
        Also = null,
        Given = "letters",
    };

    public static readonly PuzzleHand Slats = new(
        "slats",
        [
            new("mass", "A black hole has mass", "A star had to end to make it."),
            new("sucks", "It sucks in everything, near and far", "Whole stars have gone round one for ages."),
            new("sun", "If the Sun became one, Earth would be lost", "Think of what holds Earth on its path today."),
            new("light", "Nothing gets out from inside it", "Not even a lamp would show."),
            new("orbit", "Stars can circle one", "They have been watched doing it."),
        ],
        "Earth is squeezed into a black hole. Does the Moon fall? Say why.",
        "No: the mass is the same, so far away its pull is the same and the Moon keeps its path.")
    {
        BreakId = "sucks",
        Repairs =
        [
            new("equal", "Far away, it pulls like any equal mass", "Two weights alike pull alike."),
            new("never", "It pulls on nothing at all", "Gas falls in and glows."),
            new("only-light", "It pulls on light alone", "Dust falls in as well."),
        ],
        Fits = "equal",
        Falls = ["sun"],
    };

    public static readonly PuzzleHand EasierSlats = Slats with
    {
        Parts = [Slats.Parts[0], Slats.Parts[1], Slats.Parts[3], Slats.Parts[4]],
        Repairs = [.. Slats.Repairs!.Take(2)],
        Falls = [],
    };

    public static readonly PuzzleHand Own = new(
        "own",
        [],
        "Sealed plants are moved to a dark corner. What happens to air, sugar and growth?",
        "Without light no water is split, so no new air and no sugar are made, and growth stops when the store is used up.")
    {
        Uses = ["slot1", "slot2", "slot3"],
    };

    public static readonly PuzzleHand EasierOwn = Own with { Turn = "A lawn is covered with a board. What happens to it?", Uses = ["slot1", "slot2"] };

    public static readonly IReadOnlyList<(PuzzleHand Original, PuzzleHand Easier, int Ways, int EasierWays, int Accepted)> All =
    [
        (HandSamples.Original, HandSamples.Easier, 720, 24, 1),
        (Trays, EasierTrays, 32, 16, 1),
        (Remove, EasierRemove, 243, 9, 2),
        (Sheets, EasierSheets, 243, 9, 2),
        (Slats, EasierSlats, 240, 8, 1),
    ];

    /// <summary>The first arrangement the key accepts.</summary>
    public static HandArrangement Right(PuzzleHand hand)
    {
        var mechanic = HandMechanics.Find(hand.Mechanic)!;
        return mechanic.Arrangements(hand).First(a => mechanic.Accepts(hand, a));
    }
}
