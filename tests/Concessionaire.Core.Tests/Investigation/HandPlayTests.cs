using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Save;
using Concessionaire.Core.Tests.Case;
using Concessionaire.Core.Tests.Save;
using Concessionaire.Core.Tests.Tutorial;
using Xunit;

namespace Concessionaire.Core.Tests.Investigation;

public class HandPlayTests
{
    private const string Slot = "slot2";

    [Fact]
    public void Nothing_reacts_before_every_shelf_is_filled_and_a_card_pegged()
    {
        var play = new HandPlay(HandSamples.Original);
        Lay(play, "light", "split", "sugar", "store");
        play.PutPeg("light");
        Assert.False(play.CanWork);
        Assert.False(play.Work());
        Assert.Equal(0, play.Failures);

        play.Put("grow", "5");
        Assert.True(play.Work());
        Assert.True(play.Settled);
        play.Put("grow", null);
        Assert.Equal("5", play.PlaceOf("grow"));
    }

    [Fact]
    public void After_the_answer_the_cards_lie_right()
    {
        var play = new HandPlay(HandSamples.Original);
        Lay(play, "soil", "light");
        play.ShowRight();
        Assert.True(play.Settled);
        Assert.Equal(HandSamples.Order(HandSamples.RightOrder).Signature, play.Arrangement.Signature);
    }

    [Fact]
    public void A_card_put_on_a_taken_shelf_changes_places()
    {
        var play = new HandPlay(HandSamples.Original);
        Lay(play, "light", "split");
        play.Put("light", "2");
        Assert.Equal(("2", "1"), (play.PlaceOf("light"), play.PlaceOf("split")));
        play.Put("soil", "1");
        Assert.Null(play.PlaceOf("split"));
        Assert.Equal("soil", play.PartAt("1"));
    }

    [Fact]
    public void A_miss_shows_the_pegged_cards_clue_and_three_different_ones_offer_the_easier_hand()
    {
        var play = new HandPlay(HandSamples.Original, hasEasier: true);
        Lay(play, "split", "light", "sugar", "store", "grow");
        play.PutPeg("soil");
        Assert.False(play.Work());
        Assert.False(play.Work());
        Assert.Equal((1, "soil"), (play.Failures, play.ClueOf));
        Assert.Equal([HandSamples.Original.Parts.Single(p => p.Id == "soil").Clue], play.Clues);

        play.Put("soil", "5");
        play.Work();
        Assert.False(play.OffersEasier);
        play.Put("soil", "4");
        play.Work();
        Assert.True(play.OffersEasier);
    }

    [Fact]
    public async Task Settling_the_hand_opens_nothing_and_the_written_answer_does()
    {
        using var session = TutorialContent.Load("en_GB").StartSession(new ManualClock());
        var desk = new PuzzleDesk(session);
        var play = desk.Hand(Slot)!;
        Settle(play);
        Assert.True(play.Settled);
        Assert.False(session.Progress(Slot).Solved);
        Assert.Empty(session.Evidence);

        var answer = play.Hand.TurnAnswer;
        await desk.SubmitAsync(Slot, answer);
        Assert.True(session.Progress(Slot).Solved);
        Assert.Single(session.Evidence);

        var saved = session.Capture();
        Assert.Equal(answer, saved.Slots.Single(s => s.SlotId == Slot).Answer);
        using var resumed = TutorialContent.Load("en_GB").ResumeSession(new ManualClock(), saved);
        Assert.Equal(answer, resumed.Progress(Slot).Answer);
    }

    [Fact]
    public async Task The_easier_hand_is_taken_only_when_offered_and_keeps_the_draft()
    {
        using var session = TutorialContent.Load("en_GB").StartSession(new ManualClock());
        var desk = new PuzzleDesk(session);
        desk.SaveDraft(Slot, "half a thought");
        Assert.False(desk.TakeEasier(Slot));
        var play = desk.Hand(Slot)!;
        var ids = play.Hand.Parts.Select(p => p.Id).ToArray();
        play.PutPeg(ids[0]);
        for (var i = 0; i < HandPlay.FailuresBeforeEasier; i++)
        {
            Lay(play, [.. ids.Skip(i).Concat(ids.Take(i)).Take(5)]);
            Assert.False(play.Work());
        }

        Assert.True(desk.TakeEasier(Slot));
        var progress = session.Progress(Slot);
        Assert.Equal((PuzzleVersion.Remedial, 0, 0), (progress.Version, progress.HintLevel, progress.Attempts));
        Assert.Equal(4, desk.Hand(Slot)!.Hand.Parts.Count);
        Assert.Equal("half a thought", desk.Draft(Slot));
        using var resumed = TutorialContent.Load("en_GB").ResumeSession(new ManualClock(), session.Capture());
        Assert.Equal(PuzzleVersion.Remedial, resumed.Progress(Slot).Version);

        // A clue read on the first hand is still a clue when it is said back on the easier one.
        var clue = play.Clues[0];
        await desk.SubmitAsync(Slot, clue);
        Assert.False(session.Progress(Slot).Solved);
    }

