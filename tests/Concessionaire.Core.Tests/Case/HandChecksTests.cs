using System;
using System.Linq;
using Concessionaire.Core.Case;
using Xunit;

namespace Concessionaire.Core.Tests.Case;

public class HandChecksTests
{
    private static readonly PuzzleHand Hand = HandSamples.Original;

    [Fact]
    public void Sound_hands_have_no_faults()
    {
        Assert.Empty(HandChecks.Faults(Hand, easier: false));
        Assert.Empty(HandChecks.Faults(HandSamples.Easier, easier: true));
    }

    [Fact]
    public void Every_arrangement_is_searched()
    {
        var all = HandMechanics.Run.Arrangements(Hand).ToList();
        Assert.Equal(720, all.Select(a => a.Signature).Distinct().Count());
        Assert.Equal(HandSamples.Order(HandSamples.RightOrder).Signature, Assert.Single(all, a => HandMechanics.Run.Accepts(Hand, a)).Signature);
        Assert.Equal(24, HandMechanics.Run.Arrangements(HandSamples.Easier).Count());
    }

    [Fact]
    public void The_stray_on_a_shelf_or_an_unfilled_shelf_is_never_accepted()
    {
        Assert.False(HandMechanics.Run.Accepts(Hand, HandSamples.Order("light", "split", "sugar", "store", "soil")));
        Assert.False(HandMechanics.Run.Accepts(Hand, HandSamples.Order("light", "split", "sugar", "store")));
    }

    public static TheoryData<string, Func<PuzzleHand, PuzzleHand>> Broken => new()
    {
        { "no mechanic 'juggle'", h => h with { Mechanic = "juggle" } },
        { "exactly 6 parts", h => h with { Parts = [.. h.Parts.Take(5)] } },
        { "needs an id, a text and a clue", h => Change(h, 0, p => p with { Clue = " " }) },
        { "limit is 48", h => Change(h, 0, p => p with { Text = new string('a', 49) }) },
        { "limit is 110", h => Change(h, 0, p => p with { Clue = new string('a', 111) }) },
        { "limit is 140", h => h with { Turn = new string('a', 141) } },
        { "same id", h => Change(h, 0, p => p with { Id = "split" }) },
        { "same text", h => Change(h, 0, p => p with { Text = "water is SPLIT" }) },
        { "contains the text of part 'split'", h => Change(h, 0, p => p with { Clue = "Afterwards water is split." }) },
        { "needs a turn", h => h with { TurnAnswer = "" } },
        { "states its own answer", h => h with { Turn = "Say this: " + h.TurnAnswer } },
        { "stray must be", h => h with { Stray = null } },
        { "stray must be", h => h with { Stray = "nobody" } },
        { "must not appear in needs", h => h with { Needs = [.. h.Needs!, new("soil", "light")] } },
        { "name two parts", h => h with { Needs = [.. h.Needs!, new("grow", "rain")] } },
        { "at least 3", h => h with { Needs = [h.Needs![0], h.Needs[0], h.Needs[1]] } },
        { "in a circle", h => h with { Needs = [.. h.Needs!, new("light", "grow")] } },
        { "in a circle", h => h with { Needs = [.. h.Needs!, new("light", "light")] } },
        { "1 to 6", h => h with { Needs = [.. h.Needs!.Take(1), new("store", "light"), new("grow", "light")] } },
    };

    [Theory]
    [MemberData(nameof(Broken), DisableDiscoveryEnumeration = true)]
    public void Each_fault_is_named(string fault, Func<PuzzleHand, PuzzleHand> breakIt)
    {
        Assert.Contains(HandChecks.Faults(breakIt(Hand), easier: false), f => f.Contains(fault, StringComparison.Ordinal));
        Assert.Null(HandChecks.Playable(new PuzzleContent("p", "q", "a", []) { Hand = breakIt(Hand) }, easier: false));
    }

    [Fact]
    public void The_easier_hand_has_no_stray_and_exactly_one_order()
    {
        var easier = HandSamples.Easier;
        Assert.Contains("no stray", string.Join(' ', HandChecks.Faults(easier with { Stray = "light" }, easier: true)), StringComparison.Ordinal);
        var loose = easier with { Needs = [new("split", "light"), new("sugar", "light"), new("store", "light")] };
        Assert.Contains("exactly one", string.Join(' ', HandChecks.Faults(loose, easier: true)), StringComparison.Ordinal);
    }

    [Fact]
    public void A_clue_holding_another_cards_text_is_found_in_Chinese_too()
    {
        var hand = Change(Change(Hand, 0, p => p with { Text = "叶子接住光" }), 1, p => p with { Clue = "先要叶子接住光才行。" });
        Assert.Contains(HandChecks.Faults(hand, easier: false), f => f.Contains("part 'light'", StringComparison.Ordinal));
    }

    [Fact]
    public void A_case_keeps_its_hand_and_key_and_an_older_case_plays_as_paper()
    {
        var template = CaseSamples.Template();
        var c = CaseSamples.ValidCase(template);
        Assert.DoesNotContain("\"hand\"", CaseJson.Serialize(c), StringComparison.Ordinal);

        var i = HandSamples.SlotIndex(template);
        var slots = c.Slots.ToArray();
        slots[i] = slots[i] with { Original = slots[i].Original with { Hand = Hand } };
        var read = CaseJson.DeserializeCase(CaseJson.Serialize(c with { Slots = slots })).Slots[i];

        Assert.Equal(HandSamples.Node(Hand)!.ToJsonString(), HandSamples.Node(HandChecks.Playable(read.Original, easier: false))!.ToJsonString());
        Assert.Null(read.Remedial.Hand);
    }

    [Theory]
    [InlineData("Seeds are full of it.", true)]
    [InlineData("seeds are FULL of it", true)]
    [InlineData("Well, seeds are full of it.", true)]
    [InlineData("Seeds are full of it because the sugar built in the leaf ends up there.", false)]
    public void A_clue_said_back_is_a_repeat(string answer, bool repeat) =>
        Assert.Equal(repeat, new HandReport(HandArrangement.Empty, false, ["Seeds are full of it."]).IsRepeat(answer));

    private static PuzzleHand Change(PuzzleHand hand, int index, Func<HandPart, HandPart> change) =>
        hand with { Parts = [.. hand.Parts.Select((p, i) => i == index ? change(p) : p)] };
}
