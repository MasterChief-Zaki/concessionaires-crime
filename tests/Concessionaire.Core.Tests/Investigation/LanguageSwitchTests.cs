using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Case;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Save;
using Concessionaire.Core.Tests.Agents;
using Concessionaire.Core.Tests.Save;
using Concessionaire.Core.Tests.Tutorial;
using Concessionaire.Core.Tutorial;
using Xunit;

namespace Concessionaire.Core.Tests.Investigation;

/// <summary>A change of language in the middle of a case: every authored word follows, and nothing else moves.</summary>
public sealed class LanguageSwitchTests : IDisposable
{
    private const string Mistake = "?? ...";
    private const string Draft = "Half of an answer";
    private const string OwnLine = "my own line";
    private static readonly string[] Codes = [.. Locales.All.Select(l => l.Code)];
    private static readonly string[] Slots = ["slot1", "slot2", "slot3", "slot4", "slot5", "slot6"];
    private static readonly ConcurrentDictionary<(string Case, string Killer), Dictionary<string, TutorialCase>> Loaded = new();
    private readonly ManualSynchronizationContext _context = new();

    public static TheoryData<string, string> Cases()
    {
        var data = new TheoryData<string, string>();
        foreach (var id in TutorialContent.CaseIds)
        {
            data.Add(id, "gamal");
            data.Add(id, "samir");
        }

        return data;
    }

    public void Dispose() => _context.Dispose();

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task A_half_played_case_changes_between_all_languages_and_keeps_its_state_to_the_byte(string caseId, string killer)
    {
        var loaded = Languages(caseId, killer);
        foreach (var from in Codes)
        {
            foreach (var to in Codes.Where(t => t != from))
            {
                using var session = loaded[from].StartSession(new ManualClock());
                var desk = new PuzzleDesk(session);
                var transcript = new ConversationTranscript(session.Line);
                session.PlayerHeard += m => transcript.Add(m);
                await PlayHalf(session, desk);
                var state = State(session);
                var hands = Hands(session);
                var talk = transcript.Lines.ToList();
                Assert.Equal(4, talk.Count);

                session.Reword(loaded[to].Case, loaded[to].Compiled);

                Assert.Equal(state, State(session));
                Assert.Equal(hands, Hands(session));
                AssertWorded(session, desk, loaded[to]);
                Assert.Equal(talk.Select(l => (l.SpeakerId, l.Kind)), transcript.Lines.Select(l => (l.SpeakerId, l.Kind)));
                Assert.All(transcript.Lines.Zip(talk), l => Assert.NotEqual(l.Second.Text, l.First.Text));

                session.Reword(loaded[from].Case, loaded[from].Compiled);

                Assert.Equal(state, State(session));
                Assert.Equal(hands, Hands(session));
                AssertWorded(session, desk, loaded[from]);
                Assert.Equal(talk, transcript.Lines);

                // On in the other language, over a save and to the end.
                session.Reword(loaded[to].Case, loaded[to].Compiled);
                using var resumed = loaded[to].ResumeSession(new ManualClock(), SaveJson.Deserialize(State(session)).Game!.Progress, locale: to);
                Assert.Equal(state, State(resumed));
                Assert.Equal(Open(hands), Open(Hands(resumed)));
                AssertFinished(await Finish(session, loaded[to]), loaded[to], from, killer);
                AssertFinished(await Finish(resumed, loaded[to]), loaded[to], from, killer);

                // A solved hand is not saved: it lies fresh after loading.
                IEnumerable<string?> Open(List<string?> all) => all.Where((_, i) => !session.Progress(Slots[i]).Solved);
            }
        }
    }

