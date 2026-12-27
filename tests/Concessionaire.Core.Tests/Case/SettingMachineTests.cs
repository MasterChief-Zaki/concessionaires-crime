using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Save;
using Concessionaire.Core.Tests.Tutorial;
using Concessionaire.Core.Tutorial;
using Xunit;

namespace Concessionaire.Core.Tests.Case;

/// <summary>The Slow Record, The Pin Drum and The Height of a Star, by their sample hands. What every machine shares is in <see cref="MachineTests"/>.</summary>
public class SettingMachineTests
{
    private const string Slot = "slot1";

    /// <summary>Machine, easier, complete arrangements, those whose forecast is right.</summary>
    public static TheoryData<string, bool, int, int> Searches => new()
    {
        { "records", false, 2 * 3 * 4, 2 },
        { "records", true, 3 * 3, 1 },
        { "drum", false, 255 * 8, 255 },
        { "drum", true, 15 * 2, 15 },
        { "star", false, 7 * 7, 7 },
        { "star", true, 4 * 4, 4 },
    };

    public static TheoryData<string> Machines => ["records", "drum", "star"];

    [Theory]
    [MemberData(nameof(Searches))]
    public void Every_setting_has_exactly_one_right_forecast(string id, bool easier, int all, int right)
    {
        var hand = Hand(id, easier);
        var machine = Machine(id);
        Assert.Empty(HandChecks.Faults(hand, easier));
        Assert.NotEmpty(HandChecks.Faults(hand, !easier));
        var arrangements = machine.Arrangements(hand).ToList();
        Assert.Equal(all, arrangements.Select(a => a.Signature).Distinct().Count());
        var accepted = arrangements.Where(a => machine.Accepts(hand, a)).ToList();
        Assert.Equal(right, accepted.Count);
        Assert.Equal(right, machine.MaxAccepted(easier));
        Assert.Equal(right, accepted.Select(a => string.Join(',', machine.Settings(hand).Select(s => a.Places[s.Id]))).Distinct().Count());
        Assert.All(arrangements, a => Assert.All(machine.Marks(hand), m => Assert.Contains(machine.Shows(hand, a)[m.Id], m.Values)));
    }

    /// <summary>f · s and T / s, at every speed the disc can turn at and at double speed, which only the question names.</summary>
    [Theory]
    [InlineData("50", "lower", 4, "6")]
    [InlineData("75", "lower", 6, "4")]
    [InlineData("100", "same", 8, "3")]
    [InlineData("200", "higher", 16, "1.5")]
    public void A_slower_disc_sends_fewer_waves_past_and_lasts_longer(string speed, string pitch, int waves, string seconds)
    {
        var at = HandArrangement.Of([(RecordsMechanic.Speed, speed)]);
        var shown = HandMechanics.Records.Shows(Hand("records"), at);
        Assert.Equal(pitch, shown[RecordsMechanic.Pitch]);
        Assert.Equal(seconds, shown[RecordsMechanic.Length]);
        Assert.Equal(waves, RecordsMechanic.Waves(RecordsMechanic.Share(at)));
        Assert.Equal(RecordsMechanic.WavesAtFull * 3.0, RecordsMechanic.Waves(RecordsMechanic.Share(at)) * RecordsMechanic.Lasts(RecordsMechanic.Share(at)), 9);
    }

    /// <summary>Every way of pinning a flag, by the rule of the pins and by turning the drum pin for pin.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_odd_number_of_pins_turns_the_second_turn_upside_down(bool easier)
    {
        var hand = Hand("drum", easier);
        var steps = DrumMechanic.Pattern(hand).Count;
        for (var ways = 1; ways < 1 << steps; ways++)
        {
            var pins = Enumerable.Range(1, steps).Where(s => (ways & 1 << (s - 1)) != 0).ToList();
            var at = HandArrangement.Of(Enumerable.Range(1, steps).Select(s => (DrumMechanic.Hole(s), pins.Contains(s) ? DrumMechanic.Pin : DrumMechanic.None)));
            var (first, second) = DrumMechanic.Turns(hand, DrumMechanic.Own, at);
            var up = false;
            foreach (var (stands, step) in first.Concat(second).Zip(Enumerable.Range(1, steps).Concat(Enumerable.Range(1, steps))))
            {
                up = pins.Contains(step) ? !up : up;
                Assert.Equal(up, stands);
            }

            var odd = pins.Count % 2 == 1;
            Assert.Equal(first.Select(f => f != odd), second);
            Assert.Equal(odd ? DrumMechanic.Over : DrumMechanic.Again, HandMechanics.Drum.Shows(hand, at)[DrumMechanic.Own]);
        }

        // Of the two flags pinned before, one of each kind; and the printed pattern can be pinned.
        var none = HandMechanics.Drum.Start(hand);
        Assert.False(HandMechanics.Drum.IsComplete(hand, none));
        Assert.Equal(easier ? [] : [DrumMechanic.Over, DrumMechanic.Again], HandMechanics.Drum.Shows(hand, none).Where(f => f.Key != DrumMechanic.Own).Select(f => f.Value));
        Assert.Contains("matches its printed pattern with pins at " + (easier ? "1, 3, 4" : "2, 4, 5, 7, 8"), HandMechanics.Drum.DescribeKey(hand), StringComparison.Ordinal);
        var pinned = HandArrangement.Of((easier ? new[] { 1, 3, 4 } : [2, 4, 5, 7, 8]).Select(s => (DrumMechanic.Hole(s), DrumMechanic.Pin)));
        Assert.Equal(DrumMechanic.Pattern(hand), DrumMechanic.Turns(hand, DrumMechanic.Own, pinned).First);
    }

