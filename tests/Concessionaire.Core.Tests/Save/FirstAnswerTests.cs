using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Save;
using Concessionaire.Core.Tests.Tutorial;
using Xunit;

namespace Concessionaire.Core.Tests.Save;

/// <summary>The first answer that was not accepted and the arrangements tried by hand, in play and through a save.</summary>
public sealed class FirstAnswerTests
{
    private const string Mistake = "Put a long text on the first screen.";

    [Fact]
    public async Task Only_the_first_answer_is_kept_and_only_when_it_fell_short()
    {
        using var session = TutorialContent.Load("en_GB").StartSession(new ManualClock());
        var desk = new PuzzleDesk(session);
        var told = (await desk.SubmitAsync("slot4", $"  {Mistake} "))!.Verdict!;
        await desk.SubmitAsync("slot4", "The player should read more.");
        await desk.SubmitAsync("slot4", Right(desk, session, "slot4"));
        await desk.SubmitAsync("slot1", Right(desk, session, "slot1"));

        Assert.Equal(new FirstAnswer(Mistake, VerdictKind.Misconception, told.Feedback, PuzzleVersion.Original), session.Progress("slot4").First);
        Assert.Equal((true, 3), (session.Progress("slot4").Solved, session.Progress("slot4").Attempts));
        Assert.Equal((true, 1), (session.Progress("slot1").Solved, session.Progress("slot1").Attempts));
        Assert.Null(session.Progress("slot1").First);
        Assert.Null(session.Progress("slot2").First);
    }

    [Fact]
    public async Task A_first_answer_to_the_easier_page_says_so()
    {
        using var session = TutorialContent.Load("en_GB").StartSession(new ManualClock());
        Assert.True(session.TakeEasier("slot4"));
        await session.SubmitAnswerAsync("slot4", Mistake, CancellationToken.None);

        Assert.Equal(PuzzleVersion.Remedial, session.Progress("slot4").First!.Version);
    }

    [Fact]
    public async Task First_answers_and_settled_hands_come_back_after_loading()
    {
        using var session = TutorialContent.Load("en_GB").StartSession(new ManualClock());
        var desk = new PuzzleDesk(session);
        await desk.SubmitAsync("slot4", Mistake);
        Settle(session.HandInPlay("slot3")!, misses: 3);
        await desk.SubmitAsync("slot3", Right(desk, session, "slot3"));

        var progress = Reloaded(session.Capture());
        using var resumed = TutorialContent.Load("fr").ResumeSession(new ManualClock(), progress);

        Assert.Equal(Mistake, resumed.Progress("slot4").First!.Answer);
        Assert.Equal(session.Progress("slot4").First, resumed.Progress("slot4").First);
        Assert.Equal(4, resumed.Progress("slot3").HandTries);
        Assert.Equal(session.Capture().Slots, resumed.Capture().Slots);
    }

    [Fact]
    public async Task The_arrangements_tried_before_a_save_count_on_after_it()
    {
        using var session = TutorialContent.Load("en_GB").StartSession(new ManualClock());
        Miss(session.HandInPlay("slot3")!, 2);

        using var resumed = TutorialContent.Load("en_GB").ResumeSession(new ManualClock(), Reloaded(session.Capture()));
        var desk = new PuzzleDesk(resumed);
        Settle(resumed.HandInPlay("slot3")!, misses: 0);
        await desk.SubmitAsync("slot3", Right(desk, resumed, "slot3"));

        Assert.Equal(3, resumed.Progress("slot3").HandTries);
    }

    [Fact]
    public async Task An_answer_without_a_settled_hand_keeps_no_count_even_once_the_game_lays_the_cards_right()
    {
        using var session = TutorialContent.Load("en_GB").StartSession(new ManualClock());
        var desk = new PuzzleDesk(session);
        var play = session.HandInPlay("slot3")!;
        Miss(play, 2);
        await desk.SubmitAsync("slot3", Right(desk, session, "slot3"));
        play.ShowRight();

        Assert.True(session.Progress("slot3").Solved);
        Assert.Equal(0, session.Progress("slot3").HandTries);
    }

    [Fact]
    public void Machines_and_the_players_own_cards_never_say_they_settled()
    {
        using var session = TutorialContent.Load("en_GB").StartSession(new ManualClock());
        var own = session.HandInPlay("slot6")!;
        own.ShowRight();
        Assert.True(own.Settled);
        Assert.Equal(0, own.SettledAt);

        var machines = HandMechanics.All.Where(m => m.IsMachine).ToList();
        Assert.NotEmpty(machines);
        foreach (var hand in TutorialContent.CaseIds.SelectMany(id => TutorialContent.LoadCase(id, "en_GB").Case.Slots)
            .SelectMany(s => new[] { s.Original.Hand, s.Remedial.Hand }).OfType<PuzzleHand>().Where(h => machines.Any(m => m.Id == h.Mechanic)))
        {
            var play = HandPlay.For(hand);
            play.ShowRight();
            Assert.Equal(0, play.SettledAt);
        }
    }

    [Fact]
    public void A_version_7_save_plays_on_without_first_answers()
    {
        var load = SaveJson.Deserialize(File.ReadAllText(Path.Combine(
            RepoPaths.Root, "tests", "Concessionaire.Core.Tests", "Save", "Fixtures", "tutorial_version_7.json")));

        Assert.Equal(SaveLoadStatus.Ok, load.Status);
        var tutorial = TutorialContent.Load("en_GB");
        Assert.Empty(ProgressValidator.Validate(load.Game!.Progress, tutorial.Case, tutorial.Template, offline: true));
        Assert.All(load.Game.Progress.Slots, s => Assert.Equal((null, 0), (s.First, s.HandTries)));
        Assert.Equal([1, 2, 1, 3, 1, 0], load.Game.Progress.Slots.Select(s => s.Attempts));
        using var resumed = tutorial.ResumeSession(new ManualClock(), load.Game.Progress);
        Assert.True(resumed.CanAccuse);
    }

