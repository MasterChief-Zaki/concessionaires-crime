using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Seam;
using Xunit;

namespace Concessionaire.Core.Tests.Agents;

public sealed class AgentRunnerTests : IDisposable
{
    private readonly ManualSynchronizationContext _context = new();
    private readonly FakeWorld _world = new();
    private readonly FakeGateway _gateway = new();
    private readonly FakeChatModel _model = new();
    private readonly SeamRegistry _registry = new();
    private readonly TestParticipant _player = new("player");
    private readonly List<ThoughtReport> _reports = new();
    private AgentRunner _runner = null!;
    private ConversationSeam _seam = null!;

    public void Dispose()
    {
        _runner?.Dispose();
        _context.Dispose();
    }

    [Fact]
    public void AddressedAgentSpeaksThroughTheSeam()
    {
        Start();
        _model.Calls(FakeChatModel.Tool(AgentTools.Say, new { text = "test reply", to = "player" }));

        PlayerSays("test question", to: "agent-a");
        RunThoughts();

        var command = LastFrom("agent-a");
        Assert.Equal("player", command.To);
        Assert.Equal(new MessagePayload.Say("test reply", "en_GB"), command.Payload);
        var report = Assert.Single(_reports);
        Assert.Equal(ThoughtOutcome.Acted, report.Outcome);
        Assert.Equal(new ChatUsage(10, 5), report.Usage);
        var request = Assert.Single(_model.Requests);
        Assert.Equal(AgentTools.All, request.Tools);
        Assert.Equal("player", request.Turn!.AddressedBy);
        Assert.Contains("has just addressed you", request.Messages[1].Content);
    }

    [Fact]
    public void RejectedCallsAreReturnedAndTheModelRetries()
    {
        Start();
        _model.Calls(FakeChatModel.Tool(AgentTools.Ask, new { npc = "npc", question_id = "q.wrong" }))
            .Calls(FakeChatModel.Tool(AgentTools.Ask, new { npc = "npc", question_id = "q.one" }));

        PlayerSays("test", to: "agent-a");
        RunThoughts();

        Assert.Equal(2, _model.Requests.Count);
        var toolResult = _model.Requests[1].Messages[^1];
        Assert.Equal(ChatRole.Tool, toolResult.Role);
        Assert.Contains("Valid questions for npc: q.one", toolResult.Content);
        Assert.Equal(new MessagePayload.Ask("q.one"), LastFrom("agent-a").Payload);
        Assert.Equal(2, Assert.Single(_reports).Steps);
    }

    [Fact]
    public void LeakingSpeechIsRejectedAndRetried()
    {
        Start();
        _model.Calls(FakeChatModel.Tool(AgentTools.Say, new { text = "it was phrase one" }))
            .Calls(FakeChatModel.Tool(AgentTools.Say, new { text = "test safe line" }));

        PlayerSays("test", to: "agent-a");
        RunThoughts();

        Assert.Contains("secret 's1'", _model.Requests[1].Messages[^1].Content);
        Assert.Equal(new MessagePayload.Say("test safe line", "en_GB"), LastFrom("agent-a").Payload);
        Assert.Single(_seam.Ledger, m => m.Command.SenderId == "agent-a");
    }

    [Fact]
    public void StepCapEndsInAnAutomaticPass()
    {
        Start();
        _model.Default = _ => FakeChatModel.Result(FakeChatModel.Tool(AgentTools.NoteBelief, new { key = "k", text = "test", confidence = 0.5 }));

        PlayerSays("test", to: "agent-a");
        RunThoughts();

        Assert.Equal(4, _model.Requests.Count);
        Assert.IsType<MessagePayload.Pass>(LastFrom("agent-a").Payload);
        var report = Assert.Single(_reports);
        Assert.Equal(ThoughtOutcome.AutoPassed, report.Outcome);
        Assert.Equal(4, report.Steps);
        Assert.False(_runner.IsBusy("agent-a"));
    }

