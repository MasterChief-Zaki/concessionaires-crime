using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Case;
using Xunit;

namespace Concessionaire.Core.Tests.Case;

/// <summary>Weak puzzles as a real free model wrote them, shortened.</summary>
public class WritingChecksTests
{
    private static readonly string[] WarSteps = ["The archduke is shot in Sarajevo", "Austria-Hungary sends an ultimatum", "Serbia accepts most of its points", "Austria-Hungary declares war on Serbia"];

    private readonly CaseTemplate _template = CaseSamples.Template();

    [Fact]
    public void A_paper_that_holds_its_own_answer_is_weak_and_one_to_reason_about_is_not()
    {
        const string answer = "A simple machine changes the size or direction of a force and never creates energy, so a smaller effort must act over a longer distance.";
        Assert.Contains("copying it would pass", Assert.Single(Paper(PuzzleType.Document, "A simple machine changes the size or the direction of a force. It never creates energy: a smaller effort acts over a longer distance.", answer)), StringComparison.Ordinal);
        Assert.Empty(Paper(PuzzleType.Document, "A porter lifts a trunk with a bar. His hands go down a metre, the trunk goes up a hand's width.", answer));
    }

    [Fact]
    public void A_paper_that_tells_the_steps_in_their_order_is_weak_and_a_mixed_one_is_not()
    {
        const string right = "In June the archduke was shot in Sarajevo. Austria-Hungary then sent an ultimatum. Serbia accepted most of the points, yet Austria-Hungary declared war on Serbia.";
        const string mixed = "Austria-Hungary declared war on Serbia, although Serbia accepted most of the points. An ultimatum had been sent by Austria-Hungary, for the archduke had been shot in Sarajevo.";
        Assert.Contains("right order", Assert.Single(Paper(PuzzleType.Sequence, right, "Each step causes the next.", WarSteps)), StringComparison.Ordinal);
        Assert.Empty(Paper(PuzzleType.Sequence, mixed, "Each step causes the next.", WarSteps));
    }

    [Theory]
    [InlineData("slats", "Which slat is false?", true)]
    [InlineData("slats", "الشريحة الغلط أنهي واحدة؟", true)]
    [InlineData("slats", "Which statement is false? The slate roof is dry.", false)]
    [InlineData("run", "رتب الخطوات، وأي بطاقة لا تنتمي للعملية؟", true)]
    [InlineData("run", "Put the steps in order and say why it holds.", false)]
    [InlineData("trays", "File the objects in tray a or tray b.", true)]
    [InlineData("trays", "The butler carries a tray of glasses.", false)]
    public void A_paper_may_not_send_the_player_to_the_cards(string mechanic, string question, bool weak)
    {
        var found = WritingChecks.Paper(new("A note.", question, "Short.", []), Slot(PuzzleType.Document), [], HandMechanics.Find(mechanic), Words("en_GB", "Levers", "شريحة")).ToList();
        Assert.Equal(weak ? 1 : 0, found.Count);
    }

    [Theory]
    [InlineData("ar_EG", "النبات без ضوء ما يعملش سكر", "без")]
    [InlineData("ar_EG", "الهوا surround الورقة", "surround")]
    [InlineData("ar_EG", "الورقة بتاخد CO2 وبتطلع O2، وطولها 5 cm", null)]
    [InlineData("ru", "Лист ловит light", "light")]
    [InlineData("zh_CN", "叶子吸收 light", "light")]
    [InlineData("en_GB", "The leaf нет makes sugar", "нет")]
    [InlineData("en_GB", "The café près de la gare", null)]
    public void A_word_in_another_script_is_found(string locale, string text, string? stray) =>
        Assert.Equal(stray, Words(locale, "?").In([null, text]));

    [Fact]
    public void A_topic_about_another_script_may_use_it() =>
        Assert.Null(Words("en_GB", "The Russian word нет").In(["нет means no"]));

