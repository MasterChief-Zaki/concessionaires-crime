using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Case;
using Concessionaire.Core.Dialogue;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Tests.Agents;
using Xunit;
using CaseSamples = Concessionaire.Core.Tests.Case.CaseSamples;

namespace Concessionaire.Core.Tests.Investigation;

public sealed class PuzzleDeskTests : IDisposable
{
    private readonly ManualSynchronizationContext _context = new();
    private readonly CaseTemplate _template = CaseSamples.Template();
    private readonly GeneratedCase _case;
    private readonly CompiledCase _compiled;
    private readonly HeldJudge _judge = new();

    public PuzzleDeskTests()
    {
        _case = CaseSamples.ValidCase(_template);
        _compiled = CaseCompiler.CompileOffline(_case, _template, Testimony(), Suspects(), new Strings());
    }

    public void Dispose() => _context.Dispose();

    [Fact]
    public void A_verdict_judged_while_nobody_watches_waits_to_be_shown()
    {
        using var session = Session();
        var desk = new PuzzleDesk(session);
        var settled = new List<string>();
        desk.Settled += (slot, _) => settled.Add(slot);

        var pending = desk.SubmitAsync("slot1", "an answer");
        Assert.True(desk.IsJudging("slot1"));
        Assert.False(desk.IsJudging("slot2"));

        _judge.Release(VerdictKind.Misconception);
        _context.RunUntil(() => pending.IsCompleted);

        Assert.False(desk.IsJudging("slot1"));
        Assert.Equal(["slot1"], settled);
        var unseen = desk.TakeUnseen("slot1");
        Assert.Equal(VerdictKind.Misconception, unseen?.Verdict?.Kind);
        Assert.Null(desk.TakeUnseen("slot1"));
        Assert.Equal(VerdictKind.Misconception, desk.LastVerdict("slot1")?.Kind);
        Assert.Equal(PuzzleVersion.Remedial, session.Progress("slot1").Version);
    }

    [Fact]
    public async Task Prechecked_answers_return_at_once_and_are_not_kept()
    {
        using var session = Session();
        var desk = new PuzzleDesk(session);

        var blank = desk.SubmitAsync("slot1", "   ");
        var tooLong = desk.SubmitAsync("slot1", new string('x', LearningEvaluator.MaxAnswerLength + 1));

        Assert.True(blank.IsCompletedSuccessfully);
        Assert.Equal(AnswerStatus.Blank, (await blank)?.Status);
        Assert.True(tooLong.IsCompletedSuccessfully);
        Assert.Equal(AnswerStatus.TooLong, (await tooLong)?.Status);
        Assert.False(desk.IsJudging("slot1"));
        Assert.Null(desk.TakeUnseen("slot1"));
        Assert.Null(desk.LastVerdict("slot1"));
    }

    [Fact]
    public async Task A_second_answer_while_judging_is_busy()
    {
        using var session = Session();
        var desk = new PuzzleDesk(session);

        var first = desk.SubmitAsync("slot1", "first");
        var second = desk.SubmitAsync("slot1", "second");

        Assert.True(second.IsCompletedSuccessfully);
        Assert.Equal(AnswerStatus.Busy, (await second)?.Status);
        _judge.Release(VerdictKind.Correct);
        _context.RunUntil(() => first.IsCompleted);
        Assert.Equal(AnswerStatus.Judged, (await first)?.Status);
    }

    [Fact]
    public void Drafts_survive_a_partial_answer_but_not_a_new_version_or_a_solve()
    {
        using var session = Session();
        var desk = new PuzzleDesk(session);
        desk.SaveDraft("slot1", "half an idea");
        desk.SaveDraft("slot2", "other");

        var partial = desk.SubmitAsync("slot1", "half an idea");
        _judge.Release(VerdictKind.Partial);
        _context.RunUntil(() => partial.IsCompleted);
        Assert.Equal("half an idea", desk.Draft("slot1"));

        var wrong = desk.SubmitAsync("slot1", "wrong");
        _judge.Release(VerdictKind.Misconception);
        _context.RunUntil(() => wrong.IsCompleted);
        Assert.Equal(string.Empty, desk.Draft("slot1"));

        var right = desk.SubmitAsync("slot2", "other");
        _judge.Release(VerdictKind.Correct);
        _context.RunUntil(() => right.IsCompleted);
        Assert.Equal(string.Empty, desk.Draft("slot2"));
        Assert.True(session.Progress("slot2").Solved);
    }

