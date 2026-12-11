using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Xunit;
using CaseSamples = Concessionaire.Core.Tests.Case.CaseSamples;

namespace Concessionaire.Core.Tests.Investigation;

public class BoardLayoutTests
{
    private static readonly string[] Suspects = ["gamal", "samir"];

    private readonly CaseTemplate _template = CaseSamples.Template();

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