    [Theory]
    [InlineData("s6", "This is a common misconception about the war.", "false or out of place")]
    [InlineData("soil", "This is the mistaken claim.", "false or out of place")]
    [InlineData("soil", "فكرة شائعة بس مش صح", "false or out of place")]
    [InlineData("soil", "كوكب تاني لا علاقة له بأطوار القمر", "false or out of place")]
    [InlineData("split", "It follows the light.", "where its card goes")]
    [InlineData("split", "It leaves a gas behind.", null)]
    public void A_clue_that_gives_its_card_away_is_weak(string id, string clue, string? told)
    {
        var hand = HandSamples.Original with { Parts = [.. HandSamples.Original.Parts.Skip(1), new(id == "s6" ? "light" : id, "x", clue)] };
        var found = WritingChecks.Hand(hand, Words("en_GB", "Plants فكرة")).ToList();
        Assert.Equal(told is null ? 0 : 1, found.Count);
        Assert.All(found, f => Assert.Contains(told!, f, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Only_weak_or_faulty_slots_are_asked_for_again_and_weakness_only_once()
    {
        var weak = Payload((HandSamples.SlotIndex(_template), "A notice: which slat of 'surround' is false? تجربة"));
        var again = JsonNode.Parse(weak)!;
        var only = again["slots"]!.AsArray();
        foreach (var other in only.Where(s => (string?)s!["slotId"] != _template.Slots[HandSamples.SlotIndex(_template)].Id).ToList())
        {
            only.Remove(other);
        }

        var model = new FakeChatModel()
            .EnqueueToolCall("submit_ideas", CaseSamples.IdeasJson(_template.Slots.Count))
            .EnqueueToolCall("submit_puzzles", weak)
            .EnqueueToolCall("submit_puzzles", again.ToJsonString())
            .EnqueueToolCall("submit_npc_lines", CaseSamples.NpcLinesJson(_template));
        var c = await new MysteryGenerator(model, new Random(1)).GenerateAsync(new CaseRequest("Plants", "en_GB", "Hana"), _template, null, CancellationToken.None);

        Assert.Equal(4, model.Requests.Count);
        var told = model.Requests[2].Messages.Last(m => m.Role == ChatRole.Tool).Content!;
        Assert.Contains("'تجربة' is not in the language asked for", told, StringComparison.Ordinal);
        Assert.Contains("Send only the slots named here", told, StringComparison.Ordinal);
        Assert.Equal(_template.Slots.Select(s => s.Id), c.Slots.Select(s => s.SlotId));
    }

    [Fact]
    public async Task A_playable_hand_with_a_telling_clue_is_repaired_or_kept()
    {
        var telling = HandSamples.Original with { Parts = [.. HandSamples.Original.Parts.Take(5), new("soil", "Plants eat soil", "This is a misconception.")] };
        var model = new FakeChatModel()
            .EnqueueToolCall("submit_ideas", CaseSamples.IdeasJson(_template.Slots.Count))
            .EnqueueToolCall("submit_puzzles", HandSamples.PuzzlesJson(_template, telling, HandSamples.Easier))
            .EnqueueToolCall("submit_hands", """{"hands":[]}""")
            .EnqueueToolCall("submit_npc_lines", CaseSamples.NpcLinesJson(_template));
        var c = await new MysteryGenerator(model, new Random(1)).GenerateAsync(new CaseRequest("Plants", "en_GB", "Hana"), _template, null, CancellationToken.None);

        Assert.NotNull(c.Slots[HandSamples.SlotIndex(_template)].Original.Hand);
        Assert.Contains("tells that its card is false", model.Requests[2].Messages.Last(m => m.Role == ChatRole.User).Content!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cards_named_by_their_text_are_understood_and_missing_steps_are_taken_from_the_cards()
    {
        var byText = HandSamples.Easier with { Needs = [.. HandSamples.Easier.Needs!.Select(n => new HandNeed(HandSamples.Easier.TextOf(n.Part), HandSamples.Easier.TextOf(n.Needs)))] };
        var payload = JsonNode.Parse(HandSamples.PuzzlesJson(_template, HandSamples.Original, byText))!;
        payload["slots"]![HandSamples.SlotIndex(_template)]!["remedial"]!["items"] = new JsonArray();
        payload["slots"]![HandSamples.SlotIndex(_template)]!["original"]!["items"]!.AsArray().Add("Plants eat soil");
        var model = new FakeChatModel()
            .EnqueueToolCall("submit_ideas", CaseSamples.IdeasJson(_template.Slots.Count))
            .EnqueueToolCall("submit_puzzles", payload.ToJsonString())
            .EnqueueToolCall("submit_npc_lines", CaseSamples.NpcLinesJson(_template));
        var c = await new MysteryGenerator(model, new Random(1)).GenerateAsync(new CaseRequest("Plants", "en_GB", "Hana"), _template, null, CancellationToken.None);

        var easier = c.Slots[HandSamples.SlotIndex(_template)].Remedial;
        Assert.Equal(HandSamples.Easier.Needs, easier.Hand!.Needs);
        Assert.Equal(HandSamples.RightOrder.Take(4).Select(HandSamples.Easier.TextOf).Order(), easier.Items.Order());
        Assert.DoesNotContain("Plants eat soil", c.Slots[HandSamples.SlotIndex(_template)].Original.Items);
        Assert.Equal(3, model.Requests.Count);
    }

    [Fact]
    public async Task A_case_whose_last_answer_is_only_weak_is_kept()
    {
        var model = new FakeChatModel().EnqueueToolCall("submit_ideas", CaseSamples.IdeasJson(_template.Slots.Count));
        for (var i = 0; i < 3; i++)
        {
            model.EnqueueToolCall("submit_puzzles", "nothing readable");
        }

        model.EnqueueToolCall("submit_puzzles", Payload((HandSamples.SlotIndex(_template), "تجربة")))
            .EnqueueToolCall("submit_npc_lines", CaseSamples.NpcLinesJson(_template));
        var c = await new MysteryGenerator(model, new Random(1)).GenerateAsync(new CaseRequest("Plants", "en_GB", "Hana"), _template, null, CancellationToken.None);

        Assert.Equal(6, model.Requests.Count);
        Assert.Equal(_template.Slots.Count, c.Slots.Count);
    }

    private string Payload((int Slot, string Text) tweak)
    {
        var payload = JsonNode.Parse(HandSamples.PuzzlesJson(_template, HandSamples.Original, HandSamples.Easier))!;
        payload["slots"]![tweak.Slot]!["original"]!["propText"] = tweak.Text;
        return payload.ToJsonString();
    }

    private static List<string> Paper(PuzzleType type, string text, string answer, IReadOnlyList<string>? steps = null) =>
        WritingChecks.Paper(new(text, "Why?", answer, []), Slot(type), steps ?? [], null, Words("en_GB", "Levers")).ToList();

    private static SlotTemplate Slot(PuzzleType type) => CaseSamples.Template().Slots.First() with { Type = type };

    private static ForeignWords Words(string locale, params string[] topic) =>
        new(locale, string.Join(' ', topic), [new TopicIdea("i", "?", "?", "?", ["?"], 1)]);
}
