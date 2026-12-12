using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Seam;
using Concessionaire.Core.Tests.Agents;
using Concessionaire.Core.Tutorial;
using Xunit;

namespace Concessionaire.Core.Tests.Tutorial;

public sealed class TutorialCaseTests : IDisposable
{
    public static readonly TheoryData<string> AllLocales = new(Locales.All.Select(l => l.Code));

    public static readonly TheoryData<string, string> LocalesAndKillers = Killers();

    private readonly ManualSynchronizationContext _context = new();

    public void Dispose() => _context.Dispose();

    [Theory]
    [MemberData(nameof(AllLocales))]
    public void Each_locale_loads_validates_and_compiles(string locale)
    {
        var tutorial = Load(locale);

        Assert.Equal(locale, tutorial.Case.Locale);
        Assert.Equal("samir", tutorial.Case.KillerId);
        Assert.Equal(["gamal", "samir"], tutorial.Killers.Order(StringComparer.Ordinal));
        Assert.Empty(CaseValidator.Validate(tutorial.Case, tutorial.Template));
        Assert.Empty(tutorial.JudgeContent.Validate([tutorial.Case], tutorial.Killers, tutorial.Template));
        Assert.Empty(tutorial.Compiled.Agents);
        Assert.Equal(5, tutorial.Compiled.StaticNpcs.Count);
    }

    [Fact]
    public void Judge_holds_together_for_every_locale_at_once()
    {
        var tutorial = Load("en_GB");
        var cases = Locales.All.Select(l => Load(l.Code).Case).ToList();

        Assert.Empty(tutorial.JudgeContent.Validate(cases, tutorial.Killers, tutorial.Template));
        Assert.All(cases, c => Assert.Equal(cases[0].Ideas.Select(i => i.Id), c.Ideas.Select(i => i.Id)));
    }

    [Fact]
    public void Every_tutorial_line_has_every_locale()
    {
        var tutorial = Load("fr");

        Assert.Empty(tutorial.Text.Validate([]));
        Assert.Equal("Samir Dawoud", tutorial.DisplayName("samir", "fr"));
        Assert.Equal("سمير داود", tutorial.DisplayName("samir", "ar_EG"));
    }

    [Fact]
    public void Investigator_name_can_be_overridden()
    {
        var tutorial = TutorialContent.Load("en_GB", investigatorName: "  Hana  ");

        Assert.Equal("Hana", tutorial.Case.InvestigatorName);
    }

    [Fact]
    public void Unknown_locale_resolves_to_a_shipped_file()
    {
        var info = TutorialContent.GameDevelopment;

        Assert.Equal("tutorial/tutorial_case.fr.json", info.CasePath("fr_CA"));
        Assert.Equal("tutorial/tutorial_case.ar_EG.json", info.CasePath("ar"));
        Assert.Equal("tutorial/tutorial_case.en_GB.json", info.CasePath("de"));
        Assert.Equal("tutorial/npcs/nawal.json", info.DialoguePath("nawal"));
    }

    [Theory]
    [InlineData("en_GB", "game-loop", "Every frame it reads the player's controls, updates the state by the rules and draws the result, then loops again.", VerdictKind.Correct)]
    [InlineData("en_GB", "game-loop", "It reads the levers and moves the horses.", VerdictKind.Partial)]
    [InlineData("en_GB", "game-loop", "It plays once from start to finish, like a film.", VerdictKind.Misconception)]
    [InlineData("en_GB", "feedback", "The bell rings and the lamp flashes.", VerdictKind.Partial)]
    [InlineData("en_GB", "feedback", "Each hit needs an instant sound or light, otherwise the player can't tell it counted and gives up.", VerdictKind.Correct)]
    [InlineData("en_GB", "playtesting", "It was the guests' fault, they should learn the rules.", VerdictKind.Misconception)]
    [InlineData("fr", "difficulty-curve", "Il faut augmenter la difficulté peu à peu selon l'habileté du joueur, sinon il s'ennuie ou abandonne.", VerdictKind.Correct)]
    [InlineData("fr", "difficulty-curve", "Le troisième est progressif.", VerdictKind.Partial)]
    [InlineData("fr", "difficulty-curve", "Il faut mettre le plus dur d'abord.", VerdictKind.Misconception)]
    [InlineData("fr", "teaching-level", "Les lanternes guident les invités sans aucun panneau.", VerdictKind.Correct)]
    [InlineData("ar_EG", "teaching-level", "النور والعلامات بتوجّه اللاعب من غير ما حد يقوله.", VerdictKind.Correct)]
    [InlineData("ar_EG", "teaching-level", "النور حلو.", VerdictKind.Partial)]
    [InlineData("ar_EG", "playtesting", "لازم يتفرج على لاعبين حقيقيين ويغير اللعبة ويجربها تاني.", VerdictKind.Correct)]
    [InlineData("ar_EG", "playtesting", "لازم يراقب اللاعبين ويغيّر اللعبة ويجربها مرّة تانية", VerdictKind.Correct)]
    [InlineData("ar_EG", "playtesting", "العيب فيهم مش في اللعبة.", VerdictKind.Misconception)]
    [InlineData("ar_EG", "core-mechanic", "الفعل هو تحريك المراكب، والهدف الوصول لأسوان، والقاعدة ممنوع ترفع المركب، ومن غير القواعد الهدف سهل على الفاضي.", VerdictKind.Correct)]
    [InlineData("ar_EG", "core-mechanic", "الفعل هو تحريك المراكب، والهدف الوصول لأسوان، والقاعدة ممنوع ترفع المركب.", VerdictKind.Partial)]

