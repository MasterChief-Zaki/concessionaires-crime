using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Case;
using Xunit;

namespace Concessionaire.Core.Tests.Case;

/// <summary>The card puzzles beyond The Run: their keys, who asks for them, and what the models are told and may break.</summary>
public class CardHandTests
{
    private readonly CaseTemplate _template = CaseSamples.Template();

    [Fact]
    public void Every_arrangement_is_searched_and_the_easier_hand_accepts_exactly_one()
    {
        foreach (var (original, easier, ways, easierWays, accepted) in CardHandSamples.All)
        {
            var mechanic = HandMechanics.Find(original.Mechanic)!;
            Assert.Empty(HandChecks.Faults(original, easier: false));
            Assert.Empty(HandChecks.Faults(easier, easier: true));
            Assert.NotEmpty(HandChecks.Faults(easier, easier: false));
            var all = mechanic.Arrangements(original).ToList();
            Assert.Equal(ways, all.Select(a => a.Signature).Distinct().Count());
            Assert.All(all, a => Assert.True(mechanic.IsComplete(original, a)));
            Assert.Equal(accepted, all.Count(a => mechanic.Accepts(original, a)));
            Assert.Equal(easierWays, mechanic.Arrangements(easier).Select(a => a.Signature).Distinct().Count());
            Assert.Single(mechanic.Arrangements(easier), a => mechanic.Accepts(easier, a));
        }

        Assert.Empty(HandChecks.Faults(CardHandSamples.Own, easier: false));
        Assert.Empty(HandChecks.Faults(CardHandSamples.EasierOwn, easier: true));
    }

    public static TheoryData<string, bool, Func<PuzzleHand>> Broken => new()
    {
        { "each give every part", false, () => CardHandSamples.Trays with { Tray = [.. CardHandSamples.Trays.Tray!.Skip(1)] } },
        { "at least 2 of the open", false, () => CardHandSamples.Trays with { Tray = Move(CardHandSamples.Trays.Tray!, "hen", "a") } },
        { "at least 2 parts, not 0", false, () => CardHandSamples.Trays with { Surface = CardHandSamples.Trays.Tray } },
        { "exactly 1 part, not 2", true, () => CardHandSamples.EasierTrays with { Surface = Move(CardHandSamples.EasierTrays.Surface!, "mouse", "b") } },
        { "explain the shown cards too", false, () => CardHandSamples.Trays with { Shown = [new("Dog", "a", "b"), .. CardHandSamples.Trays.Shown!.Skip(1)] } },
        { "shown must hold", false, () => CardHandSamples.Trays with { Shown = [.. CardHandSamples.Trays.Shown!.Take(3)] } },
        { "shown must hold", false, () => CardHandSamples.Trays with { Shown = null } },
        { "limit is 48", false, () => CardHandSamples.Trays with { Shown = [new(new string('a', 49), "a", "a"), .. CardHandSamples.Trays.Shown!.Skip(1)] } },
        { "same text", false, () => CardHandSamples.Trays with { Shown = [new("whale", "a", "a"), .. CardHandSamples.Trays.Shown!.Skip(1)] } },
        { "about must", false, () => CardHandSamples.Remove with { About = null } },
        { "exactly one of: fails", false, () => CardHandSamples.Remove with { Value = Move(CardHandSamples.Remove.Value!, "tin", "kept") } },
        { "value of some part", false, () => CardHandSamples.Remove with { Value = Move(CardHandSamples.Remove.Value!, "tin", "weaker") } },
        { "at most 2 parts", false, () => CardHandSamples.Remove with { Also = [new("yeast", "weaker"), new("flour", "weaker"), new("tin", "weaker")] } },
        { "neighbour of its value", false, () => CardHandSamples.Remove with { Also = [new("yeast", "same")] } },
        { "neighbour of its value", false, () => CardHandSamples.Remove with { Also = [new("warm", "fails"), new("warm", "same")] } },
        { "has no also", true, () => CardHandSamples.EasierRemove with { Also = [new("warm", "same")] } },
        { "needs given", true, () => CardHandSamples.EasierRemove with { Given = null } },
        { "Only the remedial", false, () => CardHandSamples.Remove with { Given = "tin" } },
        { "tells its value", false, () => CardHandSamples.Remove with { Parts = [new("yeast", "Yeast", "Without it everything fails."), .. CardHandSamples.Remove.Parts.Skip(1)] } },
        { "tells its value", false, () => CardHandSamples.Sheets with { Parts = [new("meaning", "What the word means", "这一点保留了下来。"), .. CardHandSamples.Sheets.Parts.Skip(1)] } },
        { "exactly 3 entries", false, () => CardHandSamples.Slats with { Repairs = [.. CardHandSamples.Slats.Repairs!.Take(2)] } },
        { "id, a text and a clue", false, () => CardHandSamples.Slats with { Repairs = [CardHandSamples.Slats.Repairs![0] with { Clue = "" }, .. CardHandSamples.Slats.Repairs.Skip(1)] } },
        { "same id", false, () => CardHandSamples.Slats with { Repairs = [CardHandSamples.Slats.Repairs![0], CardHandSamples.Slats.Repairs[1] with { Id = "mass" }, CardHandSamples.Slats.Repairs[2]] } },
        { "fits must", false, () => CardHandSamples.Slats with { Fits = "mass" } },
        { "breakId must", false, () => CardHandSamples.Slats with { BreakId = "equal" } },
        { "not be the last", false, () => CardHandSamples.Slats with { BreakId = "orbit", Falls = ["sun"] } },
        { "Nothing above", false, () => CardHandSamples.Slats with { Falls = ["mass"] } },
        { "other parts must stand", false, () => CardHandSamples.Slats with { BreakId = "mass", Falls = ["sucks", "sun", "light", "orbit"] } },
        { "other parts than the false one", false, () => CardHandSamples.Slats with { Falls = ["sucks"] } },
        { "nothing falls", true, () => CardHandSamples.EasierSlats with { Falls = ["orbit"] } },
        { "at least 3 different", false, () => CardHandSamples.Own with { Uses = ["slot1", "slot2", "slot2"] } },
        { "exactly 0 parts", false, () => CardHandSamples.Own with { Parts = CardHandSamples.Trays.Parts } },
    };

