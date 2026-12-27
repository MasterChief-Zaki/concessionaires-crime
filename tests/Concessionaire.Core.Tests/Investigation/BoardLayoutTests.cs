using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Save;
using Concessionaire.Core.Tests.Save;
using Xunit;
using CaseSamples = Concessionaire.Core.Tests.Case.CaseSamples;

namespace Concessionaire.Core.Tests.Investigation;

public class BoardLayoutTests
{
    private static readonly string[] Suspects = ["gamal", "samir"];

    private readonly CaseTemplate _template = CaseSamples.Template();

    [Fact]
    public void Strings_are_undirected_and_only_join_distinct_pins()
    {
        var board = new BoardLayout();
        board.Pin("a");
        board.Pin("b");
        Assert.False(board.Tie("a", "a"));
        Assert.False(board.ToggleContradiction("a", "absent"));
        Assert.True(board.Tie("a", "b"));
        Assert.False(board.Tie("b", "a", true));
        Assert.False(Assert.Single(board.Links).Contradiction);
        Assert.True(board.ToggleContradiction("b", "a"));
        Assert.True(Assert.Single(board.Links).Contradiction);
        Assert.True(board.ToggleContradiction("a", "b"));
        Assert.False(Assert.Single(board.Links).Contradiction);
        Assert.True(board.Cut("b", "a"));
        Assert.False(board.Cut("a", "b"));
        Assert.Empty(board.Links);
    }

    private static bool Hidden(BoardLayout board) => board.Stack.Any(a => board.Stack.Any(b => a != b
        && Math.Abs(board.Spot(a)!.Value.X - board.Spot(b)!.Value.X) < BoardLayout.NearX - 0.01f
        && Math.Abs(board.Spot(a)!.Value.Y - board.Spot(b)!.Value.Y) < BoardLayout.NearY - 0.01f));

    private static BoardLayout Full(out string[] ids)
    {
        var board = new BoardLayout();
        ids = Enumerable.Range(0, 25).Select(BoardLayout.Line).ToArray();
        foreach (var id in ids)
        {
            board.Pin(id);
        }

        return board;
    }

    [Fact]
    public void A_card_stays_exactly_where_it_is_put_and_comes_to_the_front()
    {
        var board = new BoardLayout();
        board.Pin("a");
        board.Pin("b");
        Assert.False(board.Move("missing", new BoardSpot(1, 1)));
        Assert.True(board.Move("a", new BoardSpot(1.37f, 1.62f)));
        Assert.Equal(new BoardSpot(1.37f, 1.62f), board.Spot("a"));
        Assert.Equal(["b", "a"], board.Stack);
        board.Raise("b");
        Assert.Equal(["a", "b"], board.Stack);
        Assert.Equal((1, 2), (board.Number("a"), board.Number("b")));
        // A little overlap is the player's business.
        board.Move("a", new BoardSpot(1.8f, 0.1f));
        Assert.Equal(new BoardSpot(1.8f, 0.1f), board.Spot("a"));
    }

    [Theory]
    [InlineData(-5, -5)]
    [InlineData(99, 99)]
    [InlineData(float.NaN, float.PositiveInfinity)]
    public void No_card_leaves_the_board(float x, float y)
    {
        var board = Full(out var ids);
        var rows = board.Rows;
        board.Move(ids[7], new BoardSpot(x, y));
        var spot = board.Spot(ids[7])!.Value;
        Assert.InRange(spot.X, 0, BoardLayout.Columns - 1);
        Assert.InRange(spot.Y, 0, rows - 1);
        Assert.False(Hidden(board));
    }

    [Fact]
    public void A_card_dropped_on_another_comes_to_rest_beside_it()
    {
        var board = new BoardLayout();
        board.Pin("a");
        board.Pin("b");
        board.Move("a", new BoardSpot(1.5f, 1));
        board.Move("b", new BoardSpot(1.6f, 1.6f));
        Assert.Equal(new BoardSpot(1.5f, 1), board.Spot("a"));
        Assert.Equal(1.6f, board.Spot("b")!.Value.X, 3);
        Assert.Equal(1 + BoardLayout.NearY, board.Spot("b")!.Value.Y, 3);
    }