    [Fact]
    public void PlainTextIsHandedBackOnceSoTheLineIsHeard()
    {
        Start();
        _model.Text("test line").Calls(FakeChatModel.Tool(AgentTools.Say, new { text = "test line" }));

        PlayerSays("test", to: "agent-a");
        RunThoughts();

        var retry = _model.Requests[1].Messages;
        Assert.Equal(ChatRole.Assistant, retry[^2].Role);
        Assert.Equal("test line", retry[^2].Content);
        Assert.Equal(ChatRole.User, retry[^1].Role);
        Assert.Contains("call say", retry[^1].Content);
        Assert.Null(_model.Requests[0].RequiredTool);
        Assert.Equal(AgentTools.Say, _model.Requests[1].RequiredTool);
        Assert.Equal(new MessagePayload.Say("test line", "en_GB"), LastFrom("agent-a").Payload);
        var report = Assert.Single(_reports);
        Assert.Equal(ThoughtOutcome.Acted, report.Outcome);
        Assert.Equal(2, report.Steps);
    }

    [Fact]
    public void PlainTextFromAnAgentNobodyAddressedMayStillBecomeAPass()
    {
        Start();
        _model.Text("test line");

        PlayerSays("test", to: null);
        RunThoughts();

        Assert.Equal(2, _model.Requests.Count);
        Assert.Null(_model.Requests[1].RequiredTool);
        Assert.IsType<MessagePayload.Pass>(LastFrom("agent-a").Payload);
    }

    [Fact]
    public void PlainTextHandedBackStillMeetsTheLeakGuard()
    {
        Start();
        _model.Text("it was phrase one")
            .Calls(FakeChatModel.Tool(AgentTools.Say, new { text = "it was phrase one" }))
            .Calls(FakeChatModel.Tool(AgentTools.Say, new { text = "test safe line" }));

        PlayerSays("test", to: "agent-a");
        RunThoughts();

        Assert.Equal(new MessagePayload.Say("test safe line", "en_GB"), LastFrom("agent-a").Payload);
        Assert.Single(_seam.Ledger, m => m.Command.SenderId == "agent-a");
    }

    [Fact]
    public void PlainTextTwiceBecomesAPass()
    {
        Start();
        _model.Text("test text only").Text("test text again");

        PlayerSays("test", to: "agent-a");
        RunThoughts();

        Assert.Equal(2, _model.Requests.Count);
        Assert.IsType<MessagePayload.Pass>(LastFrom("agent-a").Payload);
        Assert.Equal(ThoughtOutcome.AutoPassed, Assert.Single(_reports).Outcome);
    }

    [Fact]
    public void PlainTextOnTheLastStepBecomesAPass()
    {
        Start(new AgentRunnerOptions { MaxStepsPerThought = 1 });
        _model.Text("test text only");

        PlayerSays("test", to: "agent-a");
        RunThoughts();

        Assert.Single(_model.Requests);
        Assert.IsType<MessagePayload.Pass>(LastFrom("agent-a").Payload);
    }

    [Fact]
    public void EmptyReplyBecomesAPassWithoutAnotherCall()
    {
        Start();
        _model.Text(" ");

        PlayerSays("test", to: "agent-a");
        RunThoughts();

        Assert.Single(_model.Requests);
        Assert.IsType<MessagePayload.Pass>(LastFrom("agent-a").Payload);
    }

    [Fact]
    public void ModelFailuresBecomeAPass()
    {
        Start();
        _model.Throws(new ChatModelException(ChatErrorKind.Server, "test failure", 500));

        PlayerSays("test", to: "agent-a");
        RunThoughts();

        Assert.IsType<MessagePayload.Pass>(LastFrom("agent-a").Payload);
        var report = Assert.Single(_reports);
        Assert.Equal(ThoughtOutcome.AutoPassed, report.Outcome);
        Assert.Equal("test failure", report.Error);
    }

    [Fact]
    public void LaterCallsAfterATurnEndingCallAreSkipped()
    {
        Start();
        _model.Calls(
            FakeChatModel.Tool(AgentTools.NoteBelief, new { key = "k", text = "test", confidence = 1 }),
            FakeChatModel.Tool(AgentTools.Say, new { text = "first" }),
            FakeChatModel.Tool(AgentTools.Say, new { text = "second" }));

        PlayerSays("test", to: "agent-a");
        RunThoughts();

        Assert.Single(_seam.Ledger, m => m.Command.SenderId == "agent-a");
        Assert.Equal(new MessagePayload.Say("first", "en_GB"), LastFrom("agent-a").Payload);
        Assert.Equal(2, _seam.Ledger.Count);
    }

