using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Concessionaire.Core.Case;

/// <summary>A square of the knight's board, counted from the top row and the left column.</summary>
public readonly record struct BoardSquare(int Row, int Column)
{
    /// <summary>The corners are ivory, and neighbours differ.</summary>
    public bool IsIvory => (Row + Column) % 2 == 0;
}

/// <summary>
/// The Knight's Errand: on a board of five by five the player forecasts the colour the knight stands on after some
/// jumps, then makes them. Then he is sent home in exactly three, or the tag "cannot be done" is hung.
/// </summary>
public sealed class KnightMechanic : MachineMechanic
{
    public const int BoardSize = 5;
    public const int ErrandJumps = 3;
    public const string Ivory = "ivory";
    public const string Green = "green";

    /// <summary>The key under which an arrangement says that the tag hangs.</summary>
    public const string Tag = "tag";

    public static readonly BoardSquare Home = new(4, 2);

    private static readonly string[] Colours = [Ivory, Green];

    public override string Id => "knight";

    public override string Understands =>
        "something that switches between two states at every step cannot be back after an odd number of steps, which proves that some things can never be done, however long one tries.";

    protected override string Writing =>
        "The game writes the board and the knight: parts is an empty list. Write only the turn and the turnAnswer: " +
        "a new situation in which something changes sides at every step and which asks whether it can be done, and for the proof. " +
        "A knight that visits all 25 squares once and jumps home is one such situation. ";

    protected override string Judging =>
        "The knight's square changes colour at every jump. " +
        "Hint 1 points at the row of counters, hint 2 asks what changes at every jump, hint 3 starts the proof from whether the number of steps is odd, without its end. ";

    /// <summary>How many jumps the player makes before the errand.</summary>
    public static int Jumps(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return hand.Easier ? 4 : 5;
    }

    /// <summary>The squares a knight can jump to.</summary>
    public static IReadOnlyList<BoardSquare> JumpsFrom(BoardSquare square) =>
        (from row in Enumerable.Range(0, BoardSize)
         from column in Enumerable.Range(0, BoardSize)
         where Math.Abs(row - square.Row) * Math.Abs(column - square.Column) == 2
         select new BoardSquare(row, column)).ToList();

    public override IReadOnlyList<MachineMark> Marks(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        int[] asked = hand.Easier ? [2, 3, 4] : [5];
        return asked.Select(n => new MachineMark(n.ToString(CultureInfo.InvariantCulture), Colours)).ToList();
    }

    /// <summary>Every square the knight can reach in that many jumps is walked; they are all of one colour.</summary>
    public override IReadOnlyDictionary<string, string> Shows(PuzzleHand hand, HandArrangement arrangement) =>
        Marks(hand).ToDictionary(
            m => m.Id,
            m => Reach(int.Parse(m.Id, CultureInfo.InvariantCulture)).Select(s => s.IsIvory).Distinct().Single() ? Ivory : Green,
            StringComparer.Ordinal);

    public override string DescribeKey(PuzzleHand hand) =>
        string.Join("; ", Shows(hand, HandArrangement.Empty).Select(s => $"after {s.Key} jumps the knight stands on {s.Value}"))
        + $"; he starts on {ColourOf(Home)} and cannot be home in exactly {ErrandJumps} jumps";

    public static string ColourOf(BoardSquare square) => square.IsIvory ? Ivory : Green;

    protected override string Say(PuzzleHand hand, HandArrangement arrangement) =>
        string.Join(", ", Marks(hand).Select(m => $"{arrangement.Places[m.Id]} after {m.Id} jumps"));

    protected override string Beside(HandArrangement arrangement) =>
        arrangement.Places.ContainsKey(Tag) ? $"; on the errand of coming home in exactly {ErrandJumps} jumps the learner hung the tag 'cannot be done'" : string.Empty;

    private static IReadOnlyCollection<BoardSquare> Reach(int jumps)
    {
        var squares = new HashSet<BoardSquare> { Home };
        for (var i = 0; i < jumps; i++)
        {
            squares = squares.SelectMany(JumpsFrom).ToHashSet();
        }

        return squares;
    }
}
