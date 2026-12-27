using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Case;
using Xunit;

namespace Concessionaire.Core.Tests.Case;

public class MysteryGeneratorTests
{
    private static readonly CaseRequest Request = new("Tides", "en_GB", "Hana");

    private static FakeChatModel HappyModel(CaseTemplate template) => new FakeChatModel()
        .EnqueueToolCall("submit_ideas", CaseSamples.IdeasJson(template.Slots.Count))
        .EnqueueToolCall("submit_puzzles", CaseSamples.PuzzlesJson(template))
        .EnqueueToolCall("submit_npc_lines", CaseSamples.NpcLinesJson(template));

    private static Task<GeneratedCase> Generate(FakeChatModel model, CaseTemplate template, int seed = 1, IProgress<GenerationStage>? progress = null) =>
        new MysteryGenerator(model, new Random(seed)).GenerateAsync(Request, template, progress, CancellationToken.None);

    private static string AllText(ChatRequest request) => string.Join("\n", request.Messages.Select(m => m.Content));

    [Fact]
    public async Task Killer_is_one_of_the_agents_and_seeded_random_is_deterministic()
    {
        var template = CaseSamples.Template();
        var killers = new System.Collections.Generic.HashSet<string>();
        for (var seed = 0; seed < 12; seed++)
        {
            var first = await Generate(HappyModel(template), template, seed);
            var second = await Generate(HappyModel(template), template, seed);

            Assert.Contains(first.KillerId, template.Agents);
            Assert.Equal(first.KillerId, second.KillerId);
            killers.Add(first.KillerId);
        }

        Assert.Equal(template.Agents.OrderBy(a => a), killers.OrderBy(k => k));
    }

    [Fact]
    public async Task Ideas_fill_slots_in_difficulty_order()
    {
        var template = CaseSamples.Template();
        var model = HappyModel(template);

        var c = await Generate(model, template);

        Assert.Equal(template.Slots.Select(s => s.Id), c.Slots.Select(s => s.SlotId));
        Assert.Equal(c.Ideas.Select(i => i.Id), c.Slots.Select(s => s.IdeaId));
        Assert.Equal("idea-1", c.Slots[0].IdeaId);
        Assert.Contains($"Give exactly {template.Slots.Count} ideas", AllText(model.Requests[0]));
        var puzzlePrompt = AllText(model.Requests[1]);
        Assert.True(
            puzzlePrompt.IndexOf("Idea 1", StringComparison.Ordinal) < puzzlePrompt.IndexOf("Idea 2", StringComparison.Ordinal),
            "The easiest idea is offered first.");
    }

    [Fact]
    public async Task Every_slot_has_original_and_remedial()
    {
        var template = CaseSamples.Template();

        var c = await Generate(HappyModel(template), template);

        Assert.Equal(template.Slots.Count, c.Slots.Count);
        for (var i = 0; i < c.Slots.Count; i++)
        {
            var slot = c.Slots[i];
            Assert.Equal(CaseSamples.Answer(slot.SlotId, "original"), slot.Original.ReferenceAnswer);
            Assert.Equal(CaseSamples.Answer(slot.SlotId, "remedial"), slot.Remedial.ReferenceAnswer);
            Assert.Equal(CaseSamples.NeedsItems(template.Slots[i].Type), slot.Original.Items.Count > 0);
            Assert.Equal(CaseSamples.NeedsItems(template.Slots[i].Type), slot.Remedial.Items.Count > 0);
        }
    }

    [Fact]
    public async Task Npc_line_containing_reference_answer_is_rejected_and_repaired()
    {
        var template = CaseSamples.Template();
        var leaky = CaseSamples.NpcLinesJson(template, id => id == "nawal" ? "Darling, it is simply: ANSWER for slot1, original!" : null);
        var model = new FakeChatModel()
            .EnqueueToolCall("submit_ideas", CaseSamples.IdeasJson(template.Slots.Count))
            .EnqueueToolCall("submit_puzzles", CaseSamples.PuzzlesJson(template))
            .EnqueueToolCall("submit_npc_lines", leaky)
            .EnqueueToolCall("submit_npc_lines", CaseSamples.NpcLinesJson(template));

        var c = await Generate(model, template);

        Assert.Equal(4, model.Requests.Count);
        Assert.Contains(nameof(CaseProblemCode.NpcLineLeaksAnswer), AllText(model.Requests[3]));
        Assert.Equal("A thoughtful angle from nawal.", c.NpcLines.Single(l => l.NpcId == "nawal").Answer);
    }