    [Fact]
    public void InvalidatedThoughtsAreCancelledAndDiscarded()
    {
        Start();
        _model.Gate();

        PlayerSays("test", to: "agent-a");
        _runner.Update();
        _runner.Invalidate("agent-a");
        _context.RunUntil(() => _reports.Count == 1);
        _seam.Pump();

        Assert.Equal(ThoughtOutcome.Discarded, _reports[0].Outcome);
        Assert.DoesNotContain(_seam.Ledger, m => m.Command.SenderId == "agent-a");
    }

    [Fact]
    public void ResultsArrivingAfterInvalidationAreDiscarded()
    {
        Start();
        var gate = _model.StubbornGate();

        PlayerSays("test", to: "agent-a");
        _runner.Update();
        _runner.Invalidate("agent-a");
        gate.SetResult(FakeChatModel.Result(FakeChatModel.Tool(AgentTools.Say, new { text = "late" })));
        RunThoughts();

        Assert.Equal(ThoughtOutcome.Discarded, Assert.Single(_reports).Outcome);
        Assert.DoesNotContain(_seam.Ledger, m => m.Command.SenderId == "agent-a");
    }

    [Fact]
    public void ResultsForAConversationThatEndedAreDiscarded()
    {
        Start();
        var gate = _model.Gate();

        PlayerSays("test", to: "agent-a");
        _runner.Update();
        _world.Scenes["agent-a"] = Fixtures.Scene(inConversation: false);
        gate.SetResult(FakeChatModel.Result(FakeChatModel.Tool(AgentTools.Say, new { text = "late" })));
        RunThoughts();

        Assert.Equal(ThoughtOutcome.Discarded, Assert.Single(_reports).Outcome);
        Assert.Empty(_gateway.Calls);
        Assert.DoesNotContain(_seam.Ledger, m => m.Command.SenderId == "agent-a");
    }

    [Fact]
    public void TimedOutThoughtsPass()
    {
        Start(new AgentRunnerOptions { ThoughtTimeout = TimeSpan.FromMilliseconds(30) });
        _model.Gate();

        PlayerSays("test", to: "agent-a");
        _runner.Update();
        _context.RunUntil(() => _reports.Count == 1);
        _seam.Pump();

        Assert.Equal(ThoughtOutcome.AutoPassed, _reports[0].Outcome);
        Assert.Equal("timeout", _reports[0].Error);
        Assert.IsType<MessagePayload.Pass>(LastFrom("agent-a").Payload);
    }

    [Fact]
    public void AtMostTwoThoughtsRunAcrossAgents()
    {
        Start(agents: ["agent-a", "agent-b", "agent-c"]);
        var gates = new[] { _model.Gate(), _model.Gate(), _model.Gate() };

        PlayerSays("test", to: "agent-a");
        PlayerSays("test", to: "agent-b");
        PlayerSays("test", to: "agent-c");
        _runner.Update();

        Assert.Equal(2, _model.InFlight);
        Assert.Equal(2, _runner.ActiveThoughts);
        Assert.True(_runner.HasPending("agent-c"));

        gates[0].SetResult(FakeChatModel.Result(FakeChatModel.Tool(AgentTools.Pass, new { })));
        _context.RunUntil(() => _model.Requests.Count == 3);
        Assert.Equal(2, _model.InFlight);

        gates[1].SetResult(FakeChatModel.Result(FakeChatModel.Tool(AgentTools.Pass, new { })));
        gates[2].SetResult(FakeChatModel.Result(FakeChatModel.Tool(AgentTools.Pass, new { })));
        _context.RunUntil(() => _reports.Count == 3);
        Assert.Equal(2, _model.MaxInFlight);
        Assert.Equal(0, _runner.ActiveThoughts);
    }

    [Fact]
    public void AddressedAgentsThinkFirst()
    {
        Start(new AgentRunnerOptions { MaxConcurrent = 1 }, ["agent-a", "agent-b"]);

        PlayerSays("test to everyone", to: null);
        PlayerSays("test to b", to: "agent-b");
        RunThoughts();

        Assert.Equal(["agent-b", "agent-a"], _model.Requests.Select(r => r.Turn!.AgentId));
    }