    [Fact]
    public async Task A_hand_answered_with_a_sound_reason_against_its_key_is_withdrawn()
    {
        var tutorial = TutorialContent.Load("en_GB");
        using var session = InvestigationSession.Offline(tutorial.Case, tutorial.Template, tutorial.Compiled, new Doubter(), new ManualClock());
        Assert.NotNull(session.CurrentHand(Slot));
        Assert.Null(session.CurrentHand("slot1"));
        await session.SubmitAnswerAsync(Slot, "The key is wrong.", CancellationToken.None);
        Assert.True(session.Progress(Slot).Solved);
        Assert.Null(session.CurrentHand(Slot));
    }

    public static TheoryData<string> AllLocales => [.. Locales.All.Select(l => l.Code)];

    [Theory]
    [MemberData(nameof(AllLocales))]
    public async Task The_Tutorials_hands_can_be_played_and_answered_in_every_language(string locale)
    {
        var tutorial = TutorialContent.Load(locale);
        Assert.Equal(["run", "trays", "slats", "remove", "own"], tutorial.Case.Slots.Skip(1).Select(s => s.Original.Hand!.Mechanic));
        foreach (var (slot, puzzle, version) in tutorial.Case.Slots.Skip(1).SelectMany(s =>
            new[] { (s, s.Original, PuzzleVersion.Original), (s, s.Remedial, PuzzleVersion.Remedial) }))
        {
            var hand = HandChecks.Playable(puzzle, version == PuzzleVersion.Remedial)!;
            var idea = tutorial.Case.Ideas.Single(i => i.Id == slot.IdeaId);
            Assert.Equal(VerdictKind.Correct, (await Judge(hand.TurnAnswer, HandReport.Untouched)).Kind);
            Assert.NotEqual(VerdictKind.Correct, (await Judge(hand.Turn, HandReport.Untouched)).Kind);
            foreach (var part in HandMechanics.Find(hand.Mechanic)!.Cards(hand))
            {
                Assert.NotEqual(VerdictKind.Correct, (await Judge(part.Clue, HandReport.Untouched with { Shown = [part.Clue] })).Kind);
            }

            foreach (var hint in tutorial.JudgeContent.ForHand(idea.Id)!.Hints.Select(h => h[locale]))
            {
                Assert.NotEqual(VerdictKind.Correct, (await Judge(hint, HandReport.Untouched with { Shown = [hint] })).Kind);
            }

            Task<Verdict> Judge(string answer, HandReport report) =>
                tutorial.Judge.JudgeHandAsync(idea, puzzle, report, answer, version, 0, locale, CancellationToken.None);
        }
    }

    [Theory]
    [InlineData("slot3", "en_GB", "It's a rule, it stops you doing what you want. Otherwise it would be too easy.", true)]
    [InlineData("slot3", "en_GB", "In the second one with the limits, because without them there's no challenge.", true)]
    [InlineData("slot3", "en_GB", "It is about time.", false)]
    [InlineData("slot3", "en_GB", "The tray with the rules.", false)]
    [InlineData("slot3", "ar_EG", "دي قاعدة، من غيرها اللعبة تبقى سهلة قوي.", true)]
    [InlineData("slot3", "fr", "C'est une règle : sans elle le jeu serait trop facile.", true)]
    [InlineData("slot4", "en_GB", "Leave the left door open with a torch by it, people go to what they can see.", true)]
    [InlineData("slot4", "en_GB", "I would paint an arrow of light so they follow it.", true)]
    [InlineData("slot4", "en_GB", "I put up a sign.", false)]
    [InlineData("slot4", "en_GB", "I lock the other two.", false)]
    [InlineData("slot4", "es", "Ilumino la puerta izquierda y así el jugador va hacia la luz.", true)]
    [InlineData("slot4", "ar_EG", "هنوّر الباب الشمال بفانوس علشان عينه تروح عليه.", true)]
    [InlineData("slot5", "en_GB", "They stop reading because it's too hard for them at the start.", true)]
    [InlineData("slot5", "en_GB", "Most people quit, they haven't learned how to do it yet.", true)]
    [InlineData("slot5", "en_GB", "Nothing changes for the readers.", false)]
    [InlineData("slot5", "en_GB", "They are happy, because harder is better.", false)]
    [InlineData("slot5", "ru", "Они бросят книжку, потому что ещё не научились решать такие.", true)]
    [InlineData("slot5", "zh_CN", "他们会放弃，因为一开始就太难了。", true)]
    [InlineData("slot6", "en_GB", "Add a bell and some lamps, make it easier, then test it again with other people.", true)]
    [InlineData("slot6", "en_GB", "I make it easier.", false)]
    [InlineData("slot6", "en_GB", "I watch them again.", false)]
    [InlineData("slot6", "en_GB", "It is their fault, change nothing.", false)]
    [InlineData("slot6", "fr", "J'ajoute une lampe et un son, je simplifie, puis je regarde s'ils y arrivent encore.", true)]
    [InlineData("slot6", "zh_CN", "我加上灯光和声音，再请人试玩一次。", true)]
    public async Task Plain_answers_to_the_other_turns_are_judged_fairly(string slot, string locale, string answer, bool right)
    {
        using var session = TutorialContent.Load(locale).StartSession(new ManualClock());
        await session.SubmitAnswerAsync(slot, answer, CancellationToken.None);
        Assert.Equal(right, session.Progress(slot).Solved);
    }