    /// <summary>Every kind of hand and machine, worked and then put into each other language.</summary>
    [Theory]
    [MemberData(nameof(Mechanics))]
    public void Every_kind_of_hand_stays_as_it_lies_with_new_words(string mechanic)
    {
        var loaded = Codes.ToDictionary(l => l, l =>
        {
            var (info, read) = HandSample.Lay(TutorialContent.GameDevelopment, TutorialContent.Read, mechanic);
            return TutorialCase.Load(read, info, l, new Bare(), "samir");
        });
        using var session = loaded["en_GB"].StartSession(new ManualClock());
        var slot = loaded["en_GB"].Case.Slots.First(s => s.Original.Hand?.Mechanic == mechanic).SlotId;
        Work(session.HandInPlay(slot)!);
        var state = State(session);
        var hands = Hands(session);
        foreach (var to in Codes.Append("en_GB").Skip(1))
        {
            var before = session.HandInPlay(slot)!;
            session.Reword(loaded[to].Case, loaded[to].Compiled);

            var hand = loaded[to].Case.Slots.Single(s => s.SlotId == slot).Original.Hand!;
            var play = session.HandInPlay(slot)!;
            Assert.NotSame(before, play);
            Assert.Same(play, session.HandInPlay(slot));
            Assert.Equal((hand.Turn, hand.About), (play.Hand.Turn, play.Hand.About));
            Assert.All(hand.Parts, p => Assert.Equal((p.Text, p.Clue), (play.Hand.TextOf(p.Id), play.Hand.Parts.Single(h => h.Id == p.Id).Clue)));
            Assert.Equal(hands, Hands(session));
            Assert.Equal(state, State(session));
        }
    }

    public static TheoryData<string> Mechanics() => new(HandMechanics.All.Select(m => m.Id));

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Right_answers_count_in_the_language_the_case_was_changed_to(string caseId, string killer)
    {
        var loaded = Languages(caseId, killer);
        foreach (var from in Codes)
        {
            foreach (var to in Codes.Where(t => t != from && (from == "es" || t == "es")))
            {
                using var session = loaded[from].StartSession(new ManualClock());
                session.Reword(loaded[to].Case, loaded[to].Compiled);
                foreach (var slot in Slots)
                {
                    Assert.Equal(VerdictKind.Correct, await Answer(session, slot, Right(loaded[to], session, slot)));
                }
            }
        }
    }

    /// <summary>The question is still the Spanish one, so its Spanish answer is right, whatever the menus speak.</summary>
    [Fact]
    public async Task An_answer_is_judged_by_the_language_its_question_stands_in_and_told_in_the_players()
    {
        var spanish = TutorialContent.Load("es");
        using var session = spanish.StartSession(new ManualClock());
        session.Locale = "en_GB";
        foreach (var slot in Slots)
        {
            var result = await session.SubmitAnswerAsync(slot, Right(spanish, session, slot), CancellationToken.None);
            Assert.Equal(VerdictKind.Correct, result.Verdict!.Kind);
            Assert.Contains(spanish.JudgeContent.Slots.Concat(spanish.JudgeContent.Hands), j => j.Feedback.Correct["en_GB"] == result.Verdict.Feedback);
        }

        var judge = spanish.JudgeContent.AccusationFor("samir")!;
        var accused = await session.AccuseAsync("samir", judge.Groups[0].Terms["es"][0] + " " + judge.Groups[1].Terms["es"][0], CancellationToken.None);
        Assert.True(accused.Debrief!.Solved);
        Assert.Equal(judge.Feedback.Solved["en_GB"], accused.Debrief.Feedback);
    }

    [Fact]
    public async Task What_the_player_wrote_in_Spanish_is_judged_by_the_new_languages_rules()
    {
        var spanish = TutorialContent.Load("es");
        var english = TutorialContent.Load("en_GB");
        using var session = spanish.StartSession(new ManualClock());
        var answer = spanish.Case.Slots[0].Original.ReferenceAnswer;
        session.Reword(english.Case, english.Compiled);

        var expected = StaticLearningJudge.Classify(
            english.JudgeContent.For(english.Case.Slots[0].IdeaId)!, english.Case.Slots[0].Original, answer, "en_GB");
        Assert.NotEqual(VerdictKind.Correct, expected);
        Assert.Equal(expected, await Answer(session, "slot1", answer));
    }

    /// <summary>With every earlier puzzle solved, all the cards are the player's sentences: only the question is authored.</summary>
    [Fact]
    public async Task The_closing_hand_asks_in_the_new_language_though_its_cards_stay_the_same()
    {
        var english = TutorialContent.Load("en_GB");
        var french = TutorialContent.Load("fr");
        using var session = english.StartSession(new ManualClock());
        foreach (var slot in Slots.Take(5))
        {
            await Answer(session, slot, Right(english, session, slot));
        }

        var cards = session.HandInPlay("slot6")!.Hand.Parts;
        session.Reword(french.Case, french.Compiled);

        var play = session.HandInPlay("slot6")!;
        Assert.Equal(cards, play.Hand.Parts);
        Assert.Equal(french.Case.Slots[5].Original.Hand!.Turn, play.Hand.Turn);
    }

