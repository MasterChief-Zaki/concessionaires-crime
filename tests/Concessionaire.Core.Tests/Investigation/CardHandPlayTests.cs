using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Save;
using Concessionaire.Core.Tests.Case;
using Concessionaire.Core.Tests.Save;
using Concessionaire.Core.Tests.Tutorial;
using Xunit;

namespace Concessionaire.Core.Tests.Investigation;

/// <summary>Playing the card puzzles beyond The Run, and keeping how a hand lies in the save.</summary>
public class CardHandPlayTests
{
    private const string RunSlot = "slot2";
    private const string LastSlot = "slot6";

    [Fact]
    public void Every_hand_settles_on_its_key_and_a_miss_shows_one_clue()
    {
        foreach (var (hand, _, _, _, _) in CardHandSamples.All)
        {
            var play = new HandPlay(hand, hasEasier: true);
            var wrong = play.Mechanic.Arrangements(hand).Where(a => !play.Mechanic.Accepts(hand, a)).Take(HandPlay.FailuresBeforeEasier).ToList();
            foreach (var arrangement in wrong)
            {
                Assert.False(play.CanWork && play.Failures == 0);
                Lay(play, arrangement);
                Assert.Equal(arrangement.Signature, play.Arrangement.Signature);
                if (play.Mechanic.UsesPeg)
                {
                    Assert.True(play.Peg is not null || !play.CanWork);
                    play.PutPeg(hand.Parts[1].Id);
                }

                Assert.False(play.Work());
                Assert.Contains(play.Cards.Single(c => c.Id == play.ClueOf).Clue, play.Clues);
            }

            Assert.True(play.OffersEasier);
            Lay(play, CardHandSamples.Right(hand));
            Assert.True(play.Work());
            Assert.True(play.Settled);
        }
    }

    [Fact]
    public void Without_a_peg_the_clue_comes_from_the_card_last_changed()
    {
        var play = new HandPlay(CardHandSamples.Remove);
        foreach (var part in play.Cards)
        {
            play.Put(part.Id, "same");
        }

        play.Put("water", "fails");
        Assert.True(play.CanWork);
        play.Work();
        Assert.Equal("water", play.ClueOf);
    }

    [Fact]
    public void A_card_marked_from_the_start_cannot_be_moved()
    {
        var play = new HandPlay(CardHandSamples.EasierRemove);
        Assert.Equal("fails", play.PlaceOf("yeast"));
        play.Put("yeast", "same");
        play.Put("yeast", null);
        Assert.Equal("fails", play.PlaceOf("yeast"));
        play.Put("warm", "weaker");
        play.Put("tin", "same");
        Assert.True(play.Work());
    }

    [Fact]
    public void One_slat_is_out_one_repair_hangs_and_any_number_fall()
    {
        var play = new HandPlay(CardHandSamples.Slats);
        play.Put("mass", "out");
        play.Put("sucks", "out");
        Assert.Null(play.PlaceOf("mass"));
        play.Put("never", "hung");
        play.Put("equal", "hung");
        Assert.Null(play.PlaceOf("never"));
        play.Put("sun", "falls");
        play.Put("light", "falls");
        Assert.False(play.Work());
        Assert.Equal("light", play.ClueOf);
        play.Put("light", null);
        Assert.True(play.Work());
    }

    [Fact]
    public async Task How_the_cards_lie_the_peg_the_tries_and_the_clues_come_back_after_loading()
    {
        using var session = TutorialContent.Load("en_GB").StartSession(new ManualClock());
        var play = session.HandInPlay(RunSlot)!;
        Assert.Empty(session.Capture().Hands);
        var ids = play.Hand.Parts.Select(p => p.Id).ToArray();
        for (var i = 0; i < 5; i++)
        {
            play.Put(ids[i], $"{i + 1}");
        }

        play.PutPeg(ids[3]);
        play.Work();
        play.Put(ids[0], "2");
        play.Work();

        // Through the file, into another language, and through a second save before the paper is opened again.
        var game = SaveSamples.TutorialGame() with { Progress = session.Capture() };
        var loaded = SaveJson.Deserialize(SaveJson.Serialize(game)).Game!.Progress;
        using var first = TutorialContent.Load("fr").ResumeSession(new ManualClock(), loaded);
        using var resumed = TutorialContent.Load("fr").ResumeSession(new ManualClock(), first.Capture());
        var desk = new PuzzleDesk(resumed);

        // The clue counts as read even while the hand is not laid out: saying it back opens nothing.
        await desk.SubmitAsync(RunSlot, resumed.CurrentHand(RunSlot)!.Parts.Single(p => p.Id == ids[3]).Clue);
        Assert.False(resumed.Progress(RunSlot).Solved);

        using var again = TutorialContent.Load("fr").ResumeSession(new ManualClock(), loaded);
        var back = new PuzzleDesk(again).Hand(RunSlot)!;
        Assert.Equal(play.Arrangement.Signature, back.Arrangement.Signature);
        Assert.Equal((play.Peg, play.ClueOf, 2, false), (back.Peg, back.ClueOf, back.Failures, back.Settled));
        Assert.Equal([back.Hand.Parts.Single(p => p.Id == ids[3]).Clue], back.Clues);
    }

