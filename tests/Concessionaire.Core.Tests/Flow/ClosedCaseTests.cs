using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Case;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Save;
using Concessionaire.Core.Tests.Agents;
using Concessionaire.Core.Tests.Save;
using Concessionaire.Core.Tests.Tutorial;
using Xunit;

namespace Concessionaire.Core.Tests.Flow;

/// <summary>A closed case, as it is kept and as it is worded again. The offline one comes from a case played to its end.</summary>
public class ClosedCaseTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_name_alone_decides_whatever_the_reasons_were(bool sound)
    {
        var closed = Tutorial(accused: "samir");
        closed = closed with { Debrief = closed.Debrief with { Solved = sound } };

        Assert.True(closed.NameIsRight);
        Assert.False(Tutorial(accused: "gamal").NameIsRight);
    }

    [Fact]
    public void A_piece_is_found_when_anything_that_shows_its_fact_was()
    {
        var thread = new EvidenceEntry("velvet_thread", "A thread.", "samir", null, string.Empty) { FactId = "samir-3" };
        var closed = Tutorial() with { FoundFacts = [thread.FactId] };

        Assert.True(closed.HasFound(closed.Debrief.KillerChain.Single(p => p.EvidenceId == "samir-3")));
        Assert.False(closed.HasFound(closed.Debrief.KillerChain.Single(p => p.EvidenceId == "samir-5")));
    }

    [Theory]
    [InlineData("samir")]
    [InlineData("gamal")]
    public void An_offline_case_reads_back_as_it_was(string accused)
    {
        var closed = Tutorial("fr", accused) with { Step = ClosingStep.Report };

        var read = ClosedCaseJson.Deserialize(ClosedCaseJson.Serialize(closed))!.Worded(TutorialContent.Load("fr"));

        AssertSame(closed, read);
        Assert.Equal(ClosingStep.Report, read.Step);
    }

    [Fact]
    public void An_offline_case_is_kept_without_a_word_that_can_be_looked_up()
    {
        var closed = Tutorial("fr");

        var json = ClosedCaseJson.Serialize(closed);

        // Every letter beyond ASCII would be escaped, so the words are looked for in what is read back.
        var kept = ClosedCaseJson.Deserialize(json)!;
        Assert.All(kept.Debrief.KillerChain, p => Assert.Empty(p.Text));
        Assert.All(kept.Debrief.IdeasInFoundOrder.Concat(kept.Debrief.UnsolvedIdeas), i => Assert.Empty(i.Title + i.Explanation + i.Rubric));
        Assert.Empty(kept.Debrief.Feedback + kept.Topic + kept.InvestigatorName);
        Assert.Equal(closed.Names, kept.Names);
    }

    [Fact]
    public void An_offline_case_goes_on_in_another_language()
    {
        var kept = ClosedCaseJson.Deserialize(ClosedCaseJson.Serialize(Tutorial("fr")))!;

        AssertSame(Tutorial("ar_EG"), kept.Worded(TutorialContent.Load("ar_EG")));
    }

    [Fact]
    public void Every_verdict_of_the_offline_judge_is_said_again()
    {
        var closed = Tutorial();
        var judge = TutorialContent.Load("es").Judge;

        Assert.Equal(judge.AccusationFeedback("samir", true, true, "es"), Said(solved: true, "samir"));
        Assert.Equal(judge.AccusationFeedback("samir", true, false, "es"), Said(solved: false, "samir"));
        Assert.Equal(judge.AccusationFeedback("samir", false, false, "es"), Said(solved: false, "gamal"));

        string Said(bool solved, string accused) =>
            (closed with { Debrief = closed.Debrief with { Solved = solved, AccusedId = accused } }).Worded(TutorialContent.Load("es")).Debrief.Feedback;
    }

    [Fact]
    public void Another_case_or_another_killer_gives_no_words()
    {
        var closed = Tutorial();

        Assert.Throws<ArgumentException>(() => closed.Worded(TutorialContent.Load("en_GB", "gamal")));
        Assert.Throws<ArgumentException>(() => closed.Worded(TutorialContent.LoadCase(TutorialContent.SimpleMachinesId, "en_GB")));
        Assert.Throws<ArgumentException>(() => Campaign().Worded(TutorialContent.Load("en_GB")));
    }

    [Fact]
    public void A_written_case_keeps_the_words_of_its_model_and_looks_the_rest_up()
    {
        var closed = Campaign();

        var kept = ClosedCaseJson.Deserialize(ClosedCaseJson.Serialize(closed))!;
        Assert.All(kept.Debrief.KillerChain, p => Assert.Empty(p.Text));
        Assert.Equal(string.Empty, kept.Debrief.Confession);

        var read = kept.Worded(SaveSamples.Template, new Named(), "ru");
        Assert.Equal(closed.Topic, read.Topic);
        Assert.Equal(closed.InvestigatorName, read.InvestigatorName);
        Assert.Equal(closed.Debrief.Feedback, read.Debrief.Feedback);
        Assert.Equal(closed.Debrief.IdeasInFoundOrder.Select(i => i.Explanation), read.Debrief.IdeasInFoundOrder.Select(i => i.Explanation));
        Assert.Equal(closed.CaseLocale, read.CaseLocale);
        Assert.Equal("ru: case.secret.gamal", read.Debrief.Confession);
        Assert.Equal(["ru: case.evidence.gamal-2"], read.Debrief.KillerChain.Select(p => p.Text));
    }

    [Fact]
    public void A_report_is_kept_and_the_case_is_whole_without_one()
    {
        var report = new LearningReport(
            "لأن الخيط على المفصّلة.",
            [
                new LearningSlot("slot-1", "lever", PuzzleVersion.Remedial, Solved: true, 3)
                {
                    Answer = "It turns round the block.",
                    First = new FirstAnswer("It is heavy.", VerdictKind.Misconception, "Not the weight alone.", PuzzleVersion.Original),
                    HandTries = 4,
                    Questions = new SlotQuestions("Where does it turn?", "And here?"),
                },
                new LearningSlot("slot-2", "ramp", PuzzleVersion.Original, Solved: false, 0),
            ],
            ["samir-3", "velvet_thread"]);
        var read = Read(Tutorial() with { Report = report }).Report!;
        Assert.Equal(report.Explanation, read.Explanation);
        Assert.Equal(report.Slots, read.Slots);
        Assert.Equal(report.Found, read.Found);
        Assert.Null(Read(Tutorial()).Report);

        static ClosedCase Read(ClosedCase closed) => ClosedCaseJson.Deserialize(ClosedCaseJson.Serialize(closed))!;
    }

    [Fact]
    public void The_judges_word_on_a_first_answer_is_said_again_and_the_players_own_stay()
    {
        var first = new FirstAnswer("Put a long text on it.", VerdictKind.Misconception, "Not that.", PuzzleVersion.Original);
        var closed = Tutorial() with
        {
            Report = new LearningReport("Because of the glasses.", [new LearningSlot("slot4", "teaching-level", PuzzleVersion.Remedial, Solved: true, 2) { First = first, Answer = "By playing." }], []),
        };

        var french = TutorialContent.Load("fr");
        var read = ClosedCaseJson.Deserialize(ClosedCaseJson.Serialize(closed))!.Worded(french).Report!;

        var told = french.Judge.Feedback("teaching-level", french.Case.Slots[3].Original.Hand is not null, VerdictKind.Misconception, "fr");
        Assert.NotNull(told);
        Assert.Equal(first with { Told = told }, Assert.Single(read.Slots).First);
        Assert.Equal(("Because of the glasses.", "By playing."), (read.Explanation, read.Slots[0].Answer));
    }

    [Fact]
    public void A_broken_file_is_none()
    {
        var json = ClosedCaseJson.Serialize(Tutorial());

        Assert.Null(ClosedCaseJson.Deserialize(string.Empty));
        Assert.Null(ClosedCaseJson.Deserialize("[]"));
        Assert.Null(ClosedCaseJson.Deserialize(json[..^20]));
        Assert.Null(ClosedCaseJson.Deserialize(json.Replace("\"samir\"", "\"gamal\"", StringComparison.Ordinal)));
        Assert.Null(ClosedCaseJson.Deserialize(json.Replace("\"version\":1", "\"version\":2", StringComparison.Ordinal)));
    }

    /// <summary>The Game Development case with five puzzles solved, and <paramref name="accused"/> named; Samir did it.</summary>
    internal static ClosedCase Tutorial(string locale = "en_GB", string accused = "samir")
    {
        var offline = TutorialContent.Load(locale);
        using var context = new ManualSynchronizationContext();
        using var session = offline.StartSession(new ManualClock());
        foreach (var slot in offline.Case.Slots.Take(5))
        {
            Run(session.SubmitAnswerAsync(slot.SlotId, slot.Original.Hand?.TurnAnswer ?? slot.Original.ReferenceAnswer, CancellationToken.None));
        }

        var result = Run(session.AccuseAsync(accused, "Because of the glasses.", CancellationToken.None));
        return new ClosedCase
        {
            Mode = SaveMode.Tutorial,
            OfflineCaseId = offline.Info.Id,
            CaseHash = SaveJson.Sha256(SaveSamples.TutorialCaseJson),
            Debrief = result.Debrief!,
            Names = offline.Template.Agents.ToDictionary(id => id, InvestigationCast.NameKey),
            FoundFacts = [.. session.Evidence.Select(e => e.FactId)],
            Slots = offline.Template.Slots,
            Topic = offline.Case.Topic,
            InvestigatorName = offline.Case.InvestigatorName,
            CaseLocale = locale,
        };

        T Run<T>(Task<T> task)
        {
            context.RunUntil(() => task.IsCompleted);
            return task.GetAwaiter().GetResult();
        }
    }

    internal static ClosedCase Campaign()
    {
        var c = SaveSamples.Campaign;
        return new ClosedCase
        {
            Mode = SaveMode.Campaign,
            CaseHash = SaveJson.Sha256(SaveSamples.CampaignCaseJson),
            Debrief = new DebriefData(
                false, "gamal", "gamal", "The register would have told you more.",
                [new EvidenceEntry("gamal-2", "The tin.", "gamal", null, "slot2")],
                [c.Ideas[1], c.Ideas[0]],
                [.. c.Ideas.Skip(2).Select(i => i.Id)])
            {
                Confession = "I poisoned them.",
                UnsolvedIdeas = [.. c.Ideas.Skip(2)],
            },
            Names = SaveSamples.Template.Agents.ToDictionary(id => id, InvestigationCast.NameKey),
            FoundFacts = ["gamal-2"],
            Slots = SaveSamples.Template.Slots,
            Topic = c.Topic,
            InvestigatorName = c.InvestigatorName,
            CaseLocale = c.Locale,
        };
    }

    private static void AssertSame(ClosedCase expected, ClosedCase actual)
    {
        Assert.Equal((expected.Mode, expected.OfflineCaseId, expected.CaseHash), (actual.Mode, actual.OfflineCaseId, actual.CaseHash));
        Assert.Equal(expected.Names, actual.Names);
        Assert.Equal(expected.FoundFacts, actual.FoundFacts);
        Assert.Equal((expected.Topic, expected.InvestigatorName, expected.CaseLocale), (actual.Topic, actual.InvestigatorName, actual.CaseLocale));
        Assert.Equal(expected.Slots.Select(s => (s.Id, s.RoomId, s.Marker, s.Type)), actual.Slots.Select(s => (s.Id, s.RoomId, s.Marker, s.Type)));

        var (a, b) = (expected.Debrief, actual.Debrief);
        Assert.Equal((a.Solved, a.KillerId, a.AccusedId, a.Feedback, a.Confession), (b.Solved, b.KillerId, b.AccusedId, b.Feedback, b.Confession));
        Assert.Equal(a.KillerChain, b.KillerChain);
        Assert.Equal(a.UnsolvedIdeaIds, b.UnsolvedIdeaIds);
        Assert.Equal(Texts(a.IdeasInFoundOrder), Texts(b.IdeasInFoundOrder));
        Assert.Equal(Texts(a.UnsolvedIdeas), Texts(b.UnsolvedIdeas));

        static IEnumerable<(string, string, string)> Texts(IReadOnlyList<TopicIdea> ideas) => ideas.Select(i => (i.Id, i.Title, i.Explanation));
    }

    /// <summary>Gives every line as its language and its key.</summary>
    private sealed class Named : ILineText
    {
        public string Resolve(string lineId, string locale) => $"{locale}: {lineId}";
    }
}