    [Fact]
    public void AnAgentHasOneThoughtAtATime()
    {
        Start();
        var gate = _model.Gate();

        PlayerSays("first", to: "agent-a");
        _runner.Update();
        PlayerSays("second", to: "agent-a");
        _runner.Update();

        Assert.Single(_model.Requests);
        Assert.True(_runner.IsBusy("agent-a"));

        gate.SetResult(FakeChatModel.Result(FakeChatModel.Tool(AgentTools.Pass, new { })));
        _context.RunUntil(() => _reports.Count == 2);
        Assert.Equal(2, _model.Requests.Count);
    }

    [Fact]
    public void OwnOverheardAndPassMessagesAreRememberedButDoNotTrigger()
    {
        Start(agents: ["agent-a", "agent-b"]);

        Send("agent-a", "player", new MessagePayload.Say("test aside", "en_GB"));
        Send("player", null, new MessagePayload.Pass());
        _seam.Pump();

        Assert.False(_runner.HasPending("agent-a"));
        Assert.False(_runner.HasPending("agent-b"));
        Assert.Equal(2, _memories["agent-b"].Recent.Count);
    }

    [Fact]
    public void TickWakesOnlyIdleAgentsOutsideConversations()
    {
        Start(agents: ["agent-a", "agent-b"]);
        _world.Scenes["agent-a"] = Fixtures.Scene(inConversation: false);
        var gate = _model.Gate();

        _runner.Tick();
        Assert.Equal(["agent-a"], _model.Requests.Select(r => r.Turn!.AgentId));
        Assert.Contains("Nothing is happening", _model.Requests[0].Messages[1].Content);

        _runner.Tick();
        Assert.Single(_model.Requests);
        Assert.False(_runner.HasPending("agent-a"));

        gate.SetResult(FakeChatModel.Result(FakeChatModel.Tool(AgentTools.MoveTo, new { location = "loc.garden" })));
        RunThoughts();
        Assert.Equal(["move agent-a loc.garden"], _gateway.Calls);
        Assert.Equal(ThoughtOutcome.Acted, Assert.Single(_reports).Outcome);
    }

    [Fact]
    public void CueWakesAnAgentInAConversation()
    {
        Start();
        _world.Scenes["agent-a"] = Fixtures.Scene(beats: [new StoryBeat("beat.1", "test beat", true)]);
        _world.BeatTexts[("beat.1", "en_GB")] = "test beat line";
        _model.Calls(FakeChatModel.Tool(AgentTools.SayBeat, new { beat_id = "beat.1" }));

        _runner.Cue("agent-a");
        RunThoughts();

        Assert.Equal(new MessagePayload.Say("test beat line", "en_GB"), LastFrom("agent-a").Payload);
        Assert.Contains("calls for you to speak", _model.Requests[0].Messages[1].Content);
    }

    [Fact]
    public void EvictedMemoryIsCompactedThroughTheModel()
    {
        Start(new AgentRunnerOptions { CompactionThreshold = 2 }, recentCapacity: 1);
        _model.Default = request => request.Tools.Count == 0
            ? new ChatResult(new ChatMessage(ChatRole.Assistant, "test compacted"), ChatUsage.None, StopReason.Stop)
            : FakeChatModel.Result(FakeChatModel.Tool(AgentTools.Pass, new { }));

        PlayerSays("one", to: null);
        PlayerSays("two", to: null);
        PlayerSays("three", to: "agent-a");
        RunThoughts();

        Assert.Equal("test compacted", _memories["agent-a"].Summary);
        Assert.Contains("one", _model.Requests.Single(r => r.Tools.Count == 0).Messages[1].Content);
    }

    [Fact]
    public void CompactionFallsBackToTheRawTranscript()
    {
        Start(new AgentRunnerOptions { CompactionThreshold = 1 }, recentCapacity: 1);
        _model.Calls(FakeChatModel.Tool(AgentTools.Pass, new { }))
            .Throws(new ChatModelException(ChatErrorKind.Network, "test offline"));

        PlayerSays("one", to: null);
        PlayerSays("two", to: "agent-a");
        RunThoughts();

        Assert.Equal("<speech from=\"Name-player (player)\">one</speech>", _memories["agent-a"].Summary);
    }