    // Retelling the prop is not explaining it: its own nouns count for nothing required.
    [InlineData("en_GB", "game-loop", "The handle turns, the levers move the horses, and the lamp throws them on the glass.", VerdictKind.Partial)]
    [InlineData("en_GB", "core-mechanic", "Turning the sail card moves a boat to the harbour at Aswan, and boats may not be lifted.", VerdictKind.Partial)]
    [InlineData("ar_EG", "core-mechanic", "بتقلب بطاقة الشراع والمركب يتحرك لحد ميناء أسوان، وممنوع يترفع.", VerdictKind.Partial)]
    [InlineData("fr", "core-mechanic", "On retourne la carte de voile pour avancer le bateau jusqu'au port d'Assouan, sans jamais le soulever.", VerdictKind.Partial)]
    [InlineData("en_GB", "core-mechanic", "The action is what the player repeats, the goal gives it a purpose, and a rule makes that goal a challenge; each needs the others.", VerdictKind.Correct)]

    // Short Arabic stems match only as whole words: بالفعل is "indeed", مشكلة is "problem".
    [InlineData("ar_EG", "core-mechanic", "هي بالفعل لعبة حلوة.", VerdictKind.Misconception)]
    [InlineData("ar_EG", "teaching-level", "دي بالفعل مشكلة.", VerdictKind.Misconception)]

    // Arabizi.
    [InlineData("ar_EG", "core-mechanic", "el fe3l howa elly el la3eb by3mlo, el hadaf howa el wosool, w el 2wa3ed bt7ded, w kollohom ma3 ba3d by3mlo ta7addi", VerdictKind.Correct)]
    [InlineData("ar_EG", "teaching-level", "el nour w el 3alamat bywaga el la3eb men gher kalam", VerdictKind.Correct)]
    public async Task Judge_gives_authored_verdicts_in_every_locale(string locale, string ideaId, string answer, VerdictKind expected)
    {
        var tutorial = Load(locale);
        var slot = tutorial.Case.Slots.Single(s => s.IdeaId == ideaId);
        var idea = tutorial.Case.Ideas.Single(i => i.Id == ideaId);

        var verdict = await tutorial.Judge.JudgeAsync(idea, slot.Original, answer, PuzzleVersion.Original, 0, locale, CancellationToken.None);

        Assert.Equal(expected, verdict.Kind);
        Assert.False(string.IsNullOrWhiteSpace(verdict.Feedback));
    }

    [Theory]
    [MemberData(nameof(AllLocales))]
    public void Bare_items_prop_text_or_question_never_pass(string locale)
    {
        var tutorial = Load(locale);
        foreach (var slot in tutorial.Case.Slots)
        {
            var judge = tutorial.JudgeContent.Slots.Single(s => s.IdeaId == slot.IdeaId);
            foreach (var puzzle in new[] { slot.Original, slot.Remedial })
            {
                if (puzzle.Items.Count > 0)
                {
                    Assert.NotEqual(VerdictKind.Correct, StaticLearningJudge.Classify(judge, puzzle, string.Join(" ", puzzle.Items)));
                }

                Assert.NotEqual(VerdictKind.Correct, StaticLearningJudge.Classify(judge, puzzle, puzzle.PropText));
                Assert.Equal(VerdictKind.Misconception, StaticLearningJudge.Classify(judge, puzzle, puzzle.Question));
                Assert.Equal(VerdictKind.Misconception, StaticLearningJudge.Classify(judge, puzzle, "I have no idea."));
            }
        }
    }