    /// <summary>The height by geometry: the angle between the star and the level ground to the north, at any latitude.</summary>
    [Fact]
    public void The_pole_star_stands_as_high_as_the_latitude()
    {
        for (var latitude = -90; latitude <= 90; latitude += 5)
        {
            // The level ground to the north, at right angles to the way up, against the axis, which points straight up.
            var north = latitude * Math.PI / 180 + Math.PI / 2;
            var across = Math.Atan2(1, 0) - north;
            Assert.Equal(latitude, StarMechanic.HeightAt(latitude), 6);
            Assert.Equal(Math.Abs(across) * 180 / Math.PI, Math.Abs(StarMechanic.HeightAt(latitude)), 6);
        }

        Assert.Equal("30", HandMechanics.Star.Shows(Hand("star"), HandMechanics.Star.Start(Hand("star")))[StarMechanic.Height]);
    }

    [Theory]
    [MemberData(nameof(Machines))]
    public void It_is_latched_until_a_forecast_never_gives_a_verdict_and_is_saved(string id)
    {
        var play = Play(id);
        Assert.False(play.CanWork);
        Assert.Null(play.Capture(Slot, PuzzleVersion.Original));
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
            Assert.True(play is { HasRun: true, Settled: false, ClueOf: null, CanWork: true });
        }

        Assert.True(play.OffersEasier);
        var back = Play(id);
        back.Restore(JsonSerializer.Deserialize<HandSave>(JsonSerializer.Serialize(play.Capture(Slot, PuzzleVersion.Original)))!);
        Assert.Equal(play.Arrangement.Signature, back.Arrangement.Signature);
        Assert.True(back is { HasRun: true, OffersEasier: true, Settled: false });