    [Fact]
    public void LateRejectionsAreFedBackOnTheNextStep()
    {
        var rule = new SwitchRule();
        Start(rules: [rule]);
        _model.Calls(FakeChatModel.Tool(AgentTools.Say, new { text = "test early" }))
            .Calls(FakeChatModel.Tool(AgentTools.Pass, new { }));

        PlayerSays("test one", to: "agent-a");
        _runner.Update();
        _context.RunUntil(() => _runner.ActiveThoughts == 0);
        rule.Rejection = new MessageRejection(RejectionCode.TurnLimitReached, "Wait for the player.");
        _seam.Pump();
        rule.Rejection = null;
        PlayerSays("test two", to: "agent-a");
        RunThoughts();

        Assert.DoesNotContain(_seam.Ledger, m => m.Command.Payload is MessagePayload.Say { Text: "test early" });
        var notice = _model.Requests[1].Messages[^1];
        Assert.Equal(ChatRole.User, notice.Role);
        Assert.Equal("[game] error: your earlier say was not heard. TurnLimitReached: Wait for the player. Call pass.", notice.Content);
    }

    [Fact]
    public void ObservationsAreRememberedWithoutStartingAThought()
    {
        Start();
        var source = Guid.NewGuid();

        Send("player", "agent-a", MessagePayload.Observe.Overheard("npc", source, 3));
        Send("player", null, MessagePayload.Observe.Seen("npc", "test event"));
        Send("npc", "player", MessagePayload.Observe.Seen("npc", "test other's event"));
        _seam.Pump();
        RunThoughts();

        Assert.Contains(MessageKind.Observe, _runner.Register(Fixtures.Profile("agent-b")).Accepts);
        Assert.False(_runner.HasPending("agent-a"));
        Assert.Empty(_model.Requests);
        Assert.Equal(2, _memories["agent-a"].Recent.Count(e => e.Message.Command.Payload is MessagePayload.Observe));
    }

    [Fact]
    public void UpdateRequiresASynchronizationContext()
    {
        Start();
        Exception? exception = null;
        var thread = new System.Threading.Thread(() => exception = Record.Exception(_runner.Update));
        thread.Start();
        thread.Join();

        Assert.IsType<InvalidOperationException>(exception);
    }

    [Fact]
    public void A_runner_without_prompts_takes_no_agents()
    {
        using var runner = new AgentRunner(_model, _world, _registry, _gateway, prompts: null);

        Assert.Throws<InvalidOperationException>(() => runner.Register(Fixtures.Profile()));
    }

    private readonly Dictionary<string, AgentMemory> _memories = new();

    private void Start(
        AgentRunnerOptions? options = null, string[]? agents = null, int recentCapacity = 24, IMessageRule[]? rules = null)
    {
        agents ??= ["agent-a"];
        _runner = new AgentRunner(_model, _world, _registry, _gateway, new PromptBuilder(Fixtures.Setting), options);
        _runner.ThoughtCompleted += _reports.Add;
        var participants = new List<IParticipant> { _player, new TestParticipant("npc", MessageKind.Ask) };
        foreach (var id in agents)
        {
            _world.Scenes[id] = Fixtures.Scene(self: id);
            _memories[id] = new AgentMemory(recentCapacity);
            participants.Add(_runner.Register(Fixtures.Profile(id), _memories[id]));
        }

        _seam = new ConversationSeam(Fixtures.ConversationId, participants, rules);
        _registry.Add(_seam);
    }

    private void PlayerSays(string text, string? to)
    {
        Send("player", to, new MessagePayload.Say(text, "en_GB"));
        _seam.Pump();
    }

    private void Send(string sender, string? to, MessagePayload payload) =>
        Assert.Equal(CommandStatus.Queued, _seam.Send(new SendCommand(Guid.NewGuid(), Fixtures.ConversationId, sender, to, payload)).Status);

    private void RunThoughts()
    {
        _runner.Update();
        _context.RunUntil(() => _runner.ActiveThoughts == 0);
        _seam.Pump();
    }

    private SendCommand LastFrom(string sender) => _seam.Ledger.Last(m => m.Command.SenderId == sender).Command;
}