    [Fact]
    public async Task Arabic_spelling_variants_are_folded()
    {
        var tutorial = Load("ar_EG");
        var slot = tutorial.Case.Slots.Single(s => s.IdeaId == "difficulty-curve");
        var idea = tutorial.Case.Ideas.Single(i => i.Id == "difficulty-curve");

        // Taa marbuta written as haa, hamza on alef dropped, and diacritics added: all fold to the authored terms.
        foreach (var answer in new[]
        {
            "التحدي لازم يزيد بالتدريج على قد مهارة اللاعب، وإلا يزهق أو يستسلم.",
            "التحدى لازم يزيد بالتدريج على قد مهاره اللاعب، والا يزهق او يستسلم.",
            "التَّحدّي لازِم يزيد بالتَّدريج على قدّ مهارةِ اللاعب، وإلّا يزهق أو يستسلم.",
        })
        {
            var verdict = await tutorial.Judge.JudgeAsync(idea, slot.Original, answer, PuzzleVersion.Original, 0, "ar_EG", CancellationToken.None);
            Assert.Equal(VerdictKind.Correct, verdict.Kind);
        }
    }

    [Fact]
    public async Task Answers_in_another_language_than_the_case_are_judged_too()
    {
        var tutorial = Load("ar_EG");
        var slot = tutorial.Case.Slots.Single(s => s.IdeaId == "game-loop");
        var idea = tutorial.Case.Ideas.Single(i => i.Id == "game-loop");

        var english = await tutorial.Judge.JudgeAsync(
            idea, slot.Original, "It reads the input, updates the state and shows it, over and over.", PuzzleVersion.Original, 0, "en_GB", CancellationToken.None);
        var arabizi = await tutorial.Judge.JudgeAsync(
            idea, slot.Original, "bt2ra el input w t3mel update w bt3rd el soura w tekrar", PuzzleVersion.Original, 0, "ar_EG", CancellationToken.None);

        Assert.Equal(VerdictKind.Correct, english.Kind);
        Assert.Equal(VerdictKind.Correct, arabizi.Kind);
    }

    [Theory]
    [MemberData(nameof(AllLocales))]
    public async Task Hints_escalate_on_a_slot_and_never_give_the_answer_early(string locale)
    {
        var tutorial = Load(locale);
        using var session = tutorial.StartSession(new ManualClock());
        session.Locale = locale;
        var hints = new List<string?>();

        var misconception = await session.SubmitAnswerAsync("slot5", "?? ...", CancellationToken.None);
        for (var i = 0; i < 4; i++)
        {
            hints.Add((await session.SubmitAnswerAsync("slot5", "?? ...", CancellationToken.None)).Verdict!.Hint);
        }

        Assert.Equal(VerdictKind.Misconception, misconception.Verdict!.Kind);
        Assert.Null(misconception.Verdict.Hint);
        Assert.Equal(PuzzleVersion.Remedial, session.Progress("slot5").Version);
        var judge = tutorial.JudgeContent.Slots.Single(s => s.IdeaId == "difficulty-curve");
        Assert.Equal(new[] { 0, 1, 2, 2 }.Select(level => judge.Hints[level][locale]), hints);
        Assert.Equal(3, session.Progress("slot5").HintLevel);
        Assert.Distinct(hints.Take(3));
    }

