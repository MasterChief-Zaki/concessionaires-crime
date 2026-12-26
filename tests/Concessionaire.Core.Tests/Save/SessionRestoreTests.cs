using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Case;
using Concessionaire.Core.Dialogue;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Save;
using Concessionaire.Core.Seam;
using Concessionaire.Core.Tests.Agents;
using Concessionaire.Core.Tests.Tutorial;
using Xunit;
using CaseSamples = Concessionaire.Core.Tests.Case.CaseSamples;

namespace Concessionaire.Core.Tests.Save;

public sealed class SessionRestoreTests : IDisposable
{
    private static readonly string[] Prologue = ["A line Gamal said at the reception."];

    private readonly ManualSynchronizationContext _context = new();
    private readonly FakeChatModel _model = new();
    private readonly CaseTemplate _template = CaseSamples.Template();
    private readonly GeneratedCase _case;
    private readonly CompiledCase _compiled;
    private readonly InvestigationSession _session;

    public SessionRestoreTests()
    {
        // The killer is gamal: his chain is gamal-2, -3, -5 and -6 (slots 2, 3, 5 and 6).
        _case = CaseSamples.ValidCase(_template);
        _compiled = Compile(_case);
        _session = new InvestigationSession(_case, _template, _compiled, _model, Fixtures.Setting, new ManualClock(), Prologue);
    }

    public void Dispose()
    {
        _session.Dispose();
        _context.Dispose();
    }

    [Fact]
    public async Task Resumed_session_matches_captured_state()
    {
        await PlayHalfTheCase();

        var progress = _session.Capture();
        using var resumed = Resume(progress);

        Assert.Equal(_session.Evidence, resumed.Evidence);
        Assert.Equal(["gamal-3", "gamal-2", "gamal-6", "gamal-5"], resumed.Evidence.Select(e => e.EvidenceId));
        foreach (var slot in _case.Slots)
        {
            var before = _session.Progress(slot.SlotId);
            var after = resumed.Progress(slot.SlotId);
            Assert.Equal(
                (before.Version, before.HintLevel, before.Solved, before.Attempts),
                (after.Version, after.HintLevel, after.Solved, after.Attempts));
            Assert.Same(_session.CurrentPuzzle(slot.SlotId), resumed.CurrentPuzzle(slot.SlotId));
        }

        Assert.Equal(PuzzleVersion.Remedial, resumed.Progress("slot4").Version);
        Assert.Equal(1, resumed.Progress("slot1").HintLevel);
        Assert.True(resumed.World.GetFlag(CaseCompiler.KillerChainComplete));
        Assert.Contains(CaseCompiler.KillerSecretId, resumed.AgentWorld.GetScene("gamal").UnlockedSecrets);
        Assert.Equal(_session.World.AskLog, resumed.World.AskLog);
        Assert.Equal(_session.World.CodexEntries.Order(), resumed.World.CodexEntries.Order());
        foreach (var npc in new[] { "nawal", "fouad", "yassin" })
        {
            Assert.Equal(_session.MenuFor(npc).Select(q => q.Id), resumed.MenuFor(npc).Select(q => q.Id));
        }

        foreach (var (id, agent) in _session.Agents)
        {
            var memory = resumed.Agents[id].Memory;
            Assert.Equal(agent.Memory.Recent, memory.Recent);
            Assert.Equal(agent.Memory.Summary, memory.Summary);
            Assert.Equal(agent.Memory.Beliefs.Values.OrderBy(b => b.Key), memory.Beliefs.Values.OrderBy(b => b.Key));
            Assert.Equal(agent.Memory.AttitudeTowards("player"), memory.AttitudeTowards("player"));
            Assert.Contains(Prologue[0], resumed.Agents[id].Profile.Knows);
        }

        Assert.NotEmpty(resumed.Agents["samir"].Memory.Recent);
        Assert.Equal(_session.Agents["gamal"].Memory.Record(Said()).Order, resumed.Agents["gamal"].Memory.Record(Said()).Order);
    }

