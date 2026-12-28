using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Case;
using Concessionaire.Core.Content;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Save;
using Concessionaire.Core.Tests.Agents;
using Concessionaire.Core.Tests.Save;
using Concessionaire.Core.Tests.Tutorial;
using Concessionaire.Core.Tutorial;
using Xunit;
using FakeChatModel = Concessionaire.Core.Tests.Agents.FakeChatModel;

namespace Concessionaire.Core.Tests.Investigation;

/// <summary>The report on a finished case, from real sessions and from made ones for its rules.</summary>
public sealed class ReportContentTests
{
    private const string Mistake = "Put a long text on the first screen.";
    private const string Said = "His cigarette case held white crystals, and the ledger says he was no longer paid.";

    private static readonly TutorialCase English = TutorialContent.Load("en_GB");

    [Fact]
    public async Task A_played_case_gives_every_line_of_the_sheet()
    {
        var debrief = await Play(English, accused: "samir");
        var content = Content(debrief, English);

        Assert.Equal(["slot1", "slot2", "slot3", "slot4", "slot5", "slot6"], content.Ideas.Select(i => i.SlotId));
        Assert.Equal([1, 2, 3, 4, 5, 6], content.Ideas.Select(i => i.Number));
        Assert.Equal(["grand_hall", "library", "office", "upper_landing", "library", "grand_hall"], content.Ideas.Select(i => i.RoomId));
        Assert.Equal(
            [IdeaState.AtFirstAnswer, IdeaState.AtLaterAnswer, IdeaState.AtFirstAnswer, IdeaState.AtLaterAnswer, IdeaState.NotSolved, IdeaState.NotAnswered],
            content.Ideas.Select(i => i.State));
        Assert.Equal((4, 2, 2), (content.Understood, content.AtFirstAnswer, content.PutRightLater));
        Assert.Equal(content.Understood, content.AtFirstAnswer + content.PutRightLater);
        Assert.Equal(LearningMark.VeryGood, content.Mark);
        Assert.Equal((2, 4), (content.ProofFound, content.Proof.Count));

        // The idea and its question are the case's; the answers and what was said of them are kept.
        var teaching = content.Ideas[3];
        var slot = English.Case.Slots[3];
        Assert.Equal(English.Case.Ideas.Single(i => i.Id == slot.IdeaId).Title, teaching.Title);
        Assert.Equal((Mistake, VerdictKind.Misconception), (teaching.First!.Answer, teaching.First.Kind));
        Assert.NotEmpty(teaching.First.Told);
        Assert.Equal(slot.Original.Hand!.Turn, teaching.Question);
        Assert.Equal(slot.Remedial.Hand!.Turn, teaching.LastQuestion);
        Assert.Equal(slot.Remedial.Hand.TurnAnswer, teaching.Answer);
        Assert.True(teaching.AnotherWay);
        Assert.All(content.Ideas.Where(i => i.Number != 4), i => Assert.False(i.AnotherWay));
        Assert.Equal(Said, content.Explanation);
        Assert.Equal(debrief.Feedback, content.Feedback);
    }

    [Fact]
    public async Task The_same_report_is_made_again_in_another_language()
    {
        var debrief = await Play(English, accused: "gamal");
        foreach (var locale in Locales.All.Select(l => l.Code))
        {
            var other = TutorialContent.Load(locale);
            var content = Content(debrief, other);

            Assert.Equal(other.Case.Ideas.Select(i => i.Title), content.Ideas.Select(i => i.Title));
            Assert.Equal(SlotQuestions.Of(other.Case.Slots[1]).Original, content.Ideas[1].Question);
            Assert.Equal(other.Text.Resolve("case.evidence.samir-2", locale), content.Proof[0].Text);
            Assert.Equal(Mistake, content.Ideas[3].First!.Answer);
            Assert.Equal(debrief.Report!.Slots.Select(s => s.First), content.Ideas.Select(i => i.First));
            Assert.All(content.Ideas, i => Assert.InRange(i.Excerpt.Length, 1, i.Explanation.Length));
        }
    }

    [Fact]
    public async Task The_accusation_changes_the_detective_work_and_nothing_else()
    {
        var right = Content(await Play(English, accused: "samir"), English);
        var wrong = Content(await Play(English, accused: "gamal"), English);

        Assert.Equal(right.Mark, wrong.Mark);
        Assert.Equal(right.Ideas, wrong.Ideas);
        Assert.Equal(right.Corrections, wrong.Corrections);
        Assert.Equal(right.Again, wrong.Again);
        Assert.Equal(right.Proof, wrong.Proof);
        Assert.True(right.NameIsRight);
        Assert.Null(right.Clearing);
        Assert.False(wrong.NameIsRight);
        Assert.Equal(("samir-4", true, 4, "upper_landing"), (wrong.Clearing!.EvidenceId, wrong.Clearing.Found, wrong.Clearing.SlotNumber, wrong.Clearing.RoomId));
    }