    [Theory]
    [MemberData(nameof(Broken), DisableDiscoveryEnumeration = true)]
    public void Each_fault_is_named(string fault, bool easier, Func<PuzzleHand> broken) =>
        Assert.Contains(HandChecks.Faults(broken(), easier), f => f.Contains(fault, StringComparison.Ordinal));

    [Fact]
    public void Each_slot_asks_for_the_puzzle_of_its_kind_and_where_several_could_serve_for_one_the_model_named()
    {
        Assert.Equal("- run trays slats - own", Chosen());
        Assert.Equal("sheets run trays slats - own", Chosen((0, ["remove", "sheets"])));
        Assert.Equal("- run trays slats remove own", Chosen((4, ["remove"])));
        Assert.Equal("sheets run trays slats - own", Chosen((0, ["sheets"]), (4, ["remove"])));

        // A machine named twice comes once.
        foreach (var machine in HandMechanics.All.Where(m => m.IsMachine))
        {
            Assert.InRange(Chosen((0, [machine.Id]), (4, [machine.Id])).Split(' ').Count(id => id == machine.Id), 0, 1);
        }

        string Chosen(params (int Index, string[] Names)[] named) =>
            string.Join(' ', HandChoice.For(_template, Ideas(named)).Select(m => m?.Id ?? "-"));
    }