    [Fact]
    public void A_settled_hand_stays_settled_and_a_changed_one_drops_what_no_longer_fits()
    {
        var play = new HandPlay(CardHandSamples.Slats);
        Lay(play, CardHandSamples.Right(play.Hand));
        play.Work();
        var save = play.Capture("slot4", PuzzleVersion.Original)!;
        var back = new HandPlay(CardHandSamples.Slats);
        back.Restore(save);
        Assert.True(back.Settled);

        var other = new HandPlay(CardHandSamples.Trays);
        other.Restore(save with { Peg = "mass", ClueOf = "sun", Read = ["sun", "whale"], Places = new Dictionary<string, string> { ["whale"] = "out", ["hen"] = "b" } });
        Assert.False(other.Settled);
        Assert.Null(other.Peg);
        Assert.Null(other.ClueOf);
        Assert.Equal("hen=b", other.Arrangement.Signature);
        Assert.Single(other.Clues);
    }

    [Fact]
    public void A_version_6_save_loads_with_the_cards_on_the_table()
    {
        var game = SaveSamples.TutorialGame();
        var payload = JsonNode.Parse(SaveJson.Serialize(game))!["payload"]!.AsObject();
        payload["progress"]!.AsObject().Remove("hands");
        payload["version"] = 6;
        var old = new JsonObject
        {
            ["format"] = SaveJson.Format,
            ["version"] = 6,
            ["sha256"] = SaveJson.Sha256(payload.ToJsonString()),
            ["payload"] = payload.DeepClone(),
        };
        var load = SaveJson.Deserialize(old.ToJsonString());
        Assert.Equal(SaveLoadStatus.Ok, load.Status);
        Assert.Empty(load.Game!.Progress.Hands);
    }

    [Fact]
    public async Task The_closing_puzzle_lays_the_players_own_sentences_and_only_the_answer_opens_it()
    {
        var tutorial = TutorialContent.Load("en_GB");
        using var session = tutorial.StartSession(new ManualClock());
        var desk = new PuzzleDesk(session);
        var early = desk.Hand(LastSlot)!;
        Assert.Equal(5, early.Cards.Count);
        Assert.Equal(2, early.Places.Count);
        Assert.Equal(tutorial.Case.Ideas[0].Title, early.TextOf("slot1"));
        early.Put("slot1", "1");
        early.Write("slot1", "  it goes round and round  ");
        Assert.EndsWith(": it goes round and round", early.TextOf("slot1"), StringComparison.Ordinal);

        foreach (var slot in new[] { "slot2", "slot3", "slot4" })
        {
            await desk.SubmitAsync(slot, desk.Hand(slot)?.Hand.TurnAnswer ?? session.CurrentPuzzle(slot).ReferenceAnswer);
            Assert.True(session.Progress(slot).Solved, slot);
        }

        var play = desk.Hand(LastSlot)!;
        Assert.Same(play, desk.Hand(LastSlot));
        Assert.Equal(3, play.Places.Count);
        Assert.Equal("1", play.PlaceOf("slot1"));
        Assert.StartsWith(play.TextOf("slot3").TrimEnd('…'), session.Progress("slot3").Answer, StringComparison.Ordinal);
        Assert.False(play.CanWork);
        Assert.False(play.Work());

        // Repeating a card is no answer, and a miss names a useful card not laid.
        var solved = session.Evidence.Count;
        await desk.SubmitAsync(LastSlot, session.Progress("slot3").Answer!);
        Assert.False(session.Progress(LastSlot).Solved);
        Assert.Contains(play.ClueOf, play.Hand.Uses!);
        Assert.Null(play.PlaceOf(play.ClueOf!));
        Assert.NotNull(desk.Hand(LastSlot)!.ClueOf);

        await desk.SubmitAsync(LastSlot, desk.Hand(LastSlot)!.Hand.TurnAnswer);
        Assert.True(session.Progress(LastSlot).Solved);
        Assert.Equal(solved + 1, session.Evidence.Count);
        play.ShowRight();
        Assert.True(play.IsComplete);
    }

    private static void Lay(HandPlay play, HandArrangement arrangement)
    {
        foreach (var card in play.Cards)
        {
            play.Put(card.Id, null);
        }

        foreach (var (part, place) in arrangement.Places)
        {
            play.Put(part, place);
        }
    }
}
