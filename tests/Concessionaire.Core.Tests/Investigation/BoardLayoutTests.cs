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

    [Fact]
    public void A_full_board_swaps_without_overlap_and_reuses_vacancies()
    {
        var board = new BoardLayout();
        var ids = Enumerable.Range(0, 25).Select(BoardLayout.Line).ToArray();
        foreach (var id in ids)
        {
            board.Pin(id);
        }

        Assert.False(board.Move(ids[0], -1));
        Assert.False(board.Move(ids[1], board.Rows * BoardLayout.Columns));
        Assert.False(board.Move("missing", 2));
        Assert.True(board.Move(ids[0], 24));
        Assert.Equal(ids[24], board.At(0));
        Assert.True(board.Move(ids[0], 27));
        Assert.Equal(24, board.Pin("new"));
        Assert.Equal(27, board.Pin(ids[0]));
        Assert.Equal(25, ids.Select(board.Cell).Distinct().Count());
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
        board.Move(clue, 10);
        board.ToggleContradiction(person, clue);
        board.Tie(clue, line);
        var back = SaveJson.Deserialize(SaveJson.Serialize(save with
        {
            Pins = board.Pins(true),
            ExtraPins = board.Pins(false),
            Links = board.Links,
        })).Game!;
        var restored = BoardLayout.Restore(found, [person, line], back.Pins, back.ExtraPins, back.Links);
        Assert.Equal(10, restored.Cell(clue));
        Assert.Equal(board.Cell(person), restored.Cell(person));
        Assert.Equal(board.Cell(line), restored.Cell(line));
        Assert.Equal(board.Links, restored.Links);
        var missing = BoardLayout.Restore(found, [person], back.Pins, back.ExtraPins, back.Links);
        Assert.Equal(-1, missing.Cell(line));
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
        Assert.Equal(3, new[] { a, b, c }.Select(board.Cell).Distinct().Count());
        Assert.Equal(5, board.Cell(a));
        Assert.Equal(-1, board.Cell(gone));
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
