using System;
using System.Linq;
using Concessionaire.Core.Case;
using Xunit;

namespace Concessionaire.Core.Tests.Case;

public class CaseValidatorTests
{
    private static readonly CaseTemplate Template = CaseSamples.Template();

    private static GeneratedCase Valid() => CaseSamples.ValidCase(Template);

    private static GeneratedCase WithSlot(GeneratedCase c, int index, Func<SlotContent, SlotContent> change)
    {
        var slots = c.Slots.ToList();
        slots[index] = change(slots[index]);
        return c with { Slots = slots };
    }

    private static GeneratedCase WithLine(GeneratedCase c, int index, Func<NpcTopicLine, NpcTopicLine> change)
    {
        var lines = c.NpcLines.ToList();
        lines[index] = change(lines[index]);
        return c with { NpcLines = lines };
    }

    [Fact]
    public void Valid_case_has_no_problems()
    {
        Assert.Empty(CaseValidator.Validate(Valid(), Template));
    }

    [Fact]
    public void Npc_answer_containing_a_reference_answer_is_NpcLineLeaksAnswer()
    {
        var c = WithLine(Valid(), 1, l => l with { Answer = "Well... the ANSWER for slot4 remedial, I suppose." });

        var problems = CaseValidator.Validate(c, Template);

        Assert.Contains(problems, p => p.Code == CaseProblemCode.NpcLineLeaksAnswer && p.Path.Contains("fouad"));
    }

    [Fact]
    public void Reference_answer_inside_its_prop_text_is_AnswerInPropText()
    {
        var c = WithSlot(Valid(), 2, s => s with { Remedial = s.Remedial with { PropText = "Ledger: «Answer for slot3 remedial»" } });

        var problems = CaseValidator.Validate(c, Template);

        Assert.Contains(problems, p => p.Code == CaseProblemCode.AnswerInPropText && p.Path == "slots[2].remedial");
    }

    [Fact]
    public void Reference_answer_inside_its_question_is_AnswerInQuestion()
    {
        var c = WithSlot(Valid(), 0, s => s with { Original = s.Original with { Question = "Is it the answer for slot1 original?" } });

        Assert.Contains(CaseValidator.Validate(c, Template), p => p.Code == CaseProblemCode.AnswerInQuestion && p.Path == "slots[0].original");
    }

    [Fact]
    public void Leak_message_quotes_the_leaked_answer()
    {
        var c = WithLine(Valid(), 0, l => l with { Answer = "answer for slot6 original" });

        var leak = Assert.Single(CaseValidator.Validate(c, Template), p => p.Code == CaseProblemCode.NpcLineLeaksAnswer);
        Assert.Contains("'Answer for slot6 original'", leak.Message);
    }

    [Fact]
    public void Match_needs_an_even_number_of_distinct_entries()
    {
        var index = Template.Slots.ToList().FindIndex(s => s.Type == PuzzleType.Match);
        var odd = WithSlot(Valid(), index, s => s with { Original = s.Original with { Items = new[] { "a", "b", "c", "d", "e" } } });
        var repeated = WithSlot(Valid(), index, s => s with { Original = s.Original with { Items = new[] { "a", "b", "a", "c" } } });

        Assert.Contains(CaseValidator.Validate(odd, Template), p => p.Code == CaseProblemCode.PuzzleItems);
        Assert.Contains(CaseValidator.Validate(repeated, Template), p => p.Code == CaseProblemCode.PuzzleItems);
    }

    [Fact]
    public void Unknown_npc_is_UnknownNpc()
    {
        var c = WithLine(Valid(), 0, l => l with { NpcId = "gamal" });

        var problems = CaseValidator.Validate(c, Template);

        Assert.Contains(problems, p => p.Code == CaseProblemCode.UnknownNpc);
        Assert.Contains(problems, p => p.Code == CaseProblemCode.MissingNpcLine && p.Path.Contains("nawal"));
    }

    [Fact]
    public void Blank_puzzle_field_is_EmptyField()
    {
        var c = WithSlot(Valid(), 0, s => s with { Original = s.Original with { Question = " " } });

        var problems = CaseValidator.Validate(c, Template);

        Assert.Contains(problems, p => p.Code == CaseProblemCode.EmptyField && p.Path == "slots[0].original");
    }

    [Fact]
    public void Blank_npc_answer_is_EmptyField()
    {
        var c = WithLine(Valid(), 2, l => l with { Answer = "" });

        Assert.Contains(CaseValidator.Validate(c, Template), p => p.Code == CaseProblemCode.EmptyField);
    }

    [Fact]
    public void Wrong_idea_count_is_IdeaCount()
    {
        var c = Valid();
        c = c with { Ideas = c.Ideas.Take(5).ToList() };

        Assert.Contains(CaseValidator.Validate(c, Template), p => p.Code == CaseProblemCode.IdeaCount);
    }

    [Fact]
    public void Slot_with_unknown_idea_is_IdeaCount()
    {
        var c = WithSlot(Valid(), 3, s => s with { IdeaId = "nope" });

        Assert.Contains(CaseValidator.Validate(c, Template), p => p.Code == CaseProblemCode.IdeaCount && p.Path == "slots[3]");
    }

    [Fact]
    public void Missing_or_renamed_slot_is_MissingSlot()
    {
        var c = Valid();
        c = c with { Slots = c.Slots.Take(5).ToList() };

        Assert.Contains(CaseValidator.Validate(c, Template), p => p.Code == CaseProblemCode.MissingSlot && p.Path == "slots[5]" && p.Message.Contains("slot6"));

        var renamed = WithSlot(Valid(), 0, s => s with { SlotId = "slotX" });
        Assert.Contains(CaseValidator.Validate(renamed, Template), p => p.Code == CaseProblemCode.MissingSlot);
    }

    [Fact]
    public void Sequence_without_items_or_document_with_items_is_PuzzleItems()
    {
        var noItems = WithSlot(Valid(), 1, s => s with { Original = s.Original with { Items = Array.Empty<string>() } });
        var extraItems = WithSlot(Valid(), 0, s => s with { Remedial = s.Remedial with { Items = new[] { "x", "y" } } });

        Assert.Contains(CaseValidator.Validate(noItems, Template), p => p.Code == CaseProblemCode.PuzzleItems && p.Path == "slots[1].original");
        Assert.Contains(CaseValidator.Validate(extraItems, Template), p => p.Code == CaseProblemCode.PuzzleItems && p.Path == "slots[0].remedial");
    }

    [Fact]
    public void Killer_must_be_an_agent()
    {
        var c = Valid() with { KillerId = "nawal" };

        Assert.Contains(CaseValidator.Validate(c, Template), p => p.Path == "killerId");
    }
}
