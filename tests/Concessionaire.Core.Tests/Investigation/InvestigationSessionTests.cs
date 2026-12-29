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
using Concessionaire.Core.Localization;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Seam;
using Concessionaire.Core.Tests.Agents;
using Xunit;
using CaseSamples = Concessionaire.Core.Tests.Case.CaseSamples;

namespace Concessionaire.Core.Tests.Investigation;

public sealed class InvestigationSessionTests : IDisposable
{
    private readonly ManualSynchronizationContext _context = new();
    private readonly FakeChatModel _model = new();
    private readonly CaseTemplate _template = CaseSamples.Template();
    private readonly GeneratedCase _case;
    private readonly InvestigationSession _session;

    public InvestigationSessionTests()
    {
        // The killer is gamal: his chain is gamal-2, -3, -5 and -6 (slots 2, 3, 5 and 6).
        _case = CaseSamples.ValidCase(_template);
        _session = new InvestigationSession(_case, _template, Compile(_case), _model, Fixtures.Setting, new ManualClock(), ["A line Gamal said at the reception."]);
    }

    public void Dispose()
    {
        _session.Dispose();
        _context.Dispose();
    }

    [Fact]
    public async Task Correct_answer_reveals_slot_evidence_and_raises_event()
    {
        var found = new List<EvidenceEntry>();
        _session.EvidenceFound += found.Add;
        Judge("correct");

        var result = await _session.SubmitAnswerAsync("slot1", "The moon pulls the sea.", CancellationToken.None);

        Assert.Equal(AnswerStatus.Judged, result.Status);
        Assert.Equal(VerdictKind.Correct, result.Verdict!.Kind);
        Assert.True(_session.World.GetFlag(CaseCompiler.SolvedFlag("slot1")));
        Assert.True(_session.World.IsClueGlobal(CaseCompiler.EvidenceClue("gamal-1")));
        var entry = Assert.Single(found);
        Assert.Equal(new EvidenceEntry("gamal-1", "[PLACEHOLDER case.evidence.gamal-1]", "samir", null, "slot1"), entry);
        Assert.Equal(entry, Assert.Single(_session.Evidence));
        Assert.True(_session.Progress("slot1").Solved);
    }

    [Fact]
    public async Task Injected_judge_decides_answers_without_the_model()
    {
        var judge = new FixedJudge();
        using var session = new InvestigationSession(_case, _template, Compile(_case), _model, judge, Fixtures.Setting, new ManualClock());

        var result = await session.SubmitAnswerAsync("slot1", "The moon pulls the sea.", CancellationToken.None);

        Assert.Equal(VerdictKind.Correct, result.Verdict!.Kind);
        Assert.Equal(1, judge.Calls);
        Assert.Empty(_model.Requests);
    }

    [Fact]
    public async Task Misconception_switches_to_remedial()
    {
        Judge("misconception");

        var result = await _session.SubmitAnswerAsync("slot1", "The wind does it.", CancellationToken.None);

        Assert.Equal(VerdictKind.Misconception, result.Verdict!.Kind);
        Assert.Equal(PuzzleVersion.Remedial, _session.Progress("slot1").Version);
        Assert.Equal(1, _session.Progress("slot1").Attempts);
        Assert.Same(_case.Slots[0].Remedial, _session.CurrentPuzzle("slot1"));
        Assert.Empty(_session.Evidence);
        Assert.False(_session.World.GetFlag(CaseCompiler.SolvedFlag("slot1")));
    }

