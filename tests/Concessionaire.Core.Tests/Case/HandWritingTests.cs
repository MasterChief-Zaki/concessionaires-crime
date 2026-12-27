using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Case;
using Xunit;

namespace Concessionaire.Core.Tests.Case;

public class HandWritingTests
{
    private readonly CaseTemplate _template = CaseSamples.Template();

    [Fact]
    public async Task The_writer_is_asked_for_The_Run_and_its_cards_are_never_laid_out_in_order()
    {
        for (var seed = 0; seed < 20; seed++)
        {
            var model = Model(HandSamples.Original, HandSamples.Easier);
            var slot = Slot(await Generate(model, seed: seed));

            Assert.False(HandWriter.ReadsAsTheKey(slot.Original.Hand!, HandMechanics.Run));
            Assert.False(HandWriter.ReadsAsTheKey(slot.Remedial.Hand!, HandMechanics.Run));
            Assert.Equal(3, model.Requests.Count);
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(Text(model.Requests[1]), "Hand mechanic: run"));
            Assert.Contains("cannot happen without", Text(model.Requests[1]), StringComparison.Ordinal);
            using var schema = JsonDocument.Parse(model.Requests[1].Tools[0].ParametersJsonSchema);
            Assert.Contains(HandSamples.Original.TurnAnswer, Text(model.Requests[2]), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_case_without_hands_is_paper_and_asks_nothing_more()
    {
        var model = Model(null, null);
        var slot = Slot(await Generate(model));
        Assert.Null(slot.Original.Hand);
        Assert.Equal(3, model.Requests.Count);
    }

    [Fact]
    public async Task A_faulty_hand_is_asked_for_once_with_its_fault()
    {
        var model = Model(HandSamples.Original with { Stray = null }, HandSamples.Easier, repair: Repair(("original", HandSamples.Original)));
        var slot = Slot(await Generate(model));

        Assert.NotNull(slot.Original.Hand);
        Assert.NotNull(slot.Remedial.Hand);
        Assert.Contains("stray must be the id of one part", Text(model.Requests[2]), StringComparison.Ordinal);
        Assert.DoesNotContain("Version: remedial", Text(model.Requests[2]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_hand_still_faulty_after_its_repair_leaves_the_paper_puzzle()
    {
        var broken = HandSamples.Original with { Stray = null };
        var model = Model(broken, HandSamples.Easier, repair: Repair(("original", broken)));
        var slot = Slot(await Generate(model));

        Assert.Null(slot.Original.Hand);
        Assert.NotNull(slot.Remedial.Hand);
        Assert.Equal(4, slot.Original.Items.Count);
        Assert.Equal(4, model.Requests.Count);
    }

    [Theory]
    [InlineData("""{"hands":"none"}""")]
    [InlineData("""{"hands":[null,{"slotId":null,"version":null,"hand":7}]}""")]
    [InlineData(null)]
    public async Task A_repair_that_fails_never_costs_the_case(string? reply)
    {
        var model = Model(HandSamples.Original with { Parts = [] }, HandSamples.Easier, repair: reply, repairFails: reply is null);
        var slot = Slot(await Generate(model));
        Assert.Null(slot.Original.Hand);
        Assert.NotNull(slot.Remedial.Hand);
    }

    [Fact]
    public async Task A_hand_of_the_wrong_shape_does_not_reject_the_papers()
    {
        var payload = JsonNode.Parse(HandSamples.PuzzlesJson(_template, HandSamples.Original, HandSamples.Easier))!;
        payload["slots"]![HandSamples.SlotIndex(_template)]!["original"]!["hand"] = "six cards";
        var model = new FakeChatModel()
            .EnqueueToolCall("submit_ideas", CaseSamples.IdeasJson(_template.Slots.Count))
            .EnqueueToolCall("submit_puzzles", payload.ToJsonString())
            .EnqueueToolCall("submit_hands", """{"hands":[]}""")
            .EnqueueToolCall("submit_npc_lines", CaseSamples.NpcLinesJson(_template));
        Assert.Null(Slot(await Generate(model)).Original.Hand);
    }

    [Fact]
    public async Task The_check_is_off_unless_asked_for_and_then_drops_what_it_disagrees_with()
    {
        var model = new FakeChatModel()
            .EnqueueToolCall("submit_ideas", CaseSamples.IdeasJson(_template.Slots.Count))
            .EnqueueToolCall("submit_puzzles", HandSamples.PuzzlesJson(_template, HandSamples.Original, HandSamples.Easier));
        model.Default = request => request.Tools[0].Name == "submit_solutions"
            ? Reply("submit_solutions", Solve(Text(request), wrongHand: 2, forbiddenHand: 0))
            : Reply("submit_npc_lines", CaseSamples.NpcLinesJson(_template));
        var slot = Slot(await Generate(model, checks: true));

        Assert.NotNull(slot.Original.Hand);
        Assert.Null(slot.Remedial.Hand);
        var asked = Text(model.Requests[2]);
        Assert.DoesNotContain("A pot of earth", asked, StringComparison.Ordinal);
        Assert.DoesNotContain("soil:", asked, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(0, true)]
    public async Task The_check_drops_forbidden_subjects_and_keeps_everything_when_it_fails(int forbidden, bool kept)
    {
        var slots = Slots();
        var model = forbidden == 0 ? new FakeChatModel().Throws(new ChatModelException(ChatErrorKind.Timeout, "late"))
            : new FakeChatModel { Default = r => Reply("submit_solutions", Solve(Text(r), 0, forbidden)) };
        var read = await new HandChecker(model).CheckAsync(slots, "Plants", CancellationToken.None);
        Assert.Equal(kept, read[0].Original.Hand is not null);
        Assert.NotNull(read[0].Remedial.Hand);
    }

    [Fact]
    public async Task The_judge_sees_the_turn_the_arrangement_and_a_key_that_may_be_wrong()
    {
        var model = new FakeChatModel().EnqueueToolCall("submit_verdict", """{"kind":"correct","feedback":"Yes.","hint":null,"keyWrong":true}""");
        var report = new HandReport(HandSamples.Order("split", "light"), false, ["Seeds are full of it."]);
        var verdict = await Judge(model, report, "The key is wrong: a seed stores energy without light.");

        Assert.True(verdict.KeyWrong);
        var text = Text(model.Requests[0]);
        Assert.Contains($"<question>{HandSamples.Original.Turn}</question>", text, StringComparison.Ordinal);
        Assert.Contains($"<reference_answer>{HandSamples.Original.TurnAnswer}</reference_answer>", text, StringComparison.Ordinal);
        Assert.Contains("1. Water is split; 2. A leaf catches light; left out:", text, StringComparison.Ordinal);
        Assert.Contains("\"Water is split\" cannot happen without \"A leaf catches light\"", text, StringComparison.Ordinal);
        Assert.Contains("may be wrong", text, StringComparison.Ordinal);
        Assert.Contains("- Seeds are full of it.", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_repeated_hint_is_never_correct_whatever_the_model_says()
    {
        var model = new FakeChatModel()
            .EnqueueToolCall("submit_verdict", """{"kind":"correct","feedback":"Yes.","hint":null,"keyWrong":false}""")
            .EnqueueToolCall("submit_verdict", """{"kind":"partial","feedback":"That was on the card.","hint":"Look again.","keyWrong":false}""");
        var verdict = await Judge(model, HandReport.Untouched with { Shown = ["Seeds are full of it."] }, "seeds are full of it");
        Assert.Equal(VerdictKind.Partial, verdict.Kind);
        Assert.Equal(2, model.Requests.Count);
    }

    private static Task<Verdict> Judge(FakeChatModel model, HandReport report, string answer) => new LearningEvaluator(model).JudgeHandAsync(
        new TopicIdea("plants", "Plants", "Light feeds them.", "Names light.", ["Plants eat soil."], 1),
        new PuzzleContent("A garden note.", "Paper question?", "Paper answer.", ["b", "a"]) { Hand = HandSamples.Original },
        report, answer, PuzzleVersion.Original, 0, "en_GB", CancellationToken.None);

    private static SlotContent[] Slots() =>
    [
        new("slot2", "plants",
            new PuzzleContent("p", "q", "a", []) { Hand = HandSamples.Original },
            new PuzzleContent("p", "q", "a", []) { Hand = HandSamples.Easier }),
    ];

    private FakeChatModel Model(PuzzleHand? original, PuzzleHand? easier, string? repair = null, bool repairFails = false)
    {
        var model = new FakeChatModel()
            .EnqueueToolCall("submit_ideas", CaseSamples.IdeasJson(_template.Slots.Count))
            .EnqueueToolCall("submit_puzzles", HandSamples.PuzzlesJson(_template, original, easier));
        model = repairFails ? model.Throws(new ChatModelException(ChatErrorKind.Timeout, "late")) : repair is null ? model : model.EnqueueToolCall("submit_hands", repair);
        return model.EnqueueToolCall("submit_npc_lines", CaseSamples.NpcLinesJson(_template));
    }

    private Task<GeneratedCase> Generate(FakeChatModel model, int seed = 1, bool checks = false) =>
        new MysteryGenerator(model, new Random(seed)) { ChecksHands = checks }
            .GenerateAsync(new CaseRequest("Plants", "en_GB", "Hana"), _template, null, CancellationToken.None);

    private SlotContent Slot(GeneratedCase c) => c.Slots[HandSamples.SlotIndex(_template)];

    private string Repair(params (string Version, PuzzleHand Hand)[] hands) => new JsonObject
    {
        ["hands"] = new JsonArray([.. hands.Select(h => new JsonObject
        {
            ["slotId"] = _template.Slots[HandSamples.SlotIndex(_template)].Id,
            ["version"] = h.Version,
            ["hand"] = HandSamples.Node(h.Hand),
        })]),
    }.ToJsonString();

    /// <summary>Solves the two hands from the text of the request alone, as a model would: by the cards' letters.</summary>
    private static string Solve(string request, int wrongHand, int forbiddenHand)
    {
        var hands = request.Split("\nHand ")[1..];
        return JsonSerializer.Serialize(new
        {
            hands = hands.Select((text, i) =>
            {
                var letters = text.Split('\n').Where(l => l.Contains(": <card>", StringComparison.Ordinal))
                    .ToDictionary(l => l[(l.IndexOf('>', StringComparison.Ordinal) + 1)..l.LastIndexOf('<')], l => l[..1]);
                var order = HandSamples.RightOrder.Select(id => HandSamples.Original.TextOf(id)).Where(letters.ContainsKey).ToList();
                if (i + 1 == wrongHand)
                {
                    order.Reverse();
                }

                return new { hand = i + 1, placements = order.Select((t, n) => new { card = letters[t], place = $"{n + 1}" }), forbidden = i + 1 == forbiddenHand };
            }),
        });
    }

    private static ChatResult Reply(string tool, string json) =>
        new(new ChatMessage(ChatRole.Assistant, null, [new ToolCall("call", tool, json)]), ChatUsage.None, StopReason.ToolCalls);

    private static string Text(ChatRequest request) => string.Join('\n', request.Messages.Select(m => m.Content));
}