    [Fact]
    public async Task The_analyst_is_told_what_each_place_and_puzzle_is_for_and_wrong_names_never_cost_the_ideas()
    {
        var ideas = JsonNode.Parse(CaseSamples.IdeasJson(_template.Slots.Count))!;
        ideas["ideas"]![0]!["mechanics"] = new JsonArray("juggle", "sheets", "remove", "run");
        ideas["ideas"]![1]!["mechanics"] = "run";
        ideas["ideas"]![2]!["mechanics"] = new JsonArray(7, null);
        var model = new FakeChatModel().EnqueueToolCall("submit_ideas", ideas.ToJsonString());
        var analysis = await new TopicAnalyzer(model).AnalyzeAsync("Plants", "en_GB", _template.Slots.Count, CancellationToken.None, _template);

        Assert.Equal(["sheets", "remove"], analysis.Ideas[0].Mechanics!);
        Assert.All(analysis.Ideas.Skip(1), i => Assert.Null(i.Mechanics));
        Assert.Single(model.Requests);
        var asked = Text(model.Requests[0]);
        Assert.Contains("idea 5 is mainly several causes of one result", asked, StringComparison.Ordinal);
        Assert.Contains("remove: several causes", asked, StringComparison.Ordinal);
        Assert.DoesNotContain("own:", asked, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_writer_is_asked_for_every_chosen_puzzle_and_all_of_them_reach_the_case()
    {
        var model = Model(_ => null);
        var c = await Generate(model);
        Assert.Equal([null, "run", "trays", "slats", "remove", "own"], c.Slots.Select(s => s.Original.Hand?.Mechanic));
        Assert.Equal([null, "run", "trays", "slats", "remove", "own"], c.Slots.Select(s => s.Remedial.Hand?.Mechanic));

        // The slats keep their order, since what falls hangs below; and every schema is one JSON object with no key twice.
        Assert.Equal(CardHandSamples.Slats.Parts.Select(p => p.Id), c.Slots[3].Original.Hand!.Parts.Select(p => p.Id));
        using var schema = JsonDocument.Parse(model.Requests[1].Tools[0].ParametersJsonSchema);
        var keys = schema.RootElement.GetProperty("properties").GetProperty("slots").GetProperty("items").GetProperty("properties")
            .GetProperty("original").GetProperty("properties").GetProperty("hand").GetProperty("properties").EnumerateObject().Select(p => p.Name).ToList();
        Assert.Equal(keys.Distinct(), keys);
        foreach (var id in new[] { "run", "trays", "slats", "remove", "own" })
        {
            Assert.Contains($"Hand mechanic: {id}\n", Text(model.Requests[1]), StringComparison.Ordinal);
            Assert.Contains($"Mechanic '{id}'", Text(model.Requests[1]), StringComparison.Ordinal);
        }

        Assert.DoesNotContain("Mechanic 'sheets'", Text(model.Requests[1]), StringComparison.Ordinal);
        Assert.Equal(CaseJson.Serialize(c), CaseJson.Serialize(CaseJson.DeserializeCase(CaseJson.Serialize(c))));
    }

    [Fact]
    public async Task The_closing_puzzle_may_only_use_earlier_slots()
    {
        var model = Model(id => id == "own" ? CardHandSamples.Own with { Uses = ["slot1", "slot2", "slot6"] } : null);
        var c = await Generate(model);
        Assert.Null(c.Slots[5].Original.Hand);
        Assert.NotNull(c.Slots[5].Remedial.Hand);
        Assert.Contains("'slot6', which is no earlier slot", Text(model.Requests[2]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_check_solves_every_hand_with_a_key_and_drops_the_one_it_solves_otherwise()
    {
        var hands = CardHandSamples.All.SelectMany(h => new[] { h.Original, h.Easier }).Append(CardHandSamples.Own).ToList();
        var slots = hands.Select((h, i) => new SlotContent($"s{i}", "idea", new PuzzleContent("p", "q", "a", []) { Hand = h }, new PuzzleContent("p", "q", "a", []))).ToList();
        for (var wrong = 0; wrong < hands.Count; wrong++)
        {
            var asked = string.Empty;
            var model = new FakeChatModel
            {
                Default = r =>
                {
                    asked = Text(r);
                    return Reply("submit_solutions", Solve(hands, wrong));
                },
            };
            var kept = await new HandChecker(model).CheckAsync(slots, "Everything", CancellationToken.None);
            Assert.Equal(
                hands.Select((h, i) => i != wrong || h.Mechanic == "own"),
                kept.Select(s => s.Original.Hand is not null));
            Assert.Contains("Already in 'a': Dog; Camel", asked, StringComparison.Ordinal);
            Assert.Contains("The first 5 cards are the slats", asked, StringComparison.Ordinal);
            Assert.Contains("It is about: The loaf rises", asked, StringComparison.Ordinal);
            Assert.DoesNotContain("'own'", asked, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("fails", "weaker", "weaker", "same", true)]
    [InlineData("weaker", "weaker", "weaker", "same", true)]
    [InlineData("fails", "weaker", "same", "same", true)]
    [InlineData("weaker", "weaker", "same", "same", false)]
    [InlineData("same", "weaker", "weaker", "same", false)]
    public void One_mark_beside_the_keys_own_does_not_doubt_a_key(string yeast, string flour, string warm, string tin, bool agrees) =>
        Assert.Equal(agrees, HandMechanics.Find("remove")!.AgreesWith(
            CardHandSamples.Remove, HandArrangement.Of([("yeast", yeast), ("flour", flour), ("water", "fails"), ("warm", warm), ("tin", tin)])));

    [Fact]
    public async Task The_judge_sees_every_kind_of_arrangement_and_key_in_words()
    {
        foreach (var (hand, lies, key) in new[]
        {
            (CardHandSamples.Trays, "put there by the learner: Whale, Dolphin, Mouse", "tray b: Herring, Shark, Hen, Lizard"),
            (CardHandSamples.Remove, "A loaf tin: same", "Strong flour: fails or weaker"),
            (CardHandSamples.Sheets, "Its k sound: kept", "The article as its own word: gone or changed"),
            (CardHandSamples.Slats, "hung in its place: \"Far away, it pulls like any equal mass\"", "\"If the Sun became one, Earth would be lost\" falls with it"),
        })
        {
            var text = await Judged(hand, new HandReport(CardHandSamples.Right(hand), true, []));
            Assert.Contains(PromptText.Quote(lies), text, StringComparison.Ordinal);
            Assert.Contains(PromptText.Quote(key), text, StringComparison.Ordinal);
        }

        var dealt = OwnMechanic.Deal(CardHandSamples.Own, [new("slot1", "Light", "Leaves catch the light"), new("slot2", "Water", null)], easier: false);
        var own = await Judged(CardHandSamples.Own, new HandReport(HandArrangement.Of([("slot1", "1")]), false, []) { Dealt = dealt });
        Assert.Contains("laid together: " + PromptText.Quote("\"Leaves catch the light\""), own, StringComparison.Ordinal);
        Assert.Contains("name one card that still has something to say", own, StringComparison.Ordinal);
    }

    [Fact]
    public void The_closing_puzzle_deals_the_players_own_sentences_trimmed_to_fit()
    {
        var longOne = string.Concat(Enumerable.Repeat("leaves catch the light ", 10));
        EarlierIdea[] ideas = [new("slot1", "Light", longOne), new("slot2", "Water", "Water is split"), new("slot3", "Sugar", null)];
        var two = OwnMechanic.Deal(CardHandSamples.Own, ideas, easier: false);
        Assert.Equal(2, HandMechanics.Own.Places(two).Count);
        Assert.InRange(two.Parts[0].Text.Length, 60, OwnMechanic.MaxSentence);
        Assert.StartsWith(two.Parts[0].Text[..^1] + " ", longOne, StringComparison.Ordinal);
        Assert.Equal("Sugar", two.Parts[2].Text);

        ideas[2] = ideas[2] with { Sentence = "Sugar is built" };
        Assert.Equal(3, HandMechanics.Own.Places(OwnMechanic.Deal(CardHandSamples.Own, ideas, easier: false)).Count);
        Assert.Equal(2, HandMechanics.Own.Places(OwnMechanic.Deal(CardHandSamples.EasierOwn, ideas, easier: true)).Count);
    }

    private static IReadOnlyList<HandValue> Move(IReadOnlyList<HandValue> values, string part, string to) =>
        [.. values.Select(v => v.Part == part ? v with { Value = to } : v)];

    private static async Task<string> Judged(PuzzleHand hand, HandReport report)
    {
        var model = new FakeChatModel().EnqueueToolCall("submit_verdict", """{"kind":"correct","feedback":"Yes.","hint":null,"keyWrong":false}""");
        await new LearningEvaluator(model).JudgeHandAsync(
            new TopicIdea("idea", "Idea", "Why.", "Names why.", ["Wrong."], 1), new PuzzleContent("p", "q", "a", []) { Hand = hand },
            report, "An answer of my own.", PuzzleVersion.Original, 0, "en_GB", CancellationToken.None);
        return Text(model.Requests[0]);
    }

    /// <summary>What a model that knows the subject would send: every hand right but one.</summary>
    private static string Solve(IReadOnlyList<PuzzleHand> hands, int wrong) => JsonSerializer.Serialize(new
    {
        hands = hands.Where(h => h.Mechanic != "own").Select((hand, i) =>
        {
            var mechanic = HandMechanics.Find(hand.Mechanic)!;
            var cards = mechanic.Cards(hand).Select(c => c.Id).ToList();
            var given = mechanic.Fixed(hand).Select(f => f.Part).ToList();
            var lies = i == wrong ? mechanic.Arrangements(hand).First(a => !mechanic.Accepts(hand, a)) : CardHandSamples.Right(hand);
            return new
            {
                hand = i + 1,
                placements = lies.Places.Where(p => !given.Contains(p.Key)).Select(p => new { card = ((char)('a' + cards.IndexOf(p.Key))).ToString(), place = p.Value }),
                forbidden = false,
            };
        }),
    });

    private IReadOnlyList<TopicIdea> Ideas(params (int Index, string[] Names)[] named) =>
        [.. _template.Slots.Select((_, i) => new TopicIdea($"i{i}", "t", "e", "r", ["m"], i + 1) { Mechanics = named.FirstOrDefault(n => n.Index == i).Names })];

    /// <summary>A model that sends every hand it is asked for, and <paramref name="instead"/> of the original where that gives one.</summary>
    private FakeChatModel Model(Func<string, PuzzleHand?> instead)
    {
        var ideas = JsonNode.Parse(CaseSamples.IdeasJson(_template.Slots.Count))!;
        ideas["ideas"]![4]!["mechanics"] = new JsonArray("remove");
        var puzzles = JsonNode.Parse(CaseSamples.PuzzlesJson(_template))!;
        foreach (var (index, original, easier) in new[]
        {
            (1, HandSamples.Original, HandSamples.Easier),
            (2, CardHandSamples.Trays, CardHandSamples.EasierTrays),
            (3, CardHandSamples.Slats, CardHandSamples.EasierSlats),
            (4, CardHandSamples.Remove, CardHandSamples.EasierRemove),
            (5, CardHandSamples.Own, CardHandSamples.EasierOwn),
        })
        {
            puzzles["slots"]![index]!["original"]!["hand"] = HandSamples.Node(instead(original.Mechanic) ?? original);
            puzzles["slots"]![index]!["remedial"]!["hand"] = HandSamples.Node(easier);
        }

        var model = new FakeChatModel()
            .EnqueueToolCall("submit_ideas", ideas.ToJsonString())
            .EnqueueToolCall("submit_puzzles", puzzles.ToJsonString());
        model.Default = r => r.Tools[0].Name == "submit_hands"
            ? Reply("submit_hands", """{"hands":[]}""")
            : Reply("submit_npc_lines", CaseSamples.NpcLinesJson(_template));
        return model;
    }

    private Task<GeneratedCase> Generate(FakeChatModel model) => new MysteryGenerator(model, new Random(3))
        .GenerateAsync(new CaseRequest("Plants", "en_GB", "Hana"), _template, null, CancellationToken.None);

    private static ChatResult Reply(string tool, string json) =>
        new(new ChatMessage(ChatRole.Assistant, null, [new ToolCall("call", tool, json)]), ChatUsage.None, StopReason.ToolCalls);

    private static string Text(ChatRequest request) => string.Join('\n', request.Messages.Select(m => m.Content));
}