        play.ShowRight();
        Assert.True(play.Settled && play.Mechanic.Accepts(play.Hand, play.Arrangement));
        var solved = Play(id);
        solved.Restore(play.Capture(Slot, PuzzleVersion.Original)!);
        Assert.True(solved.Settled);
        Assert.Equal(play.Arrangement.Signature, solved.Arrangement.Signature);
    }

    /// <summary>The offline judge takes the reference answer of either hand, and nothing that leaves the reason out.</summary>
    [Theory]
    [MemberData(nameof(Machines))]
    public async Task Both_hands_can_be_answered_in_every_language(string id)
    {
        foreach (var locale in Locales.All.Select(l => l.Code))
        {
            foreach (var easier in new[] { false, true })
            {
                var tutorial = Load(id, locale);
                var slot = tutorial.Case.Slots.Single(s => s.SlotId == Slot);
                var hand = (easier ? slot.Remedial : slot.Original).Hand!;
                Assert.Empty(HandChecks.Faults(hand, easier));
                using var session = tutorial.StartSession(new ManualClock());
                await new PuzzleDesk(session).SubmitAsync(Slot, hand.TurnAnswer);
                Assert.True(session.Progress(Slot).Solved, $"{id} {locale} {(easier ? "easier" : "original")}: {hand.TurnAnswer}");
            }
        }
    }

    [Theory]
    [InlineData("records", "It is higher.")]
    [InlineData("drum", "Set it to zero.")]
    [InlineData("star", "The stars of the south move up.")]
    public async Task An_answer_without_its_reason_opens_nothing(string id, string answer)
    {
        using var session = Load(id, "en_GB").StartSession(new ManualClock());
        await new PuzzleDesk(session).SubmitAsync(Slot, answer);
        Assert.False(session.Progress(Slot).Solved);
        Assert.Empty(session.Evidence);
    }

    [Theory]
    [MemberData(nameof(Machines))]
    public void A_hand_that_asks_nothing_or_repeats_itself_is_refused(string id)
    {
        var hand = Hand(id);
        Assert.Contains(HandChecks.Faults(hand with { Turn = "Say what happens to it." }, easier: false), f => f.Contains("asks nothing", StringComparison.Ordinal));
        Assert.Contains(HandChecks.Faults(hand with { TurnAnswer = $"{hand.Turn} It is so." }, easier: false), f => f.Contains("repeats the turn", StringComparison.Ordinal));
        Assert.NotEmpty(HandChecks.Faults(hand with { TurnAnswer = " " }, easier: false));
        Assert.NotEmpty(HandChecks.Faults(hand with { Turn = new string('a', PuzzleHand.MaxTurn) + "?" }, easier: false));
    }

    /// <summary>The model writes two texts and no key: it has nothing else to get wrong.</summary>
    [Theory]
    [MemberData(nameof(Machines))]
    public async Task The_writer_the_solver_and_the_judge_are_told_the_facts(string id)
    {
        var machine = Machine(id);
        Assert.False(machine.KeyIsWritten);
        Assert.Empty(machine.KeySchema);
        Assert.Contains("parts is an empty list. Write only the turn and the turnAnswer", machine.WriterRule, StringComparison.Ordinal);
        Assert.Contains($"Offer it only when the slot's idea itself is this: {machine.Understands}", machine.WriterRule, StringComparison.Ordinal);
        Assert.Contains("The facts: ", machine.SolverRule, StringComparison.Ordinal);

        var play = Play(id);
        foreach (var mark in play.Machine.Settings(play.Hand).Concat(play.Machine.Marks(play.Hand)))
        {
            play.Put(mark.Id, mark.Values[^1]);
        }

        play.Work();
        var model = new FakeChatModel().EnqueueToolCall("submit_verdict", """{"kind":"correct","feedback":"Yes.","hint":null,"keyWrong":true}""");
        var verdict = await new LearningEvaluator(model).JudgeHandAsync(
            new TopicIdea("i", "Idea", "It is so.", "Says why.", ["It is not."], 1),
            new PuzzleContent("A note.", "Paper question?", "Paper answer.", []) { Hand = play.Hand },
            new HandReport(play.Arrangement, play.Settled, play.Clues), "Because it is so.", PuzzleVersion.Original, 0, "en_GB", CancellationToken.None);
        Assert.False(verdict.KeyWrong);
        var text = string.Join('\n', model.Requests[0].Messages.Select(m => m.Content));
        Assert.Contains("<arrangement>Forecast: ", text, StringComparison.Ordinal);
        Assert.Contains("the machine has been run", text, StringComparison.Ordinal);
        Assert.Contains(machine.DescribeKey(play.Hand), text, StringComparison.Ordinal);
        Assert.Contains("Hint 1 points at", text, StringComparison.Ordinal);
    }

    [Fact]
    public void They_go_where_a_machine_may_go()
    {
        var template = CaseSamples.Template();
        foreach (var id in new[] { "records", "drum", "star" })
        {
            Assert.Equal(id, Chosen([id, "sheets"], [])[0]);
            Assert.Equal(id, Chosen([], [id])[4]);
            Assert.DoesNotContain(id, Chosen([], []));
        }

        IReadOnlyList<string?> Chosen(string[] first, string[] fifth) =>
            [.. HandChoice.For(template, [.. new[] { first, [], [], [], fifth, [] }.Select((m, i) => new TopicIdea($"i{i}", "Idea", "It is so.", "Says why.", [], 1) { Mechanics = m })]).Select(m => m?.Id)];
    }

    private static MachineMechanic Machine(string id) => (MachineMechanic)HandMechanics.Find(id)!;

    private static MachinePlay Play(string id) => (MachinePlay)HandPlay.For(Hand(id), hasEasier: true);

    private static PuzzleHand Hand(string mechanic, bool easier = false)
    {
        var slot = Load(mechanic, "en_GB").Case.Slots.Single(s => s.SlotId == Slot);
        return (easier ? slot.Remedial : slot.Original).Hand!;
    }

    private static TutorialCase Load(string mechanic, string locale)
    {
        var (info, read) = HandSample.Lay(TutorialContent.Index.Find(OfflineCaseIndex.DefaultId)!, TutorialContent.Read, mechanic);
        return TutorialCase.Load(read, info, locale, new NoText(), "samir");
    }

    private sealed class NoText : ILineText
    {
        public string Resolve(string lineId, string locale) => $"[{lineId}]";
    }
}