    [Theory]
    [InlineData("en_GB", "He hits it again because he doesn't know if it worked, nothing told him.", true)]
    [InlineData("en_GB", "He thinks the table is broken and leaves, since there was no sound to tell him it counted.", true)]
    [InlineData("en_GB", "He hits it again.", false)]
    [InlineData("en_GB", "He waits for the bell.", false)]
    [InlineData("ar_EG", "هيضربها تاني لأنه مش عارف اتحسبت ولا لأ، مفيش صوت قاله.", true)]
    [InlineData("fr", "Il recommence, parce qu'il ne sait pas si ça a marché : aucun son ne lui répond.", true)]
    [InlineData("es", "Golpea otra vez porque no sabe si ha contado: no oye ninguna señal.", true)]
    [InlineData("ru", "Он бьёт ещё раз, потому что не знает, засчитано ли: сигнала не было.", true)]
    [InlineData("zh_CN", "他会再打一次，因为没有声音，他不知道有没有打中。", true)]
    public async Task Plain_answers_to_the_turn_are_judged_fairly(string locale, string answer, bool right)
    {
        using var session = TutorialContent.Load(locale).StartSession(new ManualClock());
        await session.SubmitAnswerAsync(Slot, answer, CancellationToken.None);
        Assert.Equal(right, session.Progress(Slot).Solved);
    }

    [Fact]
    public void A_version_4_save_loads_without_the_sentences_and_continues()
    {
        var game = SaveSamples.TutorialGame();
        var payload = JsonNode.Parse(SaveJson.Serialize(game))!["payload"]!.AsObject();
        foreach (var slot in payload["progress"]!["slots"]!.AsArray())
        {
            slot!.AsObject().Remove("answer");
        }

        payload["version"] = 4;
        var old = new JsonObject
        {
            ["format"] = SaveJson.Format,
            ["version"] = 4,
            ["sha256"] = SaveJson.Sha256(payload.ToJsonString()),
            ["payload"] = payload.DeepClone(),
        };
        var load = SaveJson.Deserialize(old.ToJsonString());

        Assert.Equal(SaveLoadStatus.Ok, load.Status);
        Assert.All(load.Game!.Progress.Slots, s => Assert.Null(s.Answer));
        using var resumed = SaveSamples.Tutorial.ResumeSession(new ManualClock(), load.Game.Progress);
        Assert.True(resumed.Progress("slot1").Solved);
        Assert.NotNull(resumed.CurrentHand(Slot));
    }

    /// <summary>An examiner that always finds the learner right and the key wrong.</summary>
    private sealed class Doubter : ILearningJudge
    {
        public Task<Verdict> JudgeAsync(
            TopicIdea idea, PuzzleContent puzzle, string answer, PuzzleVersion version, int currentHintLevel, string locale, CancellationToken ct) =>
            Task.FromResult(new Verdict(VerdictKind.Correct, "So it is.", null) { KeyWrong = true });

        public Task<AccusationVerdict> JudgeAccusationAsync(
            GeneratedCase c, IReadOnlyCollection<string> suspectIds, IReadOnlyList<string> revealedEvidenceText,
            IReadOnlyCollection<string> revealedEvidenceIds, string accusedId, string explanation,
            IReadOnlyDictionary<string, string>? displayNames, string locale, CancellationToken ct) => throw new NotSupportedException();
    }

    private static void Settle(HandPlay play)
    {
        var right = play.Mechanic.Arrangements(play.Hand).First(a => play.Mechanic.Accepts(play.Hand, a));
        foreach (var (part, place) in right.Places)
        {
            play.Put(part, place);
        }

        play.PutPeg(play.Hand.Parts[0].Id);
        play.Work();
    }

    private static void Lay(HandPlay play, params string[] ids)
    {
        foreach (var part in play.Hand.Parts)
        {
            play.Put(part.Id, null);
        }

        for (var i = 0; i < ids.Length; i++)
        {
            play.Put(ids[i], $"{i + 1}");
        }
    }
}