    [Fact]
    public async Task A_later_answer_in_a_game_from_before_is_not_taken_for_the_first()
    {
        using var session = TutorialContent.Load("en_GB").StartSession(new ManualClock());
        await session.SubmitAnswerAsync("slot4", Mistake, CancellationToken.None);
        var progress = session.Capture();
        progress = progress with { Slots = [.. progress.Slots.Select(s => s with { First = null })] };

        using var resumed = TutorialContent.Load("en_GB").ResumeSession(new ManualClock(), progress);
        await resumed.SubmitAnswerAsync("slot4", "The player should read more.", CancellationToken.None);

        Assert.Equal(2, resumed.Progress("slot4").Attempts);
        Assert.Null(resumed.Progress("slot4").First);
    }

    public static TheoryData<SlotSave> Impossible => new()
    {
        Slot(PuzzleVersion.Original, solved: false, attempts: 0, VerdictKind.Partial),
        Slot(PuzzleVersion.Original, solved: true, attempts: 1, VerdictKind.Partial),
        Slot(PuzzleVersion.Original, solved: false, attempts: 1, VerdictKind.Correct),
        Slot(PuzzleVersion.Original, solved: false, attempts: 1, VerdictKind.Misconception),
        Slot(PuzzleVersion.Original, solved: false, attempts: 1, VerdictKind.Partial, on: PuzzleVersion.Remedial),
        Slot(PuzzleVersion.Remedial, solved: false, attempts: 1, VerdictKind.Partial, on: (PuzzleVersion)7),
        Slot(PuzzleVersion.Remedial, solved: false, attempts: 1, (VerdictKind)7),
        Slot(PuzzleVersion.Remedial, solved: false, attempts: 1, VerdictKind.Partial, answer: " "),
        Slot(PuzzleVersion.Remedial, solved: false, attempts: 1, VerdictKind.Partial, answer: new string('a', LearningEvaluator.MaxAnswerLength + 1)),
        new SlotSave("slot1", PuzzleVersion.Original, 0, false, 1) { HandTries = 2 },
        new SlotSave("slot1", PuzzleVersion.Original, 0, true, 1) { HandTries = -1 },
    };

    [Theory]
    [MemberData(nameof(Impossible))]
    public void What_play_cannot_have_left_is_refused(SlotSave slot)
    {
        using var session = TutorialContent.Load("en_GB").StartSession(new ManualClock());
        var tutorial = TutorialContent.Load("en_GB");
        var progress = session.Capture() with { SolvedOrder = slot.Solved ? ["slot1"] : [] };
        progress = progress with { Slots = [slot, .. progress.Slots.Skip(1)] };

        Assert.Contains(
            ProgressValidator.Validate(progress, tutorial.Case, tutorial.Template, offline: true),
            p => p.StartsWith("Slot 'slot1' progress is out of range", StringComparison.Ordinal));
        Assert.Throws<ArgumentException>(() => tutorial.ResumeSession(new ManualClock(), progress));
    }

    [Fact]
    public void What_play_can_have_left_is_accepted()
    {
        Restore(Slot(PuzzleVersion.Original, solved: false, attempts: 1, VerdictKind.Partial));
        Restore(Slot(PuzzleVersion.Remedial, solved: false, attempts: 1, VerdictKind.Misconception));
        Restore(Slot(PuzzleVersion.Remedial, solved: true, attempts: 2, VerdictKind.Misconception, on: PuzzleVersion.Remedial));

        static void Restore(SlotSave s) =>
            Assert.Equal(s.First, SlotProgress.Restore(s.Version, s.HintLevel, s.Solved, s.Attempts, s.Answer, s.First, s.HandTries).First);
    }

    private static SlotSave Slot(
        PuzzleVersion version, bool solved, int attempts, VerdictKind kind, PuzzleVersion on = PuzzleVersion.Original, string answer = Mistake) =>
        new("slot1", version, 0, solved, attempts) { First = new FirstAnswer(answer, kind, "Not yet.", on) };

    private static InvestigationProgress Reloaded(InvestigationProgress progress) =>
        SaveJson.Deserialize(SaveJson.Serialize(SaveSamples.TutorialGame() with { Progress = progress })).Game!.Progress;

    private static string Right(PuzzleDesk desk, InvestigationSession session, string slotId) =>
        desk.Hand(slotId)?.Hand.TurnAnswer ?? session.CurrentPuzzle(slotId).ReferenceAnswer;

    /// <summary>Tries this many different arrangements the hand does not accept.</summary>
    private static void Miss(HandPlay play, int times)
    {
        var before = play.Failures;
        foreach (var arrangement in play.Mechanic.Arrangements(play.Hand).Where(a => !play.Mechanic.Accepts(play.Hand, a)).Take(times).ToList())
        {
            Lay(play, arrangement);
            Assert.False(play.Work());
        }

        Assert.Equal(before + times, play.Failures);
    }

    private static void Settle(HandPlay play, int misses)
    {
        Miss(play, misses);
        Lay(play, play.Mechanic.Arrangements(play.Hand).First(a => play.Mechanic.Accepts(play.Hand, a)));
        Assert.True(play.Work());
    }

    private static void Lay(HandPlay play, HandArrangement arrangement)
    {
        foreach (var (part, place) in arrangement.Places)
        {
            play.Put(part, place);
        }

        play.PutPeg(play.Cards[0].Id);
    }
}