    [Fact]
    public async Task A_verdict_cut_off_by_the_end_of_the_session_is_dropped()
    {
        var session = Session();
        var desk = new PuzzleDesk(session);
        var settled = 0;
        desk.Settled += (_, _) => settled++;

        var pending = desk.SubmitAsync("slot1", "an answer");
        session.Dispose();
        _judge.Release(VerdictKind.Correct);
        _context.RunUntil(() => pending.IsCompleted);

        Assert.Null(await pending);
        Assert.False(desk.IsJudging("slot1"));
        Assert.Equal(0, settled);
        Assert.Null(desk.TakeUnseen("slot1"));
    }

    [Fact]
    public void A_failed_judgement_is_kept_to_be_shown()
    {
        using var session = Session();
        var desk = new PuzzleDesk(session);

        var pending = desk.SubmitAsync("slot1", "an answer");
        _judge.Fail();
        _context.RunUntil(() => pending.IsCompleted);

        Assert.Equal(AnswerStatus.JudgeFailed, desk.TakeUnseen("slot1")?.Status);
        Assert.Null(desk.LastVerdict("slot1"));
    }

    private InvestigationSession Session() =>
        InvestigationSession.Offline(_case, _template, _compiled, _judge, new ManualClock());

    private Dictionary<string, StaticNpcDef> Testimony() => _template.StaticNpcs.ToDictionary(
        n => n.NpcId,
        n => StaticDialogueLoader.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", "investigation", "npcs", n.NpcId + ".json"))));

    private static Dictionary<string, StaticNpcDef> Suspects() => new()
    {
        ["gamal"] = StaticDialogueLoader.Parse("""{"npc": "gamal", "questions": [{"id": "q.gamal.night", "answers": [{"answer": "a.gamal.night"}]}]}"""),
        ["samir"] = StaticDialogueLoader.Parse("""{"npc": "samir", "questions": [{"id": "q.samir.night", "answers": [{"answer": "a.samir.night"}]}]}"""),
    };

    /// <summary>A judge whose verdict is held until the test releases it, off the test's thread.</summary>
    private sealed class HeldJudge : ILearningJudge
    {
        private TaskCompletionSource<Verdict> _next = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Release(VerdictKind kind)
        {
            var hint = kind == VerdictKind.Correct ? null : "Look again.";
            var current = _next;
            _next = new(TaskCreationOptions.RunContinuationsAsynchronously);
            current.SetResult(new Verdict(kind, "Feedback.", hint));
        }

        public void Fail()
        {
            var current = _next;
            _next = new(TaskCreationOptions.RunContinuationsAsynchronously);
            current.SetException(new CaseGenerationException("The examiner fell asleep.", []));
        }

        public Task<Verdict> JudgeAsync(
            TopicIdea idea, PuzzleContent puzzle, string answer, PuzzleVersion version, int currentHintLevel, string locale, CancellationToken ct) =>
            _next.Task;

        public Task<AccusationVerdict> JudgeAccusationAsync(
            GeneratedCase c,
            IReadOnlyCollection<string> suspectIds,
            IReadOnlyList<string> revealedEvidenceText,
            IReadOnlyCollection<string> revealedEvidenceIds,
            string accusedId,
            string explanation,
            IReadOnlyDictionary<string, string>? displayNames,
            string locale,
            CancellationToken ct) =>
            Task.FromResult(new AccusationVerdict(true, true, "Yes."));
    }

    private sealed class Strings : ILineText
    {
        public string Resolve(string lineId, string locale) => $"[PLACEHOLDER {lineId}]";
    }
}