    [Fact]
    public async Task Partial_keeps_version_and_passes_current_hint_level()
    {
        Judge("partial", hint: "Look at the moon.");
        await _session.SubmitAnswerAsync("slot1", "Something about the sky.", CancellationToken.None);
        Judge("correct");

        await _session.SubmitAnswerAsync("slot1", "The moon's gravity.", CancellationToken.None);

        Assert.Same(_case.Slots[0].Original, _session.CurrentPuzzle("slot1"));
        Assert.True(_session.Progress("slot1").Solved);
        Assert.Equal(2, _session.Progress("slot1").Attempts);
        Assert.Contains("a hint that is a nudge", SystemPrompt(_model.Requests[0]), StringComparison.Ordinal);
        Assert.Contains("pointed hint", SystemPrompt(_model.Requests[1]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancelled_answer_does_not_apply_effects()
    {
        var gate = _model.StubbornGate();
        using var cts = new CancellationTokenSource();
        var task = _session.SubmitAnswerAsync("slot1", "The moon pulls the sea.", cts.Token);

        cts.Cancel();
        gate.SetResult(Verdict("correct"));
        _context.RunUntil(() => task.IsCompleted);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.False(_session.World.GetFlag(CaseCompiler.SolvedFlag("slot1")));
        Assert.Empty(_session.Evidence);
        Assert.Equal(0, _session.Progress("slot1").Attempts);
    }

    [Fact]
    public async Task Blank_answer_is_rejected_without_a_model_call_or_attempt()
    {
        var result = await _session.SubmitAnswerAsync("slot1", "   ", CancellationToken.None);

        Assert.Equal(AnswerStatus.Blank, result.Status);
        Assert.Empty(_model.Requests);
        Assert.Equal(0, _session.Progress("slot1").Attempts);
    }

    [Fact]
    public async Task Judge_failure_is_reported_and_not_an_attempt()
    {
        for (var i = 0; i < 3; i++)
        {
            _model.Calls(FakeChatModel.Tool("submit_verdict", new { kind = "nonsense", feedback = "x", hint = (string?)null }));
        }

        var result = await _session.SubmitAnswerAsync("slot1", "The moon.", CancellationToken.None);

        Assert.Equal(AnswerStatus.JudgeFailed, result.Status);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
        Assert.Null(result.Verdict);
        Assert.Equal(0, _session.Progress("slot1").Attempts);
    }

    [Fact]
    public async Task Solved_slot_is_not_judged_again()
    {
        Judge("correct");
        await _session.SubmitAnswerAsync("slot1", "The moon.", CancellationToken.None);

        var result = await _session.SubmitAnswerAsync("slot1", "The moon again.", CancellationToken.None);

        Assert.Equal(AnswerStatus.AlreadySolved, result.Status);
        Assert.Single(_model.Requests);
    }

    [Fact]
    public async Task Chain_complete_unlocks_killer_secret()
    {
        foreach (var slot in new[] { "slot2", "slot3", "slot5" })
        {
            await Solve(slot);
        }

        Assert.False(_session.World.GetFlag(CaseCompiler.KillerChainComplete));
        Assert.DoesNotContain(CaseCompiler.KillerSecretId, _session.AgentWorld.GetScene("gamal").UnlockedSecrets);

        await Solve("slot6");

        Assert.True(_session.World.GetFlag(CaseCompiler.KillerChainComplete));
        Assert.Contains(CaseCompiler.KillerSecretId, _session.AgentWorld.GetScene("gamal").UnlockedSecrets);
        var secret = Assert.Single(_session.Agents["gamal"].Profile.Secrets, s => s.Id == CaseCompiler.KillerSecretId);
        Assert.Equal(SecretPolicy.Lie, secret.Policy);
    }

    [Fact]
    public async Task Found_evidence_reaches_the_agents_scene_and_no_more()
    {
        Assert.Empty(_session.AgentWorld.GetScene("samir").FoundEvidence);

        await Solve("slot1");
        await Solve("slot2");

        foreach (var agent in new[] { "gamal", "samir" })
        {
            var found = _session.AgentWorld.GetScene(agent).FoundEvidence;
            Assert.Equal(2, found.Count);
            Assert.StartsWith("[PLACEHOLDER case.evidence.gamal-1]", found[0], StringComparison.Ordinal);
            Assert.Contains("points at", found[0], StringComparison.Ordinal);
            Assert.StartsWith("[PLACEHOLDER case.evidence.gamal-2]", found[1], StringComparison.Ordinal);
            Assert.DoesNotContain(found, line => line.Contains("gamal-3", StringComparison.Ordinal));
        }

        var prompt = new PromptBuilder(Fixtures.Setting).BuildDynamicSuffix(
            _session.Agents["samir"].Profile, new AgentMemory(), _session.AgentWorld.GetScene("samir"), _session.AgentWorld, StimulusKind.Idle, null);
        Assert.Contains("[PLACEHOLDER case.evidence.gamal-2]", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("[PLACEHOLDER case.evidence.gamal-3]", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unlocked_killer_secret_still_tells_him_to_deny()
    {
        foreach (var slot in new[] { "slot2", "slot3", "slot5", "slot6" })
        {
            await Solve(slot);
        }

        var prompt = new PromptBuilder(Fixtures.Setting).BuildDynamicSuffix(
            _session.Agents["gamal"].Profile, new AgentMemory(), _session.AgentWorld.GetScene("gamal"), _session.AgentWorld, StimulusKind.Idle, null);

        Assert.Contains($"{CaseCompiler.KillerSecretId}: the evidence now points at this", prompt, StringComparison.Ordinal);
        Assert.Contains("Do not confess it", prompt, StringComparison.Ordinal);
    }

    /// <summary>The case is in one language; everything authored beside it follows the player, and models read English.</summary>
    [Fact]
    public async Task Evidence_and_confession_of_a_written_case_follow_the_player_and_the_judge_reads_English()
    {
        var c = _case with { Locale = "ar_EG" };
        using var session = new InvestigationSession(c, _template, Compile(c, new Named()), _model, Fixtures.Setting, new ManualClock());
        Judge("correct");
        await session.SubmitAnswerAsync("slot2", "The moon pulls the sea.", CancellationToken.None);
        session.DiscoverSceneEvidence(session.SceneEvidence[0].Id);
        foreach (var locale in Locales.All.Select(l => l.Code))
        {
            session.Locale = locale;
            Assert.Equal(2, session.Evidence.Count);
            Assert.All(session.Evidence.Concat(session.Board().SelectMany(b => b.Cards).Select(k => k.Entry)), e => Assert.StartsWith(locale + ": ", e.Text, StringComparison.Ordinal));
        }

        Assert.Throws<InvalidOperationException>(() => session.Reword(c, Compile(c, new Named())));
        session.Locale = "fr";
        JudgeAccusation(sound: true);
        var debrief = (await session.AccuseAsync("gamal", "The evidence points to him.", CancellationToken.None)).Debrief!;

        Assert.Equal("fr: case.secret.gamal", debrief.Confession);
        Assert.All(debrief.KillerChain, e => Assert.StartsWith("fr: ", e.Text, StringComparison.Ordinal));
        var read = _model.Requests.Last().Messages.Last(m => m.Role == ChatRole.User).Content!;
        Assert.Contains("- en_GB: case.evidence.gamal-2", read, StringComparison.Ordinal);
        Assert.DoesNotContain("fr: ", read, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Second_accusation_throws()
    {
        JudgeAccusation(sound: true);
        await _session.AccuseAsync("gamal", "The evidence points to him.", CancellationToken.None);

        Assert.True(_session.AccusationMade);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _session.AccuseAsync("samir", "Second thoughts.", CancellationToken.None));
    }

    [Fact]
    public async Task Accusation_judge_failure_is_not_the_one_attempt()
    {
        for (var i = 0; i < 3; i++)
        {
            _model.Calls(FakeChatModel.Tool("submit_accusation_verdict", new { feedback = "x" }));
        }

        var result = await _session.AccuseAsync("gamal", "The evidence points to him.", CancellationToken.None);

        Assert.Equal(AccusationStatus.JudgeFailed, result.Status);
        Assert.Null(result.Debrief);
        Assert.False(_session.AccusationMade);
    }

    [Fact]
    public async Task Accusation_sees_only_revealed_evidence_text_and_display_names()
    {
        await Solve("slot2");
        JudgeAccusation(sound: true);

        await _session.AccuseAsync("gamal", "The evidence points to him.", CancellationToken.None);

        var user = _model.Requests.Last().Messages.Last(m => m.Role == ChatRole.User).Content!;
        Assert.Contains("PLACEHOLDER case.evidence.gamal-2", user, StringComparison.Ordinal);
        Assert.DoesNotContain("gamal-3", user, StringComparison.Ordinal);
        Assert.Contains("<accused>Gamal</accused>", user, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Debrief_lists_ideas_in_found_order_and_unsolved_ids()
    {
        await Solve("slot3");
        await Solve("slot1");
        JudgeAccusation(sound: true);

        var result = await _session.AccuseAsync("gamal", "The evidence points to him.", CancellationToken.None);

        var debrief = result.Debrief!;
        Assert.True(debrief.Solved);
        Assert.Equal("gamal", debrief.KillerId);
        Assert.Equal("gamal", debrief.AccusedId);
        Assert.Equal("The court listens.", debrief.Feedback);
        Assert.Equal(["idea-3", "idea-1"], debrief.IdeasInFoundOrder.Select(i => i.Id));
        Assert.Equal(["idea-2", "idea-4", "idea-5", "idea-6"], debrief.UnsolvedIdeaIds);
        Assert.Equal(["gamal-2", "gamal-3", "gamal-5", "gamal-6"], debrief.KillerChain.Select(e => e.EvidenceId));
        Assert.All(debrief.KillerChain, e => Assert.StartsWith("[PLACEHOLDER case.evidence.", e.Text, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Debrief_carries_the_killers_confession_and_the_unsolved_ideas()
    {
        await Solve("slot2");
        JudgeAccusation(sound: true);

        var debrief = (await _session.AccuseAsync("gamal", "The evidence points to him.", CancellationToken.None)).Debrief!;

        Assert.Equal("[PLACEHOLDER case.secret.gamal]", debrief.Confession);
        Assert.Equal(["idea-1", "idea-3", "idea-4", "idea-5", "idea-6"], debrief.UnsolvedIdeas.Select(i => i.Id));
        Assert.Equal(debrief.UnsolvedIdeaIds, debrief.UnsolvedIdeas.Select(i => i.Id));
    }

    [Fact]
    public async Task Board_pins_found_evidence_and_strikes_out_what_is_cleared()
    {
        await Solve("slot1");
        await Solve("slot4");

        var board = _session.Board();

        Assert.Equal(["gamal", "samir", null], board.Select(c => c.SuspectId));
        Assert.Equal(["gamal", "samir"], _session.Suspects);
        var accusing = Assert.Single(board[1].Cards);
        Assert.Equal("gamal-1", accusing.Entry.EvidenceId);
        Assert.True(accusing.Cleared);
        Assert.Equal(1, accusing.SlotNumber);
        Assert.Equal("gamal-4", Assert.Single(board[2].Cards).Entry.EvidenceId);
    }

    [Fact]
    public async Task Wrong_suspect_closes_the_case_wrongly()
    {
        JudgeAccusation(sound: true);

        var result = await _session.AccuseAsync("samir", "The evidence points to him.", CancellationToken.None);

        Assert.False(result.Debrief!.Solved);
        Assert.Equal("gamal", result.Debrief.KillerId);
    }

    [Fact]
    public void Player_say_to_static_npc_is_rejected()
    {
        var result = _session.Say("nawal", "Good evening.");

        Assert.Equal(CommandStatus.Rejected, result.Status);
        Assert.Equal(RejectionCode.KindNotAccepted, result.Rejection!.Code);
    }

    [Fact]
    public void Player_say_to_agent_reaches_the_player_and_the_agent()
    {
        var heard = new List<ConversationMessage>();
        _session.PlayerHeard += heard.Add;

        var result = _session.Say("samir", "Where were you?");
        _session.Update(0.1);

        Assert.Equal(CommandStatus.Queued, result.Status);
        var said = Assert.Single(heard).Command;
        Assert.Equal("samir", said.To);
        Assert.Equal(new MessagePayload.Say("Where were you?", "en_GB"), said.Payload);
        Assert.Contains(_session.Agents["samir"].Memory.Recent, e => e.Message.Command == said);
    }

    [Fact]
    public void Static_menu_ask_is_answered_to_the_player()
    {
        var heard = new List<ConversationMessage>();
        _session.PlayerHeard += heard.Add;
        var menu = _session.MenuFor("nawal");

        // Her earring question waits until the earring is found in the office.
        Assert.Equal(["q.nawal.t1", "gen.q.nawal"], menu.Select(q => q.Id));
        Assert.Equal(CommandStatus.Queued, _session.Ask("nawal", "gen.q.nawal").Status);
        _session.Update(0.1);
        _session.Update(0.1);

        var answer = Assert.IsType<MessagePayload.Answer>(heard.Last().Command.Payload);
        Assert.Equal("gen.a.nawal", answer.AnswerId);
        Assert.True(_session.World.IsCodexUnlocked(CaseCompiler.IdeaEntry(_case.NpcLines[0].IdeaId)));
        Assert.Equal(CommandStatus.Rejected, _session.Ask("nawal", "q.missing").Status);
    }

    [Fact]
    public void Talk_joins_npcs_into_one_group_conversation()
    {
        _session.Talk("gamal");
        _session.Talk("nawal");

        var scene = _session.AgentWorld.GetScene("gamal");
        Assert.Equal(_session.CurrentConversation!.ConversationId, scene.ConversationId);
        Assert.Equal(["gamal", "nawal", InvestigationSession.PlayerId], scene.Present.Select(a => a.Id).OrderBy(id => id, StringComparer.Ordinal));
        Assert.Contains(scene.Menus, m => m.NpcId == "nawal");
        Assert.Null(_session.AgentWorld.GetScene("samir").ConversationId);

        _session.LeaveConversation();
        Assert.Null(_session.AgentWorld.GetScene("gamal").ConversationId);
    }

    [Fact]
    public void Agents_never_see_topic_content_even_in_a_group()
    {
        _session.Talk("gamal");
        _session.Ask("nawal", "gen.q.nawal");
        _session.Update(0.1);
        _session.Update(0.1);

        var scene = _session.AgentWorld.GetScene("gamal");
        var menu = Assert.Single(scene.Menus, m => m.NpcId == "nawal");
        Assert.DoesNotContain(menu.Questions, q => q.QuestionId.StartsWith("gen.", StringComparison.Ordinal));
        var transcript = string.Join("\n", _session.Agents["gamal"].Memory.Recent
            .Select(e => PromptBuilder.RenderEntry(e, "gamal", _session.AgentWorld)));
        Assert.Contains(InvestigationAgentWorld.TopicStandIn, transcript, StringComparison.Ordinal);
        Assert.DoesNotContain(_case.NpcLines[0].Question, transcript, StringComparison.Ordinal);
        Assert.DoesNotContain(_case.NpcLines[0].Answer, transcript, StringComparison.Ordinal);
    }

    [Fact]
    public void Agent_asking_a_topic_question_is_rejected_by_the_seam()
    {
        _session.Talk("gamal");
        _session.Talk("nawal");
        var seam = _session.CurrentConversation!;

        var result = seam.Send(new SendCommand(Guid.NewGuid(), seam.ConversationId, "gamal", "nawal", new MessagePayload.Ask("gen.q.nawal")));

        Assert.Equal(RejectionCode.QuestionNotAvailable, result.Rejection!.Code);
        Assert.Empty(_session.World.CodexEntries);
    }

    [Fact]
    public void Static_answer_is_delivered_before_the_conversation_is_rebuilt()
    {
        var heard = new List<ConversationMessage>();
        _session.PlayerHeard += heard.Add;

        _session.Ask("nawal", "q.nawal.t1");
        _session.Talk("samir");

        var answer = Assert.IsType<MessagePayload.Answer>(heard.Last().Command.Payload);
        Assert.Equal("a.nawal.t1", answer.AnswerId);
    }

    [Fact]
    public async Task Second_answer_while_judging_is_busy()
    {
        var gate = _model.StubbornGate();
        var first = _session.SubmitAnswerAsync("slot1", "The moon.", CancellationToken.None);

        var second = await _session.SubmitAnswerAsync("slot1", "The moon again.", CancellationToken.None);

        Assert.Equal(AnswerStatus.Busy, second.Status);
        gate.SetResult(Verdict("correct"));
        _context.RunUntil(() => first.IsCompleted);
        Assert.Equal(AnswerStatus.Judged, (await first).Status);
        Assert.Single(_model.Requests);
    }

    [Fact]
    public async Task Cancelled_judgement_releases_the_slot_for_a_retry()
    {
        var gate = _model.StubbornGate();
        using var cts = new CancellationTokenSource();
        var task = _session.SubmitAnswerAsync("slot1", "The moon.", cts.Token);
        cts.Cancel();
        gate.SetResult(Verdict("correct"));
        _context.RunUntil(() => task.IsCompleted);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Judge("correct");

        var retry = await _session.SubmitAnswerAsync("slot1", "The moon.", CancellationToken.None);

        Assert.Equal(AnswerStatus.Judged, retry.Status);
        Assert.True(_session.Progress("slot1").Solved);
    }

    [Fact]
    public async Task Chain_is_complete_when_the_last_piece_is_announced()
    {
        var completeWhenRaised = new List<bool>();
        _session.EvidenceFound += _ => completeWhenRaised.Add(_session.World.GetFlag(CaseCompiler.KillerChainComplete));
        foreach (var slot in new[] { "slot2", "slot3", "slot5", "slot6" })
        {
            await Solve(slot);
        }

        Assert.Equal([false, false, false, true], completeWhenRaised);
    }

    [Fact]
    public async Task After_the_accusation_nothing_more_is_judged_or_said()
    {
        JudgeAccusation(sound: true);
        await _session.AccuseAsync("gamal", "The evidence points to him.", CancellationToken.None);
        var calls = _model.Requests.Count;

        var answer = await _session.SubmitAnswerAsync("slot1", "The moon.", CancellationToken.None);

        Assert.Equal(AnswerStatus.Closed, answer.Status);
        Assert.False(_session.Talk("samir"));
        Assert.Equal(RejectionCode.ConversationClosed, _session.Say("samir", "Well?").Rejection!.Code);
        Assert.Equal(RejectionCode.ConversationClosed, _session.Ask("nawal", "q.nawal.t1").Rejection!.Code);
        _session.Update(60);
        Assert.Equal(calls, _model.Requests.Count);
        Assert.Null(_session.CurrentConversation);
    }

    [Fact]
    public async Task After_dispose_answers_are_closed()
    {
        _session.Dispose();

        var answer = await _session.SubmitAnswerAsync("slot1", "The moon.", CancellationToken.None);

        Assert.Equal(AnswerStatus.Closed, answer.Status);
        Assert.False(_session.Talk("samir"));
        Assert.Empty(_model.Requests);
    }

    [Fact]
    public void Case_whose_slot_reveals_unknown_evidence_is_refused()
    {
        var compiled = Compile(_case);
        var bySlot = compiled.EvidenceBySlot.ToDictionary(p => p.Key, p => p.Value);
        bySlot["slot1"] = "samir-1";

        Assert.Throws<ArgumentException>(() =>
            new InvestigationSession(_case, _template, compiled with { EvidenceBySlot = bySlot }, _model, Fixtures.Setting, new ManualClock()));
    }

    [Fact]
    public void Suspects_on_a_model_need_a_setting()
    {
        var error = Assert.Throws<ArgumentNullException>(() =>
            new InvestigationSession(_case, _template, Compile(_case), _model, null, new ManualClock()));

        Assert.Equal("setting", error.ParamName);
    }

    [Fact]
    public void Agents_remember_the_prologue()
    {
        Assert.All(_session.Agents.Values, a => Assert.Contains("A line Gamal said at the reception.", a.Profile.Knows));
    }

    [Fact]
    public void Agent_model_request_carries_known_facts_and_the_prologue()
    {
        _model.Calls(FakeChatModel.Tool("pass", new { }));

        _session.Say("gamal", "What did you hear tonight?");
        _session.Update(0.1);

        var system = SystemPrompt(Assert.Single(_model.Requests));
        Assert.All(_session.Agents["gamal"].Profile.Knows, fact => Assert.Contains($"- {fact}\n", system, StringComparison.Ordinal));
        Assert.Contains("- A line Gamal said at the reception.\n", system, StringComparison.Ordinal);
        Assert.Contains("[PLACEHOLDER case.evidence.gamal-2]", system, StringComparison.Ordinal);
        Assert.DoesNotContain("[PLACEHOLDER case.evidence.gamal-1]", system, StringComparison.Ordinal);
    }

    private static string Content(params string[] parts) =>
        Path.Combine([RepoPaths.Root, "game", "content", "investigation", .. parts]);

    private CompiledCase Compile(GeneratedCase generated, ILineText? strings = null)
    {
        var testimony = _template.StaticNpcs.ToDictionary(
            n => n.NpcId, n => StaticDialogueLoader.Parse(File.ReadAllText(Content("npcs", n.NpcId + ".json"))));
        var profiles = _template.Agents.ToDictionary(
            a => a, a => AgentProfile.FromJson(File.ReadAllText(Content("agents", a + ".json"))));
        return CaseCompiler.Compile(generated, _template, testimony, profiles, strings ?? new Strings());
    }

    private static string SystemPrompt(ChatRequest request) => request.Messages.First(m => m.Role == ChatRole.System).Content!;

    private static ChatResult Verdict(string kind, string? hint = null) =>
        FakeChatModel.Result(FakeChatModel.Tool("submit_verdict", new { kind, feedback = "The ledger answers.", hint }));

    private void Judge(string kind, string? hint = null) =>
        _model.Calls(FakeChatModel.Tool("submit_verdict", new { kind, feedback = "The ledger answers.", hint }));

    private void JudgeAccusation(bool sound) =>
        _model.Calls(FakeChatModel.Tool("submit_accusation_verdict", new { reasoningSound = sound, feedback = "The court listens." }));

    private async Task Solve(string slotId)
    {
        Judge("correct");
        var result = await _session.SubmitAnswerAsync(slotId, "A sound answer.", CancellationToken.None);
        Assert.Equal(VerdictKind.Correct, result.Verdict!.Kind);
    }

    private sealed class FixedJudge : ILearningJudge
    {
        public int Calls { get; private set; }

        public Task<Verdict> JudgeAsync(
            TopicIdea idea, PuzzleContent puzzle, string answer, PuzzleVersion version, int currentHintLevel, string locale, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(new Verdict(VerdictKind.Correct, "Fixed.", null));
        }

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
            Task.FromResult(new AccusationVerdict(accusedId == c.KillerId, true, "Fixed."));
    }

    /// <summary>Gives every line as its language and its key.</summary>
    private sealed class Named : ILineText
    {
        public string Resolve(string lineId, string locale) => $"{locale}: {lineId}";
    }

    private sealed class Strings : ILineText
    {
        public string Resolve(string lineId, string locale) => $"[PLACEHOLDER {lineId}]";
    }
}