    [Fact]
    public async Task A_right_name_with_thin_reasons_is_still_the_right_name()
    {
        var debrief = await Play(English, accused: "samir", explanation: "I just know it.");

        Assert.False(debrief.Solved);
        Assert.True(Content(debrief, English).NameIsRight);
    }

    [Fact]
    public async Task It_goes_through_the_save_json_and_the_ideas_come_out_the_same()
    {
        var debrief = await Play(English, accused: "samir");
        foreach (var options in new[] { SaveJson.Options, Strict })
        {
            var json = JsonSerializer.Serialize(debrief.Report, options);
            var back = JsonSerializer.Deserialize<LearningReport>(json, options)!;

            Assert.Equal(json, JsonSerializer.Serialize(back, options));
            Assert.Equal(Content(debrief, English).Ideas, Content(debrief with { Report = back }, English).Ideas);
            Assert.DoesNotContain(English.Case.Ideas[0].Title, json, StringComparison.Ordinal);
            Assert.DoesNotContain("questions\":{", json, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_debrief_does_not_carry_the_report_into_json_a_second_time()
    {
        var debrief = Debrief(accused: "samir") with { Report = Report() };

        Assert.DoesNotContain("report", JsonSerializer.Serialize(debrief, Strict), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_case_written_by_a_model_hands_over_its_questions_and_needs_no_case_file()
    {
        using var context = new ManualSynchronizationContext();
        var c = SaveSamples.Campaign;
        var model = new FakeChatModel();
        using var session = new InvestigationSession(c, SaveSamples.Template, SaveSamples.Compile(c), model, Fixtures.Setting, new ManualClock());
        model.Calls(FakeChatModel.Tool("submit_verdict", new { kind = "misconception", feedback = "Not the ledger.", hint = "A hint." }));
        await session.SubmitAnswerAsync("slot1", "The sea is lazy.", CancellationToken.None);
        model.Calls(FakeChatModel.Tool("submit_accusation_verdict", new { reasoningSound = true, feedback = "The court listens." }));
        var debrief = (await session.AccuseAsync("samir", Said, CancellationToken.None)).Debrief!;

        var content = ReportContent.Of(debrief.Report!, debrief, SaveSamples.Template, new Keys(), "en_GB");

        Assert.Equal(c.Slots.Select(s => s.Original.Question), content.Ideas.Select(i => i.Question));
        Assert.Equal(new FirstAnswer("The sea is lazy.", VerdictKind.Misconception, "Not the ledger.", PuzzleVersion.Original), content.Ideas[0].First);
        Assert.Equal(LearningMark.Open, content.Mark);
        Assert.Equal((0, 0, 0, 0), (content.Understood, content.AtFirstAnswer, content.PutRightLater, content.ProofFound));

        // Nothing was found, so the piece that clears the accused is named as one not found.
        Assert.Equal(("gamal-4", false), (content.Clearing!.EvidenceId, content.Clearing.Found));
    }

    [Fact]
    public async Task A_game_saved_before_first_answers_were_kept_says_so_and_keeps_its_numbers()
    {
        var save = SaveJson.Deserialize(File.ReadAllText(Path.Combine(
            RepoPaths.Root, "tests", "Concessionaire.Core.Tests", "Save", "Fixtures", "tutorial_version_7.json"))).Game!;
        using var session = English.ResumeSession(new ManualClock(), save.Progress);
        var content = Content((await session.AccuseAsync("samir", Said, CancellationToken.None)).Debrief!, English);

        Assert.Equal((4, 2, 2, LearningMark.VeryGood), (content.Understood, content.AtFirstAnswer, content.PutRightLater, content.Mark));
        Assert.Equal([4, 2, 5], content.Corrections.Select(i => i.Number));
        Assert.All(content.Corrections, i => Assert.Equal((true, null), (i.FirstNotKept, i.First)));
        Assert.All(content.Corrections, i => Assert.NotEmpty(i.Excerpt));
        Assert.All(content.Ideas.Except(content.Corrections), i => Assert.False(i.FirstNotKept));
    }

    [Fact]
    public void An_idea_solved_before_answers_were_kept_has_none()
    {
        var idea = Content(Solved(1, attempts: 2, first: null) with { Answer = null }).Ideas[0];

        Assert.True(idea.IsSolved);
        Assert.Null(idea.Answer);
        Assert.Null(idea.LastQuestion);
    }

    [Theory]
    [InlineData(0, 6, LearningMark.Open)]
    [InlineData(1, 6, LearningMark.GoodStart)]
    [InlineData(2, 6, LearningMark.Good)]
    [InlineData(3, 6, LearningMark.Good)]
    [InlineData(4, 6, LearningMark.VeryGood)]
    [InlineData(5, 6, LearningMark.VeryGood)]
    [InlineData(6, 6, LearningMark.Excellent)]
    [InlineData(1, 4, LearningMark.GoodStart)]
    [InlineData(2, 4, LearningMark.Good)]
    [InlineData(3, 4, LearningMark.VeryGood)]
    [InlineData(1, 1, LearningMark.Excellent)]
    public void The_mark_counts_ideas_understood(int understood, int all, LearningMark mark) =>
        Assert.Equal(mark, ReportContent.MarkOf(understood, all));

    [Fact]
    public void Mistakes_do_not_lower_the_mark()
    {
        var slots = Enumerable.Range(1, 6).Select(n => Solved(n, attempts: 9, VerdictKind.Misconception)).ToArray();

        Assert.Equal(LearningMark.Excellent, Content(slots).Mark);
    }

    [Fact]
    public void Corrections_begin_with_mistakes_and_then_the_most_answers()
    {
        var content = Content(
            Solved(1, attempts: 5, VerdictKind.Partial),
            Solved(2, attempts: 2, VerdictKind.Misconception),
            Solved(3, attempts: 9, first: null),
            Solved(4, attempts: 1, first: null),
            Open(5, attempts: 3, VerdictKind.Misconception),
            Solved(6, attempts: 2, VerdictKind.Partial));

        Assert.Equal([5, 2, 1, 6, 3], content.Corrections.Select(i => i.Number));
        Assert.Equal(3, content.MoreCorrections);
    }

    [Fact]
    public void Another_look_goes_to_open_ideas_and_then_to_those_that_took_three_answers()
    {
        var content = Content(
            Solved(1, attempts: 3, VerdictKind.Partial),
            Solved(2, attempts: 1, first: null),
            Solved(3, attempts: 1, first: null),
            Solved(4, attempts: 1, first: null),
            Solved(5, attempts: 2, VerdictKind.Partial),
            Open(6, attempts: 0, first: null));

        Assert.Equal([6, 1], content.Again.Select(i => i.Number));
        Assert.Equal(0, content.MoreCorrections);
    }

    [Fact]
    public void Another_look_shows_three_and_makes_room_for_the_line_about_more_corrections()
    {
        var untouched = Enumerable.Range(1, 6).Select(n => Open(n, attempts: 0, first: null)).ToArray();
        Assert.Equal([1, 2, 3], Content(untouched).Again.Select(i => i.Number));
        Assert.Empty(Content(untouched).Corrections);

        var tried = Enumerable.Range(1, 6).Select(n => Open(n, attempts: 1, VerdictKind.Partial)).ToArray();
        Assert.Equal([1, 2], Content(tried).Again.Select(i => i.Number));
        Assert.Equal(4, Content(tried).MoreCorrections);
    }

    [Fact]
    public void All_at_the_first_answer_leaves_nothing_to_correct_or_to_look_at_again()
    {
        var content = Content([.. Enumerable.Range(1, 6).Select(n => Solved(n, attempts: 1, first: null))]);

        Assert.Equal((6, 6, 0, LearningMark.Excellent), (content.Understood, content.AtFirstAnswer, content.PutRightLater, content.Mark));
        Assert.Empty(content.Corrections);
        Assert.Empty(content.Again);
    }

    [Fact]
    public void The_easier_page_chosen_before_any_answer_can_still_be_a_first_answer()
    {
        var idea = Content(Solved(1, attempts: 1, first: null) with { Version = PuzzleVersion.Remedial }).Ideas[0];

        Assert.Equal((IdeaState.AtFirstAnswer, true, false), (idea.State, idea.AnotherWay, idea.FirstNotKept));
        Assert.Equal(SlotQuestions.Of(English.Case.Slots[0]).Remedial, idea.Question);
        Assert.Null(idea.LastQuestion);
    }

    [Fact]
    public void An_open_idea_shows_the_question_of_its_first_answer_and_no_other()
    {
        var idea = Content(Open(2, attempts: 1, VerdictKind.Misconception) with { Version = PuzzleVersion.Remedial }).Ideas[1];

        Assert.Equal(SlotQuestions.Of(English.Case.Slots[1]).Original, idea.Question);
        Assert.Null(idea.LastQuestion);
        Assert.False(idea.AnotherWay);
    }

    [Fact]
    public void Proof_found_in_the_room_counts_and_says_where_and_what()
    {
        var content = Content(Report() with { Found = ["samir-2", "velvet_thread", "earring"] }, accused: "samir");

        Assert.Equal((2, 4), (content.ProofFound, content.Proof.Count));
        Assert.Equal(
            [("samir-2", 2, "library", true), ("velvet_thread", 0, "office", true), ("samir-5", 5, "library", false), ("samir-6", 6, "grand_hall", false)],
            content.Proof.Select(p => (p.EvidenceId, p.SlotNumber, p.RoomId, p.Found)));
        Assert.Equal(English.Text.Resolve("case.evidence.velvet_thread", "en_GB"), content.Proof[1].Text);
    }

    [Fact]
    public void A_piece_found_in_both_ways_counts_once_and_is_the_puzzles()
    {
        var content = Content(Report() with { Found = ["cigarette_case", "samir-2"] }, accused: "samir");

        Assert.Equal(1, content.ProofFound);
        Assert.Equal("samir-2", content.Proof[0].EvidenceId);
    }

    [Fact]
    public void Pieces_are_called_what_the_object_in_the_house_is_called_in_every_language()
    {
        var rows = CsvTable.Parse(File.ReadAllText(RepoPaths.StringsCsv)).ToDictionary(r => r[0], r => r);
        var objects = InspectableContent.Parse(TutorialContent.Read("investigation/inspectables.json")).ToDictionary(o => o.Evidence, o => o.NameKey);
        foreach (var killer in new[] { "gamal", "samir" })
        {
            var other = killer == "samir" ? "gamal" : "samir";
            var tutorial = TutorialContent.Load("en_GB", killer);
            var content = ReportContent.Of(Report(), Debrief(other, killer), tutorial.Template, tutorial.Text, "en_GB", tutorial.Case);
            foreach (var piece in content.Proof.Append(content.Clearing!))
            {
                var twin = tutorial.Template.SceneEvidenceFor(killer).SingleOrDefault(s => s.Corroborates == piece.EvidenceId);
                Assert.Equal(twin is null ? $"ui.report.piece.{piece.EvidenceId}" : objects[twin.Id], piece.NameKey);
                Assert.True(rows.ContainsKey(piece.NameKey), piece.NameKey);
            }

            // The sixth piece is something heard or written on a slate: no object shows it, so the report names it itself.
            Assert.Equal([$"{killer}-6"], content.Proof.Where(p => p.NameKey.StartsWith("ui.report.", StringComparison.Ordinal)).Select(p => p.EvidenceId));
        }
    }

    [Theory]
    [InlineData("One. Two.", "One. Two.")]
    [InlineData("It is 3.5 metres long. Then it stops.", "It is 3.5 metres long. Then it stops.")]
    [InlineData("  Only this  ", "Only this")]
    public void A_short_explanation_is_its_own_excerpt(string text, string excerpt) => Assert.Equal(excerpt, ReportContent.ExcerptOf(text));

    [Theory]
    [InlineData("The rope is 3.5 m long.")]
    [InlineData("Take a lever, e.g. a crowbar, and push.")]
    [InlineData("He said \"push.\"")]
    [InlineData("Il a dit : « Poussez. »")]
    [InlineData("هل القوة اختفت؟")]
    [InlineData("Is it lost?!")]
    public void An_excerpt_ends_where_a_sentence_does(string first)
    {
        var rest = " " + new string('x', ReportContent.ExcerptLetters).ToUpperInvariant() + ".";

        Assert.Equal(first, ReportContent.ExcerptOf(first + rest));
    }

    [Fact]
    public void A_chinese_excerpt_is_shorter_and_needs_no_spaces()
    {
        var sentence = new string('力', 29) + "。";

        Assert.Equal(sentence + sentence, ReportContent.ExcerptOf(sentence + sentence + sentence));
        Assert.Equal("他说：“用力。”", ReportContent.ExcerptOf("他说：“用力。”" + new string('力', 80) + "。"));
    }

    [Fact]
    public void A_first_sentence_too_long_for_an_excerpt_comes_whole()
    {
        var text = string.Join(' ', Enumerable.Repeat("again", 60)) + ".";

        Assert.Equal(text, ReportContent.ExcerptOf(text + " Then more."));
    }

    [Fact]
    public void Every_shipped_explanation_has_an_excerpt_of_whole_sentences()
    {
        foreach (var id in TutorialContent.CaseIds)
        {
            foreach (var locale in Locales.All.Select(l => l.Code))
            {
                foreach (var idea in TutorialContent.LoadCase(id, locale).Case.Ideas)
                {
                    var excerpt = ReportContent.ExcerptOf(idea.Explanation);
                    Assert.StartsWith(excerpt, idea.Explanation, StringComparison.Ordinal);
                    Assert.True(".!?؟。！？»”".Contains(excerpt[^1], StringComparison.Ordinal), $"{id} {locale} {idea.Id}: {excerpt}");
                }
            }
        }
    }

    [Fact]
    public void Parts_of_different_cases_are_refused()
    {
        var debrief = Debrief(accused: "samir");
        var gamal = TutorialContent.Load("en_GB", "gamal");
        Assert.Throws<ArgumentException>(() => ReportContent.Of(Report(), debrief, English.Template, English.Text, "en_GB", gamal.Case));
        Assert.Throws<ArgumentException>(() => Content(Report() with { Slots = [Solved(1, 1, null) with { SlotId = "slot9" }] }, "samir"));
        Assert.Throws<ArgumentException>(() => Content(Report(Solved(1, 1, null) with { IdeaId = "tides" }), "samir"));
    }

    /// <summary>As a closed case is written: nothing may be missing that has no default.</summary>
    private static readonly JsonSerializerOptions Strict = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    /// <summary>
    /// Slot 1 at once, 2 after an incomplete answer, 3 at once, 4 at the third answer on the other page, 5 a mistake left
    /// open, 6 never answered.
    /// </summary>
    private static async Task<DebriefData> Play(TutorialCase tutorial, string accused, string explanation = Said)
    {
        using var session = tutorial.StartSession(new ManualClock());
        var desk = new PuzzleDesk(session);
        await Right("slot1");
        await desk.SubmitAsync("slot2", "It should wait until the level is over and then show the score.");
        await Right("slot2");
        await Right("slot3");
        await desk.SubmitAsync("slot4", Mistake);
        await desk.SubmitAsync("slot4", "The player should read more.");
        await Right("slot4");
        await desk.SubmitAsync("slot5", "Make every level as hard as the last one.");
        return (await session.AccuseAsync(accused, explanation, CancellationToken.None)).Debrief!;

        async Task Right(string slotId)
        {
            await desk.SubmitAsync(slotId, desk.Hand(slotId)?.Hand.TurnAnswer ?? session.CurrentPuzzle(slotId).ReferenceAnswer);
            Assert.True(session.Progress(slotId).Solved, slotId);
        }
    }

    private static ReportContent Content(DebriefData debrief, TutorialCase tutorial) =>
        ReportContent.Of(debrief.Report!, debrief, tutorial.Template, tutorial.Text, tutorial.Case.Locale, tutorial.Case);

    private static ReportContent Content(params LearningSlot[] slots) => Content(Report(slots), accused: "samir");

    private static ReportContent Content(LearningReport report, string accused) =>
        ReportContent.Of(report, Debrief(accused), English.Template, English.Text, "en_GB", English.Case);

    private static DebriefData Debrief(string accused, string killer = "samir") => new(false, killer, accused, "The house goes quiet.", [], [], []);

    /// <summary>These slots, and the rest of the case untouched.</summary>
    private static LearningReport Report(params LearningSlot[] slots) => new(
        Said,
        [.. Enumerable.Range(1, 6).Select(n => slots.FirstOrDefault(s => s.SlotId == $"slot{n}") ?? Open(n, 0, null))],
        []);

    private static LearningSlot Solved(int number, int attempts, VerdictKind? first) =>
        Slot(number, true, attempts, first) with { Answer = "Because it goes round." };

    private static LearningSlot Open(int number, int attempts, VerdictKind? first) => Slot(number, false, attempts, first);

    private static LearningSlot Slot(int number, bool solved, int attempts, VerdictKind? first) =>
        new($"slot{number}", English.Case.Slots[number - 1].IdeaId, PuzzleVersion.Original, solved, attempts)
        {
            First = first is { } kind ? new FirstAnswer(Mistake, kind, "Not yet.", PuzzleVersion.Original) : null,
        };

    private sealed class Keys : ILineText
    {
        public string Resolve(string lineId, string locale) => lineId;
    }
}