    [Fact]
    public void Another_case_another_killer_or_another_structure_is_refused_and_changes_nothing()
    {
        var english = TutorialContent.Load("en_GB");
        using var session = english.StartSession(new ManualClock());
        var state = State(session);
        var french = TutorialContent.Load("fr");
        var machines = TutorialContent.LoadCase(TutorialContent.SimpleMachinesId, "fr");
        var gamal = TutorialContent.Load("fr", "gamal");
        var c = french.Case;
        var hand = c.Slots.First(s => s.Original.Hand is not null);

        Assert.Throws<ArgumentException>(() => session.Reword(machines.Case, machines.Compiled));
        Assert.Throws<ArgumentException>(() => session.Reword(gamal.Case, gamal.Compiled));
        Refused(c with { Slots = [c.Slots[1], c.Slots[0], .. c.Slots.Skip(2)] });
        Refused(c with { Slots = [c.Slots[0] with { IdeaId = c.Slots[1].IdeaId }, .. c.Slots.Skip(1)] });
        Refused(c with { Slots = [.. c.Slots.Select(s => s != hand ? s : s with { Original = s.Original with { Hand = s.Original.Hand! with { Parts = [.. s.Original.Hand.Parts.Skip(1)] } } })] });
        Refused(c with { Slots = [.. c.Slots.Select(s => s != hand ? s : s with { Original = s.Original with { Hand = null } })] });

        Assert.Equal("en_GB", session.Locale);
        Assert.Equal(state, State(session));
        Assert.Equal(english.Case.Slots[0].Original.Question, session.CurrentPuzzle("slot1").Question);

        void Refused(GeneratedCase other) => Assert.Throws<ArgumentException>(() => session.Reword(other, french.Compiled));
    }

    [Fact]
    public void A_knight_in_the_middle_of_his_walk_stays_where_he_stands()
    {
        var hand = new PuzzleHand("knight", [], "Where may he go?", "Here.");
        var play = (KnightPlay)HandPlay.For(hand);
        play.TurnTag();
        play.Put("5", KnightMechanic.Ivory);
        play.Jump(play.Legal[0]);
        play.Jump(play.Legal[1]);

        var anew = (KnightPlay)HandPlay.For(hand with { Turn = "Où peut-il aller ?" });
        anew.TakeOver(play);

        Assert.Equal(play.Path, anew.Path);
        Assert.Equal(3, anew.Path.Count);
        Assert.True(anew.TagHangs);
        Assert.Equal(play.Marked("5"), anew.Marked("5"));
    }

    /// <summary>The case in every language, loaded once.</summary>
    private static Dictionary<string, TutorialCase> Languages(string caseId, string killer) =>
        Loaded.GetOrAdd((caseId, killer), k => Codes.ToDictionary(l => l, l => TutorialContent.LoadCase(k.Case, l, k.Killer)));

    /// <summary>
    /// One puzzle solved, one through its hand after two misses, one on its easier page after a mistake, two hands moved,
    /// a line written on a card, a draft, a find in the house and two questions asked.
    /// </summary>
    private static async Task PlayHalf(InvestigationSession session, PuzzleDesk desk)
    {
        await desk.SubmitAsync("slot4", Mistake);
        await desk.SubmitAsync("slot4", Mistake);
        await desk.SubmitAsync("slot1", session.CurrentHand("slot1")?.TurnAnswer ?? session.CurrentPuzzle("slot1").ReferenceAnswer);
        desk.SaveDraft("slot5", Draft);

        var solved = false;
        foreach (var slot in Slots.Skip(1).Where(s => !session.Progress(s).Solved))
        {
            if (session.HandInPlay(slot) is not { } hand)
            {
                continue;
            }

            if (!solved && hand.Mechanic is { CanBeWorked: true, IsMachine: false })
            {
                solved = true;
                foreach (var miss in hand.Mechanic.Arrangements(hand.Hand).Where(a => !hand.Mechanic.Accepts(hand.Hand, a)).Take(2).ToList())
                {
                    Lay(hand, miss);
                }

                Lay(hand, hand.Mechanic.Arrangements(hand.Hand).First(a => hand.Mechanic.Accepts(hand.Hand, a)));
                Assert.Equal(3, hand.SettledAt);
                await desk.SubmitAsync(slot, hand.Hand.TurnAnswer);
                Assert.Equal(3, session.Progress(slot).HandTries);
            }
            else
            {
                Work(hand);
            }
        }

        // The Simple Machines case is played on paper.
        Assert.Equal(Slots.Any(s => session.CurrentHand(s) is not null), solved);
        Assert.True(session.DiscoverSceneEvidence(session.SceneEvidence[0].Id));
        Assert.True(session.RecordDetail("earring.thread"));
        foreach (var npc in new[] { "samir", "nawal" })
        {
            Assert.Null(session.Ask(npc, session.MenuFor(npc)[^1].Id).Rejection);
            session.Update(0.1);
            session.Update(0.1);
        }

        session.LeaveConversation();
    }

