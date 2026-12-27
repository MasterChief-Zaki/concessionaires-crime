using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Prologue;
using Xunit;

namespace Concessionaire.Core.Tests.Case;

/// <summary>What Two Taps and a Drain, The One-Way Water and The Growing Shadow calculate, and what the judge hears of them.</summary>
public class WaterMachineTests
{
    private const string Slot = "slot1";

    public static TheoryData<string, string> Everywhere
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (var locale in Locales.All)
            {
                data.Add("taps", locale.Code);
            }

            return data;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_water_settles_where_the_drain_carries_what_the_taps_bring(bool easier)
    {
        var hand = MachineTests.Hand("taps", easier);
        foreach (var arrangement in Settings(hand))
        {
            var inflow = TapsMechanic.Inflow(arrangement);
            var settled = TapsMechanic.Settles(arrangement);
            Assert.Equal(inflow, TapsMechanic.Outflow(arrangement, settled));
            Assert.InRange(settled, 0, TapsMechanic.MostMarks);
            Assert.Equal(0, TapsMechanic.LevelAt(arrangement, 0));
            Assert.Equal(settled, TapsMechanic.LevelAt(arrangement, 1), 9);
            Assert.Equal(settled.ToString(), HandMechanics.Taps.Shows(hand, arrangement)[TapsMechanic.Level]);

            // On the way there it always rises, ever more slowly, and less leaves than arrives.
            var levels = Enumerable.Range(0, 21).Select(i => TapsMechanic.LevelAt(arrangement, i / 20.0)).ToList();
            var steps = levels.Zip(levels.Skip(1), (a, b) => b - a).ToList();
            Assert.All(levels.SkipLast(1), l => Assert.True(inflow == 0 || TapsMechanic.Outflow(arrangement, l) < inflow));
            Assert.All(steps.Zip(steps.Skip(1)), s => Assert.True(inflow == 0 || (s.Second > 0 && s.Second < s.First)));
        }
    }

    [Theory]
    [InlineData("4", "4", "one", 8)]
    [InlineData("2", "2", "one", 4)]
    [InlineData("4", "0", "one", 4)]
    [InlineData("4", "4", "both", 4)]
    [InlineData("0", "2", "both", 1)]
    [InlineData("0", "0", "both", 0)]
    public void Half_the_inflow_or_twice_the_drain_halves_the_level(string left, string right, string drain, int level) =>
        Assert.Equal(level, TapsMechanic.Settles(HandArrangement.Of([(TapsMechanic.Left, left), (TapsMechanic.Right, right), (TapsMechanic.Drain, drain)])));

    [Theory]
    [MemberData(nameof(Everywhere))]
    public async Task The_easier_question_is_answered_too_in_every_language(string id, string locale)
    {
        using var session = MachineTests.Load(id, locale).StartSession(new ManualClock());
        var slot = MachineTests.Load(id, locale).Case.Slots.Single(s => s.SlotId == Slot);
        var easier = HandChecks.Playable(slot.Remedial, easier: true)!;
        Assert.NotEqual(slot.Original.Hand!.Turn, easier.Turn);
        var desk = new PuzzleDesk(session);
        var play = desk.Hand(Slot)!;
        foreach (var arrangement in play.Mechanic.Arrangements(play.Hand).Take(3))
        {
            Assert.False(desk.TakeEasier(Slot));
            foreach (var (mark, value) in arrangement.Places)
            {
                play.Put(mark, value);
            }

            play.Work();
        }

        Assert.True(desk.TakeEasier(Slot));
        Assert.True(desk.Hand(Slot)!.Hand.Easier);
        await desk.SubmitAsync(Slot, easier.TurnAnswer);
        Assert.True(session.Progress(Slot).Solved);
    }

    [Theory]
    [InlineData("taps", "Forecast: with 4 cups a minute coming in and one hole open, the water settles at mark 8; the machine has been run", "mark 4")]
    public async Task The_judge_is_told_the_settings_the_forecast_and_the_rule(string id, string forecast, string key)
    {
        var play = (MachinePlay)HandPlay.For(MachineTests.Hand(id));
        foreach (var mark in play.Machine.Marks(play.Hand))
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
        Assert.Contains(forecast, text, StringComparison.Ordinal);
        Assert.Contains(key, text, StringComparison.Ordinal);
        Assert.Contains(play.Machine.Understands, text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("taps")]
    public void A_turn_that_asks_nothing_or_brings_cards_is_refused(string id)
    {
        var hand = MachineTests.Hand(id);
        Assert.Contains(HandChecks.Faults(hand with { Turn = "The town stays as it is." }, easier: false), f => f.Contains("must be a question", StringComparison.Ordinal));
        Assert.NotEmpty(HandChecks.Faults(hand with { Turn = null! }, easier: false));
        Assert.NotEmpty(HandChecks.Faults(hand with { Parts = [new HandPart("a", "A tap", "It is brass.")] }, easier: false));
    }

    /// <summary>Every way to set the machine, without a forecast.</summary>
    private static IEnumerable<HandArrangement> Settings(PuzzleHand hand)
    {
        var machine = (MachineMechanic)HandMechanics.Find(hand.Mechanic)!;
        var ids = machine.Settings(hand).Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        return machine.Arrangements(hand)
            .Select(a => HandArrangement.Of(a.Places.Where(p => ids.Contains(p.Key)).Select(p => (p.Key, p.Value))))
            .DistinctBy(a => a.Signature);
    }
}