    [Theory]
    [MemberData(nameof(LocalesAndKillers))]
    public async Task Full_offline_playthrough_solves_the_case_without_a_model(string locale, string killer)
    {
        var tutorial = TutorialContent.Load(locale, killer);
        var innocent = killer == "samir" ? "gamal" : "samir";
        var model = new ThrowingChatModel();
        using var session = new InvestigationSession(
            tutorial.Case, tutorial.Template, tutorial.Compiled, model, tutorial.Judge, new ManualClock());
        var found = new List<EvidenceEntry>();
        session.EvidenceFound += found.Add;

        // Before any evidence, each suspect has only their account of the night, and neither cracks.
        Assert.Equal([$"tut.q.{killer}.night"], session.MenuFor(killer).Select(q => q.Id));
        Assert.Equal($"tut.a.{killer}.night", Ask(session, killer, $"tut.q.{killer}.night"));
        Assert.Equal([$"tut.q.{innocent}.night"], session.MenuFor(innocent).Select(q => q.Id));

        foreach (var slot in tutorial.Case.Slots)
        {
            var result = await session.SubmitAnswerAsync(slot.SlotId, slot.Original.ReferenceAnswer, CancellationToken.None);
            Assert.Equal(VerdictKind.Correct, result.Verdict!.Kind);
            Assert.Null(result.Verdict.Hint);
            session.Update(0.1);
        }

        Assert.Equal(Enumerable.Range(1, 6).Select(i => $"{killer}-{i}"), found.Select(e => e.EvidenceId));
        Assert.All(found, e => Assert.DoesNotContain("PLACEHOLDER", e.Text, StringComparison.Ordinal));
        Assert.True(session.World.GetFlag(CaseCompiler.KillerChainComplete));

        // Evidence opened the interrogation, the complete chain cracks the killer's lies, and the clearing piece
        // gives the innocent suspect his answer. The innocent one never cracks.
        if (killer == "samir")
        {
            Assert.Equal(
                ["tut.q.samir.night", "tut.q.samir.debt", "tut.q.samir.hinge", "tut.q.samir.card", "tut.q.samir.stair"],
                session.MenuFor("samir").Select(q => q.Id));
            Assert.Equal("tut.a.samir.stair.cracked", Ask(session, "samir", "tut.q.samir.stair"));
            Assert.Equal("tut.a.samir.night.cracked", Ask(session, "samir", "tut.q.samir.night"));
            Assert.Equal("tut.a.gamal.quarrel.cleared", Ask(session, "gamal", "tut.q.gamal.quarrel"));
        }
        else
        {
            Assert.Equal(
                ["tut.q.gamal.night", "tut.q.gamal.samir", "tut.q.gamal.tin", "tut.q.gamal.blotter", "tut.q.gamal.tura", "tut.q.gamal.slate"],
                session.MenuFor("gamal").Select(q => q.Id));
            Assert.Equal("tut.a.gamal.slate.cracked", Ask(session, "gamal", "tut.q.gamal.slate"));
            Assert.Equal(["tut.q.samir.night", "tut.q.samir.debt", "tut.q.samir.cheque"], session.MenuFor("samir").Select(q => q.Id));
            Assert.Equal("tut.a.samir.cheque", Ask(session, "samir", "tut.q.samir.cheque"));
            Assert.Equal("tut.a.samir.night", Ask(session, "samir", "tut.q.samir.night"));
            Assert.Equal("tut.a.samir.debt", Ask(session, "samir", "tut.q.samir.debt"));
        }

        Assert.Contains(session.MenuFor("nawal"), q => q.Id == "gen.q.nawal");

        var judge = tutorial.JudgeContent.AccusationFor(killer)!;
        var explanation = judge.Groups[0].Terms[locale][0] + " " + judge.Groups[1].Terms[locale][0];
        var accusation = await session.AccuseAsync(killer, explanation, CancellationToken.None);

        Assert.Equal(AccusationStatus.Judged, accusation.Status);
        var debrief = accusation.Debrief!;
        Assert.True(debrief.Solved);
        Assert.Equal(killer, debrief.KillerId);
        Assert.Equal(new[] { 2, 3, 5, 6 }.Select(i => $"{killer}-{i}"), debrief.KillerChain.Select(e => e.EvidenceId));
        Assert.Equal(tutorial.Case.Ideas.Select(i => i.Id), debrief.IdeasInFoundOrder.Select(i => i.Id));
        Assert.Empty(debrief.UnsolvedIdeaIds);
        Assert.Equal(judge.Feedback.Solved[locale], debrief.Feedback);
        Assert.Equal(0, model.Calls);
    }