    /// <summary>Marks and runs a machine; moves cards about, takes one off again, and works what can be worked.</summary>
    private static void Work(HandPlay hand)
    {
        if (hand is MachinePlay machine)
        {
            foreach (var mark in machine.Machine.Settings(hand.Hand).Concat(machine.Machine.Marks(hand.Hand)))
            {
                machine.Put(mark.Id, mark.Values[^1]);
            }

            machine.Work();
            return;
        }

        foreach (var (card, i) in hand.Cards.Reverse().Select((c, i) => (c, i)))
        {
            hand.Put(card.Id, hand.Places[i % hand.Places.Count]);
        }

        hand.PutPeg(hand.Cards[0].Id);
        hand.Work();
        hand.Put(hand.Cards[^1].Id, null);
        if (hand.Hand.Open.Count > 0)
        {
            hand.Write(hand.Hand.Open[0], OwnLine);
        }
    }

    private static void Lay(HandPlay play, HandArrangement arrangement)
    {
        foreach (var (part, place) in arrangement.Places)
        {
            play.Put(part, place);
        }

        play.PutPeg(play.Cards[0].Id);
        play.Work();
    }

    private static string State(InvestigationSession session) =>
        SaveJson.Serialize(SaveSamples.TutorialGame() with { Progress = session.Capture() });

    private static List<string?> Hands(InvestigationSession session) => [.. Slots.Select(slot => session.HandInPlay(slot) is not { } play ? null
        : string.Join('/', play.Arrangement.Signature, play.Settled, play.SettledAt, play.Failures, play.Peg, play.ClueOf, play.Clues.Count, play.OffersEasier, string.Join(',', play.Lines)))];

    private static void AssertWorded(InvestigationSession session, PuzzleDesk desk, TutorialCase wanted)
    {
        var locale = wanted.Case.Locale;
        Assert.Equal(locale, session.Locale);
        Assert.Equal(wanted.Case.InvestigatorName, session.InvestigatorName);
        foreach (var slot in wanted.Case.Slots)
        {
            var puzzle = slot.On(session.Progress(slot.SlotId).Version);
            Assert.Same(puzzle, session.CurrentPuzzle(slot.SlotId));
            if (puzzle.Hand is not { } hand)
            {
                continue;
            }

            var play = session.HandInPlay(slot.SlotId)!;
            Assert.Equal(hand.Turn, play.Hand.Turn);
            Assert.All(hand.Parts, p => Assert.Equal((p.Text, p.Clue), (play.TextOf(p.Id), play.Cards.First(c => c.Id == p.Id).Clue)));
            foreach (var open in play.Hand.Open)
            {
                var title = wanted.Case.Ideas.Single(i => i.Id == wanted.Case.Slots.Single(s => s.SlotId == open).IdeaId).Title;
                Assert.StartsWith(title[..Math.Min(title.Length, 20)], play.TextOf(open), StringComparison.Ordinal);
            }

            if (play.Hand.Open.Count > 0)
            {
                Assert.EndsWith(OwnLine, play.TextOf(play.Hand.Open[0]), StringComparison.Ordinal);
            }
        }

        Assert.NotEmpty(session.Evidence);
        var pieces = wanted.Template.Evidence[wanted.Case.KillerId].Concat(session.SceneEvidence).ToDictionary(p => p.Id);
        Assert.All(session.Evidence, e => Assert.Equal(wanted.Text.Resolve(pieces[e.EvidenceId].TextKey, locale), e.Text));
        Assert.Equal(session.Evidence.Select(e => e.EvidenceId).Order(), session.Board().SelectMany(c => c.Cards).Select(c => c.Entry.EvidenceId).Order());
        Assert.All(session.Board().SelectMany(c => c.Cards), c => Assert.Contains(c.Entry, session.Evidence));
        Assert.All(wanted.Case.NpcLines, l => Assert.Equal((l.Question, l.Answer), (session.Line("gen.q." + l.NpcId), session.Line("gen.a." + l.NpcId))));

        // The verdict and the hint already given, and the draft.
        var idea = wanted.Case.Slots[3].IdeaId;
        var judge = (session.CurrentHand("slot4") is null ? null : wanted.JudgeContent.ForHand(idea)) ?? wanted.JudgeContent.For(idea)!;
        var verdict = desk.LastVerdict("slot4")!;
        Assert.Equal((judge.Feedback.Misconception[locale], judge.Hints[0][locale]), (verdict.Feedback, verdict.Hint));
        Assert.Equal(Draft, desk.Draft("slot5"));
    }

