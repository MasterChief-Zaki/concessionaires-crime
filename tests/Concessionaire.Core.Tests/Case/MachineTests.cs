using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Save;
using Concessionaire.Core.Tests.Tutorial;
using Concessionaire.Core.Tutorial;
using Xunit;

namespace Concessionaire.Core.Tests.Case;

/// <summary>The three machines: The Notched Cards, The Knight's Errand and The Long Arm, by their sample hands.</summary>
public class MachineTests
{
    private const string Slot = "slot1";

    private static readonly CaseTemplate Template = CaseSamples.Template();

    public static TheoryData<string, bool, int, int> Searches => new()
    {
        { "rods", false, 63, 1 },
        { "rods", true, 15, 1 },
        { "knight", false, 2, 1 },
        { "knight", true, 8, 1 },
        { "arm", false, 5 * 36, 5 },
        { "arm", true, 3 * 36, 3 },
        { "taps", false, 18 * 9, 18 },
        { "taps", true, 3 * 9, 3 },
        { "valves", false, 9 * 4, 9 },
        { "valves", true, 3 * 4, 3 },
        { "shadows", false, 7 * 7 * 7, 1 },
        { "shadows", true, 7, 1 },
    };

    public static TheoryData<string, string> Everywhere
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (var locale in Locales.All)
            {
                foreach (var machine in HandMechanics.All.OfType<MachineMechanic>())
                {
                    data.Add(machine.Id, locale.Code);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Searches))]
    public void Every_forecast_is_searched_and_one_is_right_for_each_setting(string id, bool easier, int all, int right)
    {
        var hand = Hand(id, easier);
        var machine = (MachineMechanic)HandMechanics.Find(id)!;
        Assert.Empty(HandChecks.Faults(hand, easier));
        Assert.NotEmpty(HandChecks.Faults(hand, !easier));

        var arrangements = machine.Arrangements(hand).ToList();
        Assert.Equal(all, arrangements.Select(a => a.Signature).Distinct().Count());
        var accepted = arrangements.Where(a => machine.Accepts(hand, a)).ToList();
        Assert.Equal(right, accepted.Count);
        Assert.Equal(right, accepted.Select(a => string.Concat(machine.Settings(hand).Select(s => a.Places[s.Id]))).Distinct().Count());
        foreach (var arrangement in arrangements)
        {
            var shown = machine.Shows(hand, arrangement);
            Assert.All(machine.Marks(hand), m => Assert.Contains(shown[m.Id], m.Values));
        }
    }

    public static TheoryData<string, Func<PuzzleHand, PuzzleHand>> Broken => new()
    {
        { "tests must hold exactly 3", h => h with { Tests = [.. h.Tests!.Take(2)] } },
        { "tests must hold exactly 3", h => h with { Tests = null } },
        { "limit is 32", h => h with { Tests = [new string('a', 33), .. h.Tests!.Skip(1)] } },
        { "Two tests are the same", h => h with { Tests = [h.Tests![0], h.Tests[0].ToUpperInvariant(), h.Tests[2]] } },
        { "repeats the test", h => h with { Parts = [h.Parts[0] with { Clue = "It is surely for the trade." }, .. h.Parts.Skip(1)] } },
        { "one entry for every part", h => h with { Grid = [.. h.Grid!.Skip(1)] } },
        { "one entry for every part", h => h with { Grid = [h.Grid![1], .. h.Grid.Skip(1)] } },
        { "one entry for every part", h => h with { Grid = [h.Grid![0] with { Passes = [true] }, .. h.Grid.Skip(1)] } },
        { "0 cases pass every test", h => h with { Grid = [.. h.Grid!.Select(r => r.Passes.All(p => p) ? r with { Passes = [false, true, true] } : r)] } },
        { "No case fails only the test 'Not a fine?'", h => h with { Grid = [.. h.Grid!.Select(r => r.Part == "street" ? r with { Passes = [false, true, false] } : r)] } },
        { "needs exactly 6 parts", h => h with { Parts = [.. h.Parts.Take(4)] } },
    };

    [Theory]
    [MemberData(nameof(Broken), DisableDiscoveryEnumeration = true)]
    public void Each_fault_of_the_notched_cards_is_named(string fault, Func<PuzzleHand, PuzzleHand> breakIt) =>
        Assert.Contains(HandChecks.Faults(breakIt(Hand("rods")), easier: false), f => f.Contains(fault, StringComparison.Ordinal));

    [Fact]
    public void Every_walk_of_the_knight_shows_what_is_forecast()
    {
        List<BoardSquare[]> walks = [[KnightMechanic.Home]];
        for (var jumps = 1; jumps <= 5; jumps++)
        {
            walks = [.. walks.SelectMany(w => KnightMechanic.JumpsFrom(w[^1]).Select(s => (BoardSquare[])[.. w, s]))];
            Assert.All(walks, w => Assert.Equal(jumps % 2 == 0, w[^1].IsIvory));
            Assert.Equal(jumps % 2 == 0, walks.Any(w => w[^1] == KnightMechanic.Home));
        }

        Assert.Equal("green", KnightMechanic.ColourOf(new BoardSquare(0, 1)));
        Assert.Equal(["ivory", "green", "ivory"], HandMechanics.Knight.Shows(Hand("knight", easier: true), HandArrangement.Empty).Values);
    }

    [Fact]
    public void The_long_arm_makes_saved_force_cost_distance()
    {
        var lifted = 0;
        foreach (var pivot in HandMechanics.Arm.Settings(Hand("arm"))[0].Values)
        {
            var at = HandArrangement.Of([(ArmMechanic.Pivot, pivot)]);
            var reading = ArmMechanic.Read(at);
            Assert.Equal(ArmMechanic.Model.Push(int.Parse(pivot)), reading);
            if (reading.LoadTravel > 0)
            {
                lifted++;
                Assert.True(-reading.EffortTravel > reading.LoadTravel);
            }
        }

        Assert.Equal(2, lifted);
        Assert.Throws<CaseGenerationException>(() => Load("arm", "en_GB", TutorialContent.SimpleMachinesId));
    }

    [Theory]
    [InlineData("rods")]
    [InlineData("arm")]
    [InlineData("taps")]
    [InlineData("valves")]
    [InlineData("shadows")]
    public void The_handle_is_latched_until_a_forecast_and_then_free_without_a_verdict(string id)
    {
        var play = (MachinePlay)HandPlay.For(Hand(id), hasEasier: true);
        Assert.False(play.CanWork);
        play.Work();
        Assert.False(play.HasRun);

        foreach (var arrangement in play.Mechanic.Arrangements(play.Hand).Take(3))
        {
            Assert.False(play.OffersEasier);
            foreach (var (mark, value) in arrangement.Places)
            {
                play.Put(mark, value);
            }

            Assert.True(play.CanWork);
            Assert.False(play.Work());
            Assert.False(play.Work());
            Assert.True(play is { HasRun: true, Settled: false, ClueOf: null, CanWork: true });
        }

        Assert.True(play.OffersEasier);
        play.ShowRight();
        Assert.True(play.Settled && play.Mechanic.Accepts(play.Hand, play.Arrangement));
        Assert.Throws<ArgumentException>(() => play.Put("nobody", null));
        Assert.Throws<ArgumentException>(() => play.Put(play.Machine.Marks(play.Hand)[0].Id, "nowhere"));
    }

    [Fact]
    public void The_knight_really_jumps_and_the_tag_hangs_at_any_time()
    {
        var play = (KnightPlay)HandPlay.For(Hand("knight"));
        play.TurnTag();
        Assert.True(play.TagHangs);
        Assert.Empty(play.Legal);
        Assert.False(play.Jump(new BoardSquare(2, 1)));
        play.SendHome();
        Assert.False(play.OnErrand);

        play.Put("5", KnightMechanic.Ivory);
        Assert.Equal(4, play.Legal.Count);
        Assert.False(play.Jump(new BoardSquare(3, 2)));
        Walk(play);
        Assert.True(play is { WalkDone: true, HasRun: true, Knight.IsIvory: false, Settled: false });
        Assert.Contains("ivory after 5 jumps; the machine has been run; on the errand", play.Mechanic.Describe(play.Hand, play.Arrangement), StringComparison.Ordinal);

        play.SendHome();
        Assert.True(play is { OnErrand: true, Jumps: 3, WalkDone: false });
        Walk(play);
        Assert.NotEqual(KnightMechanic.Home, play.Knight);

        play.Put("5", KnightMechanic.Green);
        Assert.True(play is { OnErrand: false, Path.Count: 1 });
        play.TurnTag();
        play.ShowRight();
        Assert.True(play is { Settled: true, TagHangs: true, OnErrand: true, WalkDone: true, Knight.IsIvory: false });

        static void Walk(KnightPlay play)
        {
            while (!play.WalkDone)
            {
                Assert.True(play.Jump(play.Legal[0]));
            }
        }
    }

    [Theory]
    [MemberData(nameof(Everywhere))]
    public async Task Each_sample_plays_in_every_language_and_only_the_written_answer_opens_the_evidence(string id, string locale)
    {
        var tutorial = Load(id, locale);
        using var session = tutorial.StartSession(new ManualClock());
        var desk = new PuzzleDesk(session);
        var play = (MachinePlay)desk.Hand(Slot)!;
        Assert.Equal(id, play.Mechanic.Id);
        play.ShowRight();
        Assert.False(session.Progress(Slot).Solved);
        Assert.Empty(session.Evidence);

        var easier = HandChecks.Playable(tutorial.Case.Slots.Single(s => s.SlotId == Slot).Remedial, easier: true);
        Assert.True(easier!.Easier);
        await desk.SubmitAsync(Slot, play.Hand.TurnAnswer);
        Assert.True(session.Progress(Slot).Solved);
        Assert.Single(session.Evidence);
    }

    [Fact]
    public async Task The_writer_is_asked_for_a_machine_only_where_the_analyst_named_it()
    {
        var easier = Hand("knight", easier: true) with { Easier = false };
        var (c, model) = await Generate((0, Hand("knight"), easier));

        // The model never says which one is the easier: the game does.
        Assert.False(c.Slots[0].Original.Hand!.Easier);
        Assert.True(c.Slots[0].Remedial.Hand!.Easier);
        var asked = Text(model.Requests[1]);
        Assert.Contains("Hand mechanic: knight\n", asked, StringComparison.Ordinal);
        Assert.Contains($"Offer it only when the slot's idea itself is this: {HandMechanics.Knight.Understands}", asked, StringComparison.Ordinal);
        Assert.DoesNotContain("Mechanic 'arm'", asked, StringComparison.Ordinal);
        foreach (var machine in HandMechanics.All.OfType<MachineMechanic>())
        {
            Assert.Contains($"{machine.Id}: {machine.Suits}", Text(model.Requests[0]), StringComparison.Ordinal);
        }

        using var schema = JsonDocument.Parse(model.Requests[1].Tools[0].ParametersJsonSchema);
    }

    [Fact]
    public async Task No_machine_comes_twice_or_into_a_slot_of_another_kind()
    {
        var (c, _) = await Generate((0, Hand("arm"), Hand("arm", easier: true)), (4, Hand("arm"), Hand("arm", easier: true)));
        Assert.NotNull(c.Slots[0].Original.Hand);
        Assert.Null(c.Slots[4].Original.Hand);
        Assert.Null(c.Slots[4].Remedial.Hand);

        var (other, model) = await Generate((1, Hand("knight"), null));
        Assert.Null(other.Slots[1].Original.Hand);
        Assert.Contains("This slot's mechanic is 'run', not 'knight'", Text(model.Requests[2]), StringComparison.Ordinal);
    }

    [Fact]
    public void Machines_are_chosen_in_order_and_never_more_than_two()
    {
        Assert.Equal("knight remove", Chosen(["sheets", "knight"], ["knight", "remove"]));
        Assert.Equal("rods arm", Chosen(["sheets", "rods"], ["rods", "arm"]));
        Assert.Equal("arm -", Chosen(["arm"], ["arm"]));
        Assert.Equal("knight arm -", string.Join(' ', HandChoice.For(
            Template with { Slots = [Template.Slots[0], Template.Slots[4], Template.Slots[4] with { Id = "third" }, Template.Slots[1]] },
            Ideas(["knight"], ["arm"], ["rods"], [])).Take(3).Select(m => m?.Id ?? "-")));

        static string Chosen(string[] first, string[] fifth)
        {
            var chosen = HandChoice.For(Template, Ideas(first, [], [], [], fifth, []));
            return $"{chosen[0]?.Id ?? "-"} {chosen[4]?.Id ?? "-"}";
        }

        static IReadOnlyList<TopicIdea> Ideas(params string[][] named) =>
            [.. named.Select((m, i) => new TopicIdea($"i{i}", "Idea", "It is so.", "Says why.", [], 1) { Mechanics = m })];
    }

    /// <summary>
    /// The model that knows the topic names the machines by the line each one gives of itself; the game lays out only those.
    /// So each line must hold the words of its own idea and of no other machine's, and a machine nobody named stays away.
    /// </summary>
    [Fact]
    public void Each_machine_is_chosen_for_its_own_idea_and_for_no_neighbours()
    {
        var ideas = new Dictionary<string, string[]>
        {
            ["rods"] = ["definition", "every test"],
            ["knight"] = ["two states", "odd number"],
            ["arm"] = ["lever", "saves force"],
            ["taps"] = ["flows", "settles"],
            ["valves"] = ["valves", "one direction"],
            ["shadows"] = ["shadow", "a light"],
            ["records"] = ["pitch", "wave"],
            ["drum"] = ["instructions", "program"],
            ["star"] = ["latitude", "Pole Star"],
        };
        var machines = HandMechanics.All.OfType<MachineMechanic>().ToList();
        Assert.Equal(ideas.Keys.Order(StringComparer.Ordinal), machines.Select(m => m.Id).Order(StringComparer.Ordinal));
        foreach (var machine in machines)
        {
            foreach (var word in ideas[machine.Id])
            {
                Assert.Equal([machine.Id], machines.Where(m => m.Suits.Contains(word, StringComparison.OrdinalIgnoreCase)).Select(m => m.Id));
            }

            // Before the cards, wherever a machine may lie, and never beside a topic that named only another.
            // The Notched Cards test a definition, so they lie only where one is asked for.
            Assert.Equal(machine.Id, Chosen(["sheets", machine.Id], [])[0]?.Id);
            Assert.Equal(machine.Id == "rods" ? null : machine.Id, Chosen([], [machine.Id])[4]?.Id);
            foreach (var neighbour in machines.Where(m => m != machine))
            {
                Assert.Equal([neighbour.Id], Chosen([neighbour.Id], []).OfType<MachineMechanic>().Select(m => m.Id));
            }
        }

        Assert.Empty(Chosen([], []).OfType<MachineMechanic>());

        static IReadOnlyList<HandMechanic?> Chosen(string[] first, string[] fifth) =>
            HandChoice.For(Template, [.. new[] { first, [], [], [], fifth, [] }.Select((m, i) => new TopicIdea($"i{i}", "Idea", "It is so.", "Says why.", [], 1) { Mechanics = m })]);
    }

    [Theory]
    [InlineData("rods")]
    [InlineData("arm")]
    [InlineData("knight")]
    [InlineData("taps")]
    [InlineData("valves")]
    [InlineData("shadows")]
    public void A_machine_is_saved_with_its_forecast_its_runs_and_its_tag(string id)
    {
        var play = (MachinePlay)HandPlay.For(Hand(id), hasEasier: true);
        Assert.Null(play.Capture(Slot, PuzzleVersion.Original));
        foreach (var mark in play.Machine.Marks(play.Hand))
        {
            play.Put(mark.Id, mark.Values[^1]);
        }

        if (play is KnightPlay knight)
        {
            while (!knight.WalkDone)
            {
                knight.Jump(knight.Legal[0]);
            }

            knight.SendHome();
            knight.TurnTag();
        }

        play.Work();
        Assert.True(play.HasRun);
        var save = JsonSerializer.Deserialize<HandSave>(JsonSerializer.Serialize(play.Capture(Slot, PuzzleVersion.Original)))!;
        var back = (MachinePlay)HandPlay.For(Hand(id), hasEasier: true);
        back.Restore(save);
        Assert.Equal(play.Arrangement.Signature, back.Arrangement.Signature);
        Assert.True(back.HasRun);
        Assert.False(back.OffersEasier);
        Assert.True(back is not KnightPlay || back is KnightPlay { TagHangs: true, OnErrand: true, Path.Count: 1 });

        // A solved machine comes back as it settled.
        play.ShowRight();
        var solved = (MachinePlay)HandPlay.For(Hand(id));
        solved.Restore(play.Capture(Slot, PuzzleVersion.Original)!);
        Assert.True(solved.Settled);
        Assert.Equal(play.Arrangement.Signature, solved.Arrangement.Signature);
    }

    [Theory]
    [InlineData("rods", "2,0,13,1,0,3", true)]
    [InlineData("rods", "2,0,3,1,0,3", false)]
    [InlineData("knight", "yes", true)]
    [InlineData("knight", "no", false)]
    [InlineData("arm", "", false)]
    [InlineData("taps", "yes", true)]
    [InlineData("taps", "no", false)]
    [InlineData("valves", "yes", true)]
    [InlineData("valves", "no", false)]
    [InlineData("shadows", "yes", true)]
    [InlineData("shadows", "no", false)]
    public async Task The_checking_call_solves_the_whole_grid_and_doubts_a_question_that_does_not_fit(string id, string solution, bool kept)
    {
        var hand = Hand(id);
        var cards = hand.Parts.Count == 0 ? ["turn"] : hand.Parts.Select((_, i) => ((char)('a' + i)).ToString()).ToArray();
        var model = new FakeChatModel().EnqueueToolCall("submit_solutions", JsonSerializer.Serialize(new
        {
            hands = new[] { new { hand = 1, placements = cards.Zip(solution.Split(','), (card, place) => new { card, place }), forbidden = false } },
        }));
        var slot = new SlotContent(Slot, "idea", new("p", "q", "a", []) { Hand = hand }, new("p", "q", "a", []));
        var read = await new HandChecker(model).CheckAsync([slot], "Costs", CancellationToken.None);
        Assert.Equal(kept, read[0].Original.Hand is not null);
        Assert.Contains(id == "rods" ? "Test 3: Not a fine?" : hand.Turn, Text(model.Requests[0]), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("rods", true)]
    [InlineData("knight", false)]
    public async Task The_judge_sees_the_forecast_and_what_the_machine_does(string id, bool doubted)
    {
        var play = (MachinePlay)HandPlay.For(Hand(id));
        foreach (var mark in play.Machine.Marks(play.Hand).Take(1))
        {
            play.Put(mark.Id, mark.Values[^1]);
        }

        play.Work();
        var model = new FakeChatModel().EnqueueToolCall("submit_verdict", """{"kind":"correct","feedback":"Yes.","hint":null,"keyWrong":true}""");
        var verdict = await new LearningEvaluator(model).JudgeHandAsync(
            new TopicIdea("i", "Idea", "It is so.", "Says why.", ["It is not."], 1),
            new PuzzleContent("A note.", "Paper question?", "Paper answer.", []) { Hand = play.Hand },
            new HandReport(play.Arrangement, play.Settled, play.Clues), "Because it is so.", PuzzleVersion.Original, 0, "en_GB", CancellationToken.None);

        // A calculated key is never withdrawn.
        Assert.Equal(doubted, verdict.KeyWrong);
        var text = Text(model.Requests[0]);
        Assert.Contains("<arrangement>Forecast: ", text, StringComparison.Ordinal);
        Assert.Contains(doubted ? "fails \"Used up within the year?\"" : "after 5 jumps the knight stands on green", text, StringComparison.Ordinal);
        Assert.Contains(((MachineMechanic)play.Mechanic).Understands, text, StringComparison.Ordinal);
        Assert.Contains("arrange cards by hand", text, StringComparison.Ordinal);
        Assert.Contains(doubted ? "may be wrong" : "calculated and right", text, StringComparison.Ordinal);
    }

    internal static TutorialCase Load(string mechanic, string locale, string caseId = OfflineCaseIndex.DefaultId)
    {
        var (info, read) = HandSample.Lay(TutorialContent.Index.Find(caseId)!, TutorialContent.Read, mechanic);
        return TutorialCase.Load(read, info, locale, new NoText(), "samir");
    }

    internal static PuzzleHand Hand(string mechanic, bool easier = false)
    {
        var slot = Load(mechanic, "en_GB").Case.Slots.Single(s => s.SlotId == Slot);
        return (easier ? slot.Remedial : slot.Original).Hand!;
    }

    private static async Task<(GeneratedCase Case, FakeChatModel Model)> Generate(params (int Slot, PuzzleHand? Original, PuzzleHand? Easier)[] hands)
    {
        var payload = System.Text.Json.Nodes.JsonNode.Parse(CaseSamples.PuzzlesJson(Template))!;
        var ideas = System.Text.Json.Nodes.JsonNode.Parse(CaseSamples.IdeasJson(Template.Slots.Count))!;
        foreach (var (slot, original, easier) in hands)
        {
            ideas["ideas"]![slot]!["mechanics"] = new System.Text.Json.Nodes.JsonArray(original!.Mechanic);
            payload["slots"]![slot]!["original"]!["hand"] = HandSamples.Node(original);
            payload["slots"]![slot]!["remedial"]!["hand"] = HandSamples.Node(easier);
        }

        var model = new FakeChatModel()
            .EnqueueToolCall("submit_ideas", ideas.ToJsonString())
            .EnqueueToolCall("submit_puzzles", payload.ToJsonString());
        model.Default = request => request.Tools[0].Name == "submit_hands"
            ? Reply("submit_hands", """{"hands":[]}""")
            : Reply("submit_npc_lines", CaseSamples.NpcLinesJson(Template));
        var c = await new MysteryGenerator(model, new Random(1)).GenerateAsync(new CaseRequest("Plants", "en_GB", "Hana"), Template, null, CancellationToken.None);
        return (c, model);
    }

    private static ChatResult Reply(string tool, string json) =>
        new(new ChatMessage(ChatRole.Assistant, null, [new ToolCall("call", tool, json)]), ChatUsage.None, StopReason.ToolCalls);

    private static string Text(ChatRequest request) => string.Join('\n', request.Messages.Select(m => m.Content));

    private sealed class NoText : ILineText
    {
        public string Resolve(string lineId, string locale) => $"[{lineId}]";
    }
}