    [Fact]
    public async Task Cross_slot_leak_repair_names_the_leaked_phrase_and_prompt_avoids_every_answer()
    {
        var template = CaseSamples.Template();
        var leaky = CaseSamples.NpcLinesJson(template, id => id == "nawal" ? "One hears that answer for slot5 remedial, my dear." : null);
        var model = new FakeChatModel()
            .EnqueueToolCall("submit_ideas", CaseSamples.IdeasJson(template.Slots.Count))
            .EnqueueToolCall("submit_puzzles", CaseSamples.PuzzlesJson(template))
            .EnqueueToolCall("submit_npc_lines", leaky)
            .EnqueueToolCall("submit_npc_lines", CaseSamples.NpcLinesJson(template));

        await Generate(model, template);

        var linesPrompt = AllText(model.Requests[2]);
        Assert.All(template.Slots, s =>
        {
            Assert.Contains(CaseSamples.Answer(s.Id, "original"), linesPrompt);
            Assert.Contains(CaseSamples.Answer(s.Id, "remedial"), linesPrompt);
        });
        var feedback = model.Requests[3].Messages.Single(m => m.Role == ChatRole.Tool).Content;
        Assert.Contains("'Answer for slot5 remedial'", feedback);
        Assert.Contains("rephrase", feedback);
    }

    [Fact]
    public async Task Sequence_items_are_shuffled_deterministically_and_never_in_order()
    {
        var template = CaseSamples.Template();
        var index = template.Slots.ToList().FindIndex(s => s.Type == PuzzleType.Sequence);
        for (var seed = 0; seed < 40; seed++)
        {
            var first = await Generate(HappyModel(template), template, seed);
            var second = await Generate(HappyModel(template), template, seed);

            foreach (var puzzle in new[] { first.Slots[index].Original, first.Slots[index].Remedial })
            {
                Assert.NotEqual(CaseSamples.Steps, puzzle.Items);
                Assert.Equal(CaseSamples.Steps.OrderBy(x => x), puzzle.Items.OrderBy(x => x));
            }

            Assert.Equal(first.Slots[index].Original.Items, second.Slots[index].Original.Items);
            Assert.Equal(first.Slots[index].Remedial.Items, second.Slots[index].Remedial.Items);
        }
    }

    [Fact]
    public async Task Match_right_side_is_scrambled_deterministically_and_never_in_order()
    {
        var template = CaseSamples.Template();
        var index = template.Slots.ToList().FindIndex(s => s.Type == PuzzleType.Match);
        for (var seed = 0; seed < 40; seed++)
        {
            var first = await Generate(HappyModel(template), template, seed);
            var second = await Generate(HappyModel(template), template, seed);

            foreach (var puzzle in new[] { first.Slots[index].Original, first.Slots[index].Remedial })
            {
                var half = CaseSamples.Lefts.Length;
                Assert.Equal(CaseSamples.Lefts, puzzle.Items.Take(half));
                Assert.NotEqual(CaseSamples.Rights, puzzle.Items.Skip(half));
                Assert.Equal(CaseSamples.Rights, puzzle.Items.Skip(half).OrderBy(x => x));
            }

            Assert.Equal(first.Slots[index].Original.Items, second.Slots[index].Original.Items);
        }
    }

    [Fact]
    public async Task Puzzle_prompt_pins_the_key_rules()
    {
        var template = CaseSamples.Template();
        var model = HappyModel(template);

        await Generate(model, template);

        var prompt = AllText(model.Requests[1]);
        Assert.Contains("must not appear word for word in propText or in the question", prompt);
        Assert.Contains("must only be solvable by understanding the idea, never by pattern-matching", prompt);
        Assert.Contains("for every other type both are empty lists", prompt);
        Assert.Contains("in their correct order", prompt);
        Assert.Contains("keeps the slot's puzzle type and teaches the same idea from a different angle", prompt);
        Assert.Contains("never present invented material as a real historical source", prompt);
        Assert.Contains("none of the party's characters or invented people", prompt);
        Assert.Contains("not a bare term", prompt);
    }

    [Fact]
    public async Task Both_writers_are_told_the_time_the_story_is_set_in_and_no_year()
    {
        var template = CaseSamples.Template();
        var model = HappyModel(template);

        await Generate(model, template);

        Assert.All(model.Requests.Skip(1), request =>
        {
            Assert.Contains("a party in a Cairo villa in the mid-twentieth century", AllText(request));
            Assert.DoesNotMatch(@"\b1[0-9]{3}", AllText(request));
        });
    }

    [Fact]
    public async Task Npc_prompt_withholds_the_explanation()
    {
        var template = CaseSamples.Template();
        var model = HappyModel(template);

        await Generate(model, template);

        var prompt = AllText(model.Requests[2]);
        Assert.Contains("Do not state the idea's explanation or conclusion", prompt);
        Assert.Contains("an analogy or an everyday observation", prompt);
        Assert.Contains("Wrong 1", prompt);
        Assert.DoesNotContain("Explanation 1", prompt);
    }