    [Theory]
    [InlineData("gamal")]
    [InlineData("samir")]
    public void Every_line_each_killers_run_needs_is_authored_in_every_locale(string killer)
    {
        var tutorial = TutorialContent.Load("en_GB", killer);
        var ids = tutorial.Compiled.StaticNpcs
            .SelectMany(n => n.Questions.SelectMany(q => q.Answers.Select(a => a.AnswerId).Prepend(q.Id)))
            .Where(id => id.StartsWith("tut.", StringComparison.Ordinal))
            .Concat(tutorial.Template.Evidence[killer].Select(e => e.TextKey));

        Assert.Empty(tutorial.Text.Validate(ids));
        Assert.All(
            tutorial.Template.Evidence[killer],
            e => Assert.All(Locales.All, l => Assert.DoesNotContain("PLACEHOLDER", tutorial.Text.Resolve(e.TextKey, l.Code), StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("gamal", "He took cyanide from the library tin and lied about the speech notes on the footman's slate.")]
    [InlineData("samir", "He was in debt, and a thread of his velvet is on the cabinet hinge.")]
    public async Task Each_killer_is_solved_by_reasoning_from_their_own_chain(string killer, string explanation)
    {
        var tutorial = TutorialContent.Load("en_GB", killer);
        using var session = tutorial.StartSession(new ManualClock());
        await Solve(session, tutorial, "slot1", "slot2", "slot3", "slot4", "slot5", "slot6");

        var accusation = await session.AccuseAsync(killer, explanation, CancellationToken.None);

        Assert.True(accusation.Debrief!.Solved);
    }

    [Fact]
    public async Task Reasons_for_the_other_run_do_not_solve_this_one()
    {
        var tutorial = TutorialContent.Load("en_GB", "gamal");
        using var session = tutorial.StartSession(new ManualClock());
        await Solve(session, tutorial, "slot1", "slot2", "slot3", "slot4", "slot5", "slot6");

        var accusation = await session.AccuseAsync("gamal", "The velvet on the hinge and the kitchen boy on the servants' stair.", CancellationToken.None);

        Assert.False(accusation.Debrief!.Solved);
    }

    [Fact]
    public async Task Offline_session_from_the_loader_holds_no_model_and_plays()
    {
        var tutorial = Load("en_GB");
        using var session = tutorial.StartSession(new ManualClock());

        var result = await session.SubmitAnswerAsync("slot1", tutorial.Case.Slots[0].Original.ReferenceAnswer, CancellationToken.None);
        session.Update(60);

        Assert.True(session.IsOffline);
        Assert.Empty(session.Agents);
        Assert.Equal(VerdictKind.Correct, result.Verdict!.Kind);
    }

    [Fact]
    public async Task Wrong_accusation_closes_the_case_wrongly()
    {
        var tutorial = Load("en_GB");
        var model = new ThrowingChatModel();
        using var session = Offline(tutorial);
        await Solve(session, tutorial, "slot1", "slot2", "slot3", "slot4");

        var accusation = await session.AccuseAsync("gamal", "Nadia's notebook says he quarrelled with the Pasha about the office.", CancellationToken.None);

        var debrief = accusation.Debrief!;
        Assert.False(debrief.Solved);
        Assert.Equal("samir", debrief.KillerId);
        Assert.Equal("gamal", debrief.AccusedId);
        Assert.Equal(tutorial.JudgeContent.AccusationFor("samir")!.Feedback.WrongSuspect["en_GB"], debrief.Feedback);
        Assert.Equal(4, debrief.KillerChain.Count);
        Assert.Equal(["game-loop", "feedback", "core-mechanic", "teaching-level"], debrief.IdeasInFoundOrder.Select(i => i.Id));
        Assert.Equal(2, debrief.UnsolvedIdeaIds.Count);
        Assert.Equal(AnswerStatus.Closed, (await session.SubmitAnswerAsync("slot5", "anything", CancellationToken.None)).Status);
        Assert.Equal(0, model.Calls);
    }

    [Fact]
    public async Task Right_killer_with_no_reasoning_is_not_solved()
    {
        var tutorial = Load("en_GB");
        using var session = tutorial.StartSession(new ManualClock());
        await Solve(session, tutorial, "slot1", "slot2", "slot3", "slot4", "slot5", "slot6");

        var accusation = await session.AccuseAsync("samir", "I just have a feeling about him.", CancellationToken.None);

        Assert.False(accusation.Debrief!.Solved);
        Assert.Equal(tutorial.JudgeContent.AccusationFor("samir")!.Feedback.WeakReasoning["en_GB"], accusation.Debrief.Feedback);
    }

    [Fact]
    public void Npc_topic_lines_do_not_give_away_reference_answers()
    {
        foreach (var locale in Locales.All)
        {
            var tutorial = Load(locale.Code);
            Assert.DoesNotContain(CaseValidator.Validate(tutorial.Case, tutorial.Template), p => p.Code == CaseProblemCode.NpcLineLeaksAnswer);
            Assert.All(tutorial.Case.NpcLines, line => Assert.NotEqual(
                VerdictKind.Correct,
                StaticLearningJudge.Classify(
                    tutorial.JudgeContent.Slots.Single(s => s.IdeaId == line.IdeaId),
                    tutorial.Case.Slots.Single(s => s.IdeaId == line.IdeaId).Original,
                    line.Answer)));
        }
    }

    [Fact]
    public async Task The_accusation_opens_only_once_the_false_lead_is_cleared_and_two_pieces_point_at_the_killer()
    {
        var tutorial = Load("en_GB");
        using var session = tutorial.StartSession(new ManualClock());
        var states = new List<bool> { session.CanAccuse };

        // slot1 points at the innocent suspect, slot2 and slot3 at the killer, slot4 clears the innocent one.
        foreach (var slot in new[] { "slot1", "slot2", "slot4", "slot3" })
        {
            await Solve(session, tutorial, slot);
            states.Add(session.CanAccuse);
        }

        Assert.Equal([false, false, false, false, true], states);
    }

    [Fact]
    public async Task Accusing_too_early_says_so_and_does_not_use_the_accusation_up()
    {
        var tutorial = Load("en_GB");
        using var session = tutorial.StartSession(new ManualClock());
        await Solve(session, tutorial, "slot1", "slot2", "slot3");

        var early = await session.AccuseAsync("samir", "He owed the moneylender and lied about the hall.", CancellationToken.None);

        Assert.Equal(AccusationStatus.TooEarly, early.Status);
        Assert.Null(early.Debrief);
        Assert.False(session.AccusationMade);
        await Solve(session, tutorial, "slot4");
        Assert.Equal(AccusationStatus.Judged, (await session.AccuseAsync("samir", "He owed the moneylender.", CancellationToken.None)).Status);
    }

    private static TheoryData<string, string> Killers()
    {
        var data = new TheoryData<string, string>();
        foreach (var locale in Locales.All)
        {
            data.Add(locale.Code, "samir");
            data.Add(locale.Code, "gamal");
        }

        return data;
    }

    private static InvestigationSession Offline(TutorialCase tutorial) =>
        new(tutorial.Case, tutorial.Template, tutorial.Compiled, new ThrowingChatModel(), tutorial.Judge, new ManualClock());

    private static async Task Solve(InvestigationSession session, TutorialCase tutorial, params string[] slotIds)
    {
        foreach (var slotId in slotIds)
        {
            var slot = tutorial.Case.Slots.Single(s => s.SlotId == slotId);
            Assert.Equal(VerdictKind.Correct, (await session.SubmitAnswerAsync(slotId, slot.Original.ReferenceAnswer, CancellationToken.None)).Verdict!.Kind);
            session.Update(0.1);
        }
    }

    private static string Ask(InvestigationSession session, string npcId, string questionId)
    {
        string? answer = null;
        void Heard(ConversationMessage message)
        {
            if (message.Command.SenderId == npcId && message.Command.Payload is MessagePayload.Answer a)
            {
                answer = a.AnswerId;
            }
        }

        session.PlayerHeard += Heard;
        try
        {
            Assert.NotEqual(CommandStatus.Rejected, session.Ask(npcId, questionId).Status);
            for (var i = 0; i < 4 && answer is null; i++)
            {
                session.Update(0.1);
            }
        }
        finally
        {
            session.PlayerHeard -= Heard;
        }

        return answer ?? throw new InvalidOperationException($"{npcId} did not answer {questionId}.");
    }

    private static TutorialCase Load(string locale) => TutorialContent.Load(locale);

    private static string Read(string path) => File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", path));

    private sealed class ThrowingChatModel : IChatModel
    {
        public int Calls { get; private set; }

        public Task<ChatResult> CompleteAsync(ChatRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            throw new InvalidOperationException("The tutorial must make no model calls.");
        }
    }

    private sealed class Strings : ILineText
    {
        public string Resolve(string lineId, string locale) => $"[PLACEHOLDER {lineId}]";
    }
}