    [Fact]
    public async Task Resume_raises_no_EvidenceFound()
    {
        await PlayHalfTheCase();
        var model = new FakeChatModel();
        using var resumed = InvestigationSession.Resume(_case, _template, _compiled, model, Fixtures.Setting, new ManualClock(), Prologue, _session.Capture());
        var found = new List<EvidenceEntry>();
        resumed.EvidenceFound += found.Add;

        resumed.Update(0.1);
        model.Calls(FakeChatModel.Tool("submit_verdict", new { kind = "correct", feedback = "Yes.", hint = (string?)null }));
        await resumed.SubmitAnswerAsync("slot1", "The moon pulls the sea.", CancellationToken.None);

        Assert.Equal(["gamal-1"], found.Select(e => e.EvidenceId));
        Assert.Equal(5, resumed.Evidence.Count);
    }

    [Fact]
    public async Task Capture_while_judging_excludes_pending_answer()
    {
        var gate = _model.StubbornGate();
        var pending = _session.SubmitAnswerAsync("slot1", "The moon pulls the sea.", CancellationToken.None);

        var progress = _session.Capture();
        gate.SetResult(FakeChatModel.Result(FakeChatModel.Tool("submit_verdict", new { kind = "correct", feedback = "Yes.", hint = (string?)null })));
        _context.RunUntil(() => pending.IsCompleted);
        Assert.Equal(AnswerStatus.Judged, (await pending).Status);

        var slot = Assert.Single(progress.Slots, s => s.SlotId == "slot1");
        Assert.Equal(new SlotSave("slot1", PuzzleVersion.Original, 0, false, 0), slot);
        Assert.Empty(progress.EvidenceFound);
        Assert.Empty(progress.SolvedOrder);
        Assert.DoesNotContain(CaseCompiler.SolvedFlag("slot1").Value, progress.World.Flags);

        using var resumed = Resume(progress);
        Assert.False(resumed.Progress("slot1").Solved);
        Assert.Empty(resumed.Evidence);
    }