    [Fact]
    public async Task Npc_lines_take_ideas_round_robin_from_slot_one_with_their_voices()
    {
        var template = CaseSamples.Template();
        var model = HappyModel(template);

        var c = await Generate(model, template);

        Assert.Equal(template.StaticNpcs.Select(n => n.NpcId), c.NpcLines.Select(l => l.NpcId));
        Assert.Equal(
            template.StaticNpcs.Select((_, i) => c.Slots[i % c.Slots.Count].IdeaId),
            c.NpcLines.Select(l => l.IdeaId));
        var prompt = AllText(model.Requests[2]);
        Assert.All(template.NpcVoices.Values, voice => Assert.Contains(voice, prompt));
    }

    [Fact]
    public async Task Reference_answer_inside_prop_text_is_rejected_and_repaired()
    {
        var template = CaseSamples.Template();
        var giveaway = CaseSamples.PuzzlesJson(template, i => i != 0 ? null : new
        {
            slotId = "slot1",
            original = new { propText = "Notice: answer for slot1 original.", question = "Why?", referenceAnswer = "Answer for slot1 original", items = Array.Empty<string>() },
            remedial = new { propText = "A ledger page.", question = "How?", referenceAnswer = "Another answer", items = Array.Empty<string>() },
        });
        var model = new FakeChatModel()
            .EnqueueToolCall("submit_ideas", CaseSamples.IdeasJson(template.Slots.Count))
            .EnqueueToolCall("submit_puzzles", giveaway)
            .EnqueueToolCall("submit_puzzles", CaseSamples.PuzzlesJson(template))
            .EnqueueToolCall("submit_npc_lines", CaseSamples.NpcLinesJson(template));

        var c = await Generate(model, template);

        Assert.Equal(4, model.Requests.Count);
        Assert.Contains("states its reference answer in the prop text", AllText(model.Requests[2]));
        Assert.Equal("Prop for slot1 original", c.Slots[0].Original.PropText);
    }

    [Fact]
    public async Task Prompts_carry_the_case_language_and_quote_the_topic()
    {
        var template = CaseSamples.Template();
        var model = HappyModel(template);

        await new MysteryGenerator(model, new Random(1))
            .GenerateAsync(new CaseRequest("Tides<b>", "fr", "Hana"), template, null, CancellationToken.None);

        Assert.All(model.Requests, r => Assert.Contains("French", AllText(r)));
        Assert.Contains("<topic>Tides\uFF1Cb\uFF1E</topic>", AllText(model.Requests[1]));
        Assert.Contains("<topic>Tides\uFF1Cb\uFF1E</topic>", AllText(model.Requests[2]));
    }

    [Fact]
    public async Task Persistent_invalid_puzzles_throw_CaseGenerationException()
    {
        var template = CaseSamples.Template();
        var model = new FakeChatModel().EnqueueToolCall("submit_ideas", CaseSamples.IdeasJson(template.Slots.Count));
        for (var i = 0; i < 3; i++)
        {
            model.EnqueueToolCall("submit_puzzles", """{"slots":[]}""");
        }

        var ex = await Assert.ThrowsAsync<CaseGenerationException>(() => Generate(model, template));

        Assert.NotEmpty(ex.Problems);
    }

    [Fact]
    public async Task Progress_reports_stages_in_order()
    {
        var template = CaseSamples.Template();
        var progress = new RecordingProgress<GenerationStage>();

        await Generate(HappyModel(template), template, progress: progress);

        Assert.Equal(
            new[] { GenerationStage.AnalyzingTopic, GenerationStage.WritingPuzzles, GenerationStage.WritingTestimony, GenerationStage.Validating, GenerationStage.Done },
            progress.Reports);
    }

    [Fact]
    public async Task Case_records_the_request()
    {
        var template = CaseSamples.Template();

        var c = await Generate(HappyModel(template), template);

        Assert.Equal("Tides", c.Topic);
        Assert.Equal("en_GB", c.Locale);
        Assert.Equal("Hana", c.InvestigatorName);
        Assert.Equal(1, c.Version);
        Assert.Empty(CaseValidator.Validate(c, template));
    }

    [Fact]
    public async Task Case_is_stamped_with_the_given_clock()
    {
        var template = CaseSamples.Template();
        var at = new DateTimeOffset(2026, 12, 31, 23, 0, 0, TimeSpan.FromHours(2));

        var c = await new MysteryGenerator(HappyModel(template), new Random(1), new FixedTime(at))
            .GenerateAsync(Request, template, null, CancellationToken.None);

        Assert.Equal(at, c.CreatedAt);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