    private static async Task<ClosedCase> Finish(InvestigationSession session, TutorialCase tutorial)
    {
        foreach (var slot in Slots.Where(s => !session.Progress(s).Solved))
        {
            Assert.Equal(VerdictKind.Correct, await Answer(session, slot, Right(tutorial, session, slot)));
        }

        var locale = tutorial.Case.Locale;
        var judge = tutorial.JudgeContent.AccusationFor(tutorial.Case.KillerId)!;
        var result = await session.AccuseAsync(
            tutorial.Case.KillerId, judge.Groups[0].Terms[locale][0] + " " + judge.Groups[1].Terms[locale][0], CancellationToken.None);
        return new ClosedCase
        {
            Mode = SaveMode.Tutorial,
            OfflineCaseId = tutorial.Info.Id,
            CaseHash = "-",
            Debrief = result.Debrief!,
            Names = new Dictionary<string, string>(),
            FoundFacts = [],
            Slots = tutorial.Template.Slots,
            Topic = tutorial.Case.Topic,
            InvestigatorName = tutorial.Case.InvestigatorName,
            CaseLocale = locale,
            Report = result.Debrief!.Report,
        };
    }

    /// <summary>The closed case and its report in the language it was finished in, and again in <paramref name="other"/>.</summary>
    private static void AssertFinished(ClosedCase closed, TutorialCase tutorial, string other, string killer)
    {
        AssertReport(closed, tutorial);
        var elsewhere = Languages(tutorial.Info.Id, killer)[other];
        AssertReport(ClosedCaseJson.Deserialize(ClosedCaseJson.Serialize(closed))!.Worded(elsewhere), elsewhere);
    }

    private static void AssertReport(ClosedCase closed, TutorialCase tutorial)
    {
        var c = tutorial.Case;
        var judge = tutorial.JudgeContent;
        Assert.True(closed.Debrief.Solved);
        Assert.Equal(judge.AccusationFor(c.KillerId)!.Feedback.Solved[c.Locale], closed.Debrief.Feedback);
        Assert.All(closed.Debrief.KillerChain, e => Assert.Equal(
            tutorial.Text.Resolve(tutorial.Template.Evidence[c.KillerId].Single(p => p.Id == e.EvidenceId).TextKey, c.Locale), e.Text));

        var report = ReportContent.Of(closed.Report!, closed.Debrief, tutorial.Template, tutorial.Text, c.Locale, c);
        Assert.Equal(c.Slots.Select(s => c.Ideas.Single(i => i.Id == s.IdeaId)).Select(i => (i.Title, i.Explanation)), report.Ideas.Select(i => (i.Title, i.Explanation)));
        Assert.Equal(c.Slots.Any(s => s.Original.Hand is not null), report.Ideas.Any(i => i.HandTries == 3));
        var corrected = Assert.Single(report.Corrections);
        var idea = c.Slots[3].IdeaId;
        var said = (HandChecks.Playable(c.Slots[3].Original, easier: false) is null ? null : judge.ForHand(idea)) ?? judge.For(idea)!;
        Assert.Equal(new FirstAnswer(Mistake, VerdictKind.Misconception, said.Feedback.Misconception[c.Locale], PuzzleVersion.Original), corrected.First);
    }

    private static async Task<VerdictKind> Answer(InvestigationSession session, string slot, string answer) =>
        (await session.SubmitAnswerAsync(slot, answer, CancellationToken.None)).Verdict!.Kind;

    private static string Right(TutorialCase tutorial, InvestigationSession session, string slot)
    {
        var puzzle = tutorial.Case.Slots.Single(s => s.SlotId == slot).On(session.Progress(slot).Version);
        return session.CurrentHand(slot) is null ? puzzle.ReferenceAnswer : puzzle.Hand!.TurnAnswer;
    }

    private sealed class Bare : ILineText
    {
        public string Resolve(string lineId, string locale) => $"[PLACEHOLDER {lineId}]";
    }
}