    [Fact]
    public async Task Resumed_session_can_accuse_once()
    {
        await PlayHalfTheCase();
        var model = new FakeChatModel();
        using var resumed = InvestigationSession.Resume(_case, _template, _compiled, model, Fixtures.Setting, new ManualClock(), Prologue, _session.Capture());
        model.Calls(FakeChatModel.Tool("submit_accusation_verdict", new { reasoningSound = true, feedback = "The court listens." }));

        var result = await resumed.AccuseAsync("gamal", "The ledger and the cuff point to him.", CancellationToken.None);

        Assert.Equal(AccusationStatus.Judged, result.Status);
        Assert.True(result.Debrief!.Solved);
        Assert.Equal(["idea-3", "idea-2", "idea-6", "idea-5"], result.Debrief.IdeasInFoundOrder.Select(i => i.Id));
        Assert.True(resumed.AccusationMade);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            resumed.AccuseAsync("samir", "Second thoughts.", CancellationToken.None));
    }

    [Fact]
    public async Task Resume_refuses_progress_from_another_case()
    {
        await PlayHalfTheCase();
        var progress = _session.Capture();

        Assert.Throws<ArgumentException>(() => Resume(progress with
        {
            Slots = [.. progress.Slots, new SlotSave("slot99", PuzzleVersion.Original, 0, false, 0)],
        }));
        Assert.Throws<ArgumentException>(() => Resume(progress with { EvidenceFound = ["samir-1"] }));
        Assert.Throws<ArgumentException>(() => Resume(progress with { SolvedOrder = ["slot1"] }));
        Assert.Throws<ArgumentException>(() => Resume(progress with
        {
            AgentMemory = new Dictionary<string, AgentMemorySnapshot> { ["nawal"] = new AgentMemory().Capture() },
        }));
    }

    [Fact]
    public async Task Tutorial_resumes_offline_and_plays_to_the_end()
    {
        var tutorial = TutorialContent.Load("en_GB");
        using var session = tutorial.StartSession(new ManualClock());
        foreach (var slot in tutorial.Case.Slots.Take(2))
        {
            await session.SubmitAnswerAsync(slot.SlotId, slot.Original.ReferenceAnswer, CancellationToken.None);
        }

        await session.SubmitAnswerAsync("slot5", "?? ...", CancellationToken.None);
        session.Ask("samir", "tut.q.samir.night");
        session.Update(0.1);
        session.Update(0.1);

        var progress = session.Capture();
        using var resumed = tutorial.ResumeSession(new ManualClock(), progress);

        Assert.True(resumed.IsOffline);
        Assert.Empty(resumed.Agents);
        Assert.Empty(progress.AgentMemory);
        Assert.Equal(session.Evidence, resumed.Evidence);
        Assert.Equal(PuzzleVersion.Remedial, resumed.Progress("slot5").Version);
        Assert.Same(tutorial.Case.Slots.Single(s => s.SlotId == "slot5").Remedial, resumed.CurrentPuzzle("slot5"));
        Assert.Equal(session.World.AskLog, resumed.World.AskLog);
        Assert.Equal(session.MenuFor("samir").Select(q => q.Id), resumed.MenuFor("samir").Select(q => q.Id));

        foreach (var slot in tutorial.Case.Slots.Where(s => !resumed.Progress(s.SlotId).Solved))
        {
            var puzzle = resumed.CurrentPuzzle(slot.SlotId);
            var result = await resumed.SubmitAnswerAsync(slot.SlotId, puzzle.ReferenceAnswer, CancellationToken.None);
            Assert.Equal(VerdictKind.Correct, result.Verdict!.Kind);
        }

        Assert.True(resumed.World.GetFlag(CaseCompiler.KillerChainComplete));
        Assert.Equal(6, resumed.Evidence.Count);
    }

    [Fact]
    public async Task Capture_after_the_accusation_throws()
    {
        _model.Calls(FakeChatModel.Tool("submit_accusation_verdict", new { reasoningSound = true, feedback = "The court listens." }));
        await _session.AccuseAsync("gamal", "The ledger points to him.", CancellationToken.None);

        Assert.Throws<InvalidOperationException>(() => _session.Capture());
    }

    [Fact]
    public void Resume_gives_agents_the_saved_prologue_lines_and_the_saved_locale()
    {
        var progress = _session.Capture();

        using var resumed = InvestigationSession.Resume(
            _case, _template, _compiled, new FakeChatModel(), Fixtures.Setting, new ManualClock(), null, progress, locale: "ar_EG");

        Assert.Equal(Prologue, progress.PrologueMemory);
        Assert.All(resumed.Agents.Values, a => Assert.Equal(_session.Agents[a.Id].Profile.Knows, a.Profile.Knows));
        Assert.Equal("ar_EG", resumed.Locale);
    }

    [Fact]
    public void Offline_resume_refuses_agent_memory()
    {
        var tutorial = TutorialContent.Load("en_GB");
        using var session = tutorial.StartSession(new ManualClock());
        var progress = session.Capture();

        Assert.Empty(progress.PrologueMemory);
        Assert.Throws<ArgumentException>(() => tutorial.ResumeSession(new ManualClock(), progress with
        {
            AgentMemory = new Dictionary<string, AgentMemorySnapshot> { ["samir"] = new AgentMemory().Capture() },
        }));
    }

    [Fact]
    public void Deserialised_tutorial_save_resumes_offline()
    {
        var directory = Path.Combine(Path.GetTempPath(), "concessionaire-save-" + Guid.NewGuid().ToString("N"));
        try
        {
            var saved = SaveSamples.TutorialGame();
            var store = new SaveStore(directory, SaveMode.Tutorial, SaveSamples.OfflineCaseId);
            store.Write(saved);
            var load = store.Read(SaveSamples.ReadCase);
            Assert.Equal(SaveLoadStatus.Ok, load.Status);
            var game = load.Game!;
            var tutorial = SaveSamples.Tutorial;
            Assert.Equal(CaseJson.DeserializeCase(load.CaseJson!).Topic, tutorial.Case.Topic);
            Assert.Empty(SaveValidator.Validate(game, tutorial.Case, tutorial.Template));

            using var resumed = tutorial.ResumeSession(new ManualClock(), game.Progress, locale: game.Locale);

            Assert.True(resumed.IsOffline);
            Assert.Equal("ar_EG", resumed.Locale);
            Assert.Equal(saved.Progress.EvidenceFound, resumed.Evidence.Select(e => e.EvidenceId));
            Assert.True(resumed.Progress("slot1").Solved);
            Assert.Equal(PuzzleVersion.Remedial, resumed.Progress("slot5").Version);
            Assert.Contains(resumed.World.AskLog, a => a.QuestionId == "tut.q.samir.night");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Deserialised_campaign_save_resumes_with_agent_memory_and_prologue()
    {
        var directory = Path.Combine(Path.GetTempPath(), "concessionaire-save-" + Guid.NewGuid().ToString("N"));
        try
        {
            var saved = SaveSamples.CampaignGame();
            var store = new SaveStore(directory);
            store.Write(saved);
            var load = store.Read(SaveSamples.ReadCase);
            Assert.Equal(SaveLoadStatus.Ok, load.Status);
            var game = load.Game!;
            var c = CaseJson.DeserializeCase(load.CaseJson!);
            Assert.Empty(SaveValidator.Validate(game, c, SaveSamples.Template));

            using var resumed = InvestigationSession.Resume(
                c, SaveSamples.Template, SaveSamples.Compile(c), new FakeChatModel(), Fixtures.Setting, new ManualClock(), null, game.Progress, locale: game.Locale);

            Assert.Equal("fr", resumed.Locale);
            Assert.Equal(["gamal-3", "gamal-2", "gamal-6", "gamal-5"], resumed.Evidence.Select(e => e.EvidenceId));
            Assert.True(resumed.World.GetFlag(CaseCompiler.KillerChainComplete));
            Assert.Contains(CaseCompiler.KillerSecretId, resumed.AgentWorld.GetScene("gamal").UnlockedSecrets);
            Assert.Equal(c.Slots.Single(s => s.SlotId == "slot4").Remedial, resumed.CurrentPuzzle("slot4"));
            var memory = resumed.Agents["gamal"].Memory;
            Assert.Equal(saved.Progress.AgentMemory["gamal"].Recent, memory.Recent);
            Assert.Equal(saved.Progress.AgentMemory["gamal"].Beliefs, memory.Beliefs.Values);
            Assert.Equal("Gamal kept to the hall.", memory.Summary);
            Assert.All(resumed.Agents.Values, a => Assert.True(SaveSamples.PrologueLines.All(a.Profile.Knows.Contains)));
            Assert.Equal(7, memory.Record(memory.Recent.First().Message).Order);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void SlotProgress_restore_rejects_hint_over_3()
    {
        var restored = SlotProgress.Restore(PuzzleVersion.Remedial, 3, true, 4);

        Assert.Equal((PuzzleVersion.Remedial, 3, true, 4), (restored.Version, restored.HintLevel, restored.Solved, restored.Attempts));
        Assert.Throws<ArgumentOutOfRangeException>(() => SlotProgress.Restore(PuzzleVersion.Original, 4, false, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => SlotProgress.Restore(PuzzleVersion.Original, -1, false, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => SlotProgress.Restore(PuzzleVersion.Original, 0, false, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => SlotProgress.Restore(PuzzleVersion.Original, 0, true, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => SlotProgress.Restore((PuzzleVersion)7, 0, false, 1));
    }

    [Fact]
    public async Task Resume_judges_with_the_given_judge()
    {
        var judge = new HeldAccusationJudge();
        using var resumed = InvestigationSession.Resume(
            _case, _template, _compiled, new FakeChatModel(), Fixtures.Setting, new ManualClock(), Prologue, _session.Capture(), judge: judge);

        var accusing = resumed.AccuseAsync("gamal", "The evidence points to him.", CancellationToken.None);

        Assert.True(judge.Asked);
        Assert.True(resumed.IsAccusing);
        judge.Release();
        _context.RunUntil(() => accusing.IsCompleted);
        var result = await accusing;
        Assert.Equal(AccusationStatus.Judged, result.Status);
        Assert.False(resumed.IsAccusing);
    }

    private InvestigationSession Resume(InvestigationProgress progress) =>
        InvestigationSession.Resume(_case, _template, _compiled, new FakeChatModel(), Fixtures.Setting, new ManualClock(), Prologue, progress);

    /// <summary>Partial on slot1, a misconception on slot4, the killer's chain solved, a static ask and an agent exchange.</summary>
    private async Task PlayHalfTheCase()
    {
        await Answer("slot1", "partial");
        await Answer("slot4", "misconception");
        foreach (var slot in new[] { "slot3", "slot2", "slot6", "slot5" })
        {
            await Answer(slot, "correct");
        }

        _session.Ask("nawal", "gen.q.nawal");
        _session.Update(0.1);
        _session.Update(0.1);
        _session.Say("samir", "Where were you at nine?");
        _session.Update(0.1);
        _context.RunUntil(() => !_session.Runner.IsBusy("samir"));
        _session.LeaveConversation();
        _session.Agents["gamal"].Memory.NoteBelief("suspect", "The investigator is watching me.", 0.8);
        _session.Agents["gamal"].Memory.AdjustAttitude("player", -0.4, 0.3);
        _session.Agents["gamal"].Memory.Compact("Gamal kept to the hall.", 0);
    }

    private async Task Answer(string slotId, string kind)
    {
        _model.Calls(FakeChatModel.Tool("submit_verdict", new { kind, feedback = "The ledger answers.", hint = kind == "correct" ? null : "A hint." }));
        var result = await _session.SubmitAnswerAsync(slotId, "An answer.", CancellationToken.None);
        Assert.Equal(AnswerStatus.Judged, result.Status);
    }

    private static ConversationMessage Said() => new(
        1, new SendCommand(Guid.NewGuid(), Guid.Empty, "player", "gamal", new MessagePayload.Say("Again.", "en_GB")));

    private static string Read(string path) => File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", path));

    private static string Content(params string[] parts) =>
        Path.Combine([RepoPaths.Root, "game", "content", "investigation", .. parts]);

    private CompiledCase Compile(GeneratedCase generated)
    {
        var testimony = _template.StaticNpcs.ToDictionary(
            n => n.NpcId, n => StaticDialogueLoader.Parse(File.ReadAllText(Content("npcs", n.NpcId + ".json"))));
        var profiles = _template.Agents.ToDictionary(
            a => a, a => AgentProfile.FromJson(File.ReadAllText(Content("agents", a + ".json"))));
        return CaseCompiler.Compile(generated, _template, testimony, profiles, new Strings());
    }

    /// <summary>Holds the accusation verdict until released; puzzle answers are always correct.</summary>
    private sealed class HeldAccusationJudge : ILearningJudge
    {
        private readonly TaskCompletionSource<AccusationVerdict> _verdict = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool Asked { get; private set; }

        public void Release() => _verdict.SetResult(new AccusationVerdict(true, true, "Yes."));

        public Task<Verdict> JudgeAsync(
            TopicIdea idea, PuzzleContent puzzle, string answer, PuzzleVersion version, int currentHintLevel, string locale, CancellationToken ct) =>
            Task.FromResult(new Verdict(VerdictKind.Correct, "Feedback.", null));

        public Task<AccusationVerdict> JudgeAccusationAsync(
            GeneratedCase c,
            IReadOnlyCollection<string> suspectIds,
            IReadOnlyList<string> revealedEvidenceText,
            IReadOnlyCollection<string> revealedEvidenceIds,
            string accusedId,
            string explanation,
            IReadOnlyDictionary<string, string>? displayNames,
            string locale,
            CancellationToken ct)
        {
            Asked = true;
            return _verdict.Task;
        }
    }

    private sealed class Strings : ILineText
    {
        public string Resolve(string lineId, string locale) => $"[PLACEHOLDER {lineId}]";
    }
}