    [Fact]
    public void However_the_cards_are_thrown_none_is_hidden_and_the_keys_reach_them_all()
    {
        var random = new Random(7);
        for (var round = 0; round < 40; round++)
        {
            var board = Full(out var ids);
            for (var i = 0; i < 40; i++)
            {
                board.Move(ids[random.Next(ids.Length)], new BoardSpot(random.NextSingle() * 3, random.NextSingle() * 7));
            }

            Assert.False(Hidden(board));
            board.Pin("new");
            Assert.False(Hidden(board));
            var seen = new HashSet<string> { ids[0] };
            var next = new Queue<string>(seen);
            while (next.TryDequeue(out var id))
            {
                foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    if (board.Toward(id, dx, dy) is { } other && seen.Add(other))
                    {
                        next.Enqueue(other);
                    }
                }
            }

            Assert.Equal(26, seen.Count);
        }
    }

    [Fact]
    public void Keys_go_to_the_nearest_card_that_way()
    {
        var board = new BoardLayout();
        foreach (var (id, x, y) in new[] { ("a", 0f, 0f), ("b", 1.2f, 0.3f), ("c", 3f, 0f), ("d", 0.3f, 1.6f) })
        {
            board.Pin(id);
            board.Move(id, new BoardSpot(x, y));
        }

        Assert.Equal("b", board.Toward("a", 1, 0));
        Assert.Equal("c", board.Toward("b", 1, 0));
        Assert.Equal("d", board.Toward("a", 0, 1));
        Assert.Equal("a", board.Toward("d", 0, -1));
        Assert.Null(board.Toward("a", -1, 0));
        Assert.Null(board.Toward("a", 0, -1));
        Assert.Null(board.Toward("missing", 1, 0));
    }

    [Fact]
    public void New_cards_take_the_first_tidy_place_that_is_free()
    {
        var board = Full(out var ids);
        Assert.Equal(new BoardSpot(0, 6), board.Spot(ids[24]));
        board.Move(ids[5], new BoardSpot(2.5f, 7));
        Assert.Equal(new BoardSpot(1, 1), board.Pin("new"));
        Assert.Equal(26, board.Number("new"));
        Assert.Equal(new BoardSpot(1, 1), board.Pin("new"));
    }

    [Fact]
    public void A_save_keeps_the_players_arrangement_and_drops_dangling_ends()
    {
        var save = SaveSamples.TutorialGame();
        var found = save.Progress.EvidenceFound;
        var clue = BoardLayout.Clue(found[0]);
        var person = BoardLayout.Person("gamal");
        var line = BoardLayout.Line(0);
        var board = BoardLayout.Restore(found, [], save.Pins, [], []);
        board.Pin(person);
        board.Pin(line);
        board.Move(clue, new BoardSpot(2.35f, 1.45f));
        board.ToggleContradiction(person, clue);
        board.Tie(clue, line);
        var back = SaveJson.Deserialize(SaveJson.Serialize(save with
        {
            Pins = board.Pins(true),
            ExtraPins = board.Pins(false),
            Links = board.Links,
        })).Game!;
        var restored = BoardLayout.Restore(found, [person, line], back.Pins, back.ExtraPins, back.Links);
        Assert.Equal(new BoardSpot(2.35f, 1.45f), restored.Spot(clue));
        foreach (var id in new[] { clue, person, line })
        {
            Assert.Equal(board.Spot(id), restored.Spot(id));
            Assert.Equal(board.Number(id), restored.Number(id));
        }

        Assert.Equal(board.Links, restored.Links);
        var missing = BoardLayout.Restore(found, [person], back.Pins, back.ExtraPins, back.Links);
        Assert.Null(missing.Spot(line));
        Assert.True(Assert.Single(missing.Links).Contradiction);
    }

    [Fact]
    public void Restore_ignores_repeats_lost_clues_and_bad_places()
    {
        BoardPin[] pins = [new("a", 5, 0), new("a", 1, 1), new("gone", 2, 0), new("b", 1, 1), new("c", float.NaN, 1e9f)];
        var (a, b, c, gone) = (BoardLayout.Clue("a"), BoardLayout.Clue("b"), BoardLayout.Clue("c"), BoardLayout.Clue("gone"));
        BoardLink[] links = [new(a, b, false), new(b, a, true), new(a, a, false), new(a, gone, false)];
        var board = BoardLayout.Restore(["a", "a", "b", "c"], [], pins, [], links);
        Assert.Equal(3, board.Pins(true).Count);
        Assert.False(Hidden(board));
        Assert.Equal(new BoardSpot(1, 1), board.Spot(a));
        Assert.Equal([1, 2, 3], new[] { a, b, c }.Select(board.Number).Order());
        Assert.Null(board.Spot(gone));
        Assert.Equal(new BoardLink(a, b, false), Assert.Single(board.Links));
    }

    [Fact]
    public void Empty_board_has_a_column_per_suspect_then_other()
    {
        var columns = BoardLayout.Arrange([], Suspects, _template.Slots);

        Assert.Equal(["gamal", "samir", null], columns.Select(c => c.SuspectId));
        Assert.All(columns, c => Assert.Empty(c.Cards));
    }

    [Fact]
    public void Each_piece_is_pinned_under_the_suspect_it_implicates_in_found_order()
    {
        EvidenceEntry[] found =
        [
            Entry("gamal-5", "gamal", null, "slot5"),
            Entry("gamal-1", "samir", null, "slot1"),
            Entry("gamal-2", "gamal", null, "slot2"),
        ];

        var columns = BoardLayout.Arrange(found, Suspects, _template.Slots);

        Assert.Equal(["gamal-5", "gamal-2"], columns[0].Cards.Select(c => c.Entry.EvidenceId));
        Assert.Equal(["gamal-1"], columns[1].Cards.Select(c => c.Entry.EvidenceId));
        Assert.Empty(columns[2].Cards);
    }

    [Fact]
    public void Pieces_implicating_nobody_or_someone_else_go_under_other()
    {
        EvidenceEntry[] found =
        [
            Entry("gamal-4", null, "gamal-1", "slot4"),
            Entry("earring", "nawal", null, "slot6"),
        ];

        var columns = BoardLayout.Arrange(found, Suspects, _template.Slots);

        Assert.Equal(["gamal-4", "earring"], columns[2].Cards.Select(c => c.Entry.EvidenceId));
    }

    [Fact]
    public void A_piece_is_cleared_only_once_the_piece_that_explains_it_is_found()
    {
        var accusing = Entry("gamal-1", "samir", null, "slot1");
        var clearing = Entry("gamal-4", null, "gamal-1", "slot4");

        var before = BoardLayout.Arrange([accusing], Suspects, _template.Slots);
        var after = BoardLayout.Arrange([accusing, clearing], Suspects, _template.Slots);

        Assert.False(Assert.Single(before[1].Cards).Cleared);
        var cleared = Assert.Single(after[1].Cards);
        Assert.True(cleared.Cleared);
        Assert.Equal("gamal-4", cleared.ClearedBy);
        Assert.False(Assert.Single(after[2].Cards).Cleared);
    }

    [Fact]
    public void Each_card_names_its_slot_by_number_and_room()
    {
        var columns = BoardLayout.Arrange([Entry("gamal-4", null, "gamal-1", "slot4")], Suspects, _template.Slots);

        var card = Assert.Single(columns[2].Cards);
        Assert.Equal(4, card.SlotNumber);
        Assert.Equal(_template.Slots[3].RoomId, card.RoomId);
    }

    private static EvidenceEntry Entry(string id, string? implicates, string? clears, string slotId) =>
        new(id, $"[PLACEHOLDER case.evidence.{id}]", implicates, clears, slotId);
}
