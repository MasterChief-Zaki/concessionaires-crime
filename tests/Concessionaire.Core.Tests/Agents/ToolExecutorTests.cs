using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Seam;
using Xunit;

namespace Concessionaire.Core.Tests.Agents;

public class ToolExecutorTests
{
    private readonly FakeWorld _world = new();
    private readonly FakeGateway _gateway = new();
    private readonly AgentMemory _memory = new();
    private readonly ConversationSeam _seam;
    private readonly ToolExecutor _executor;

    public ToolExecutorTests()
    {
        _world.Scenes["agent-a"] = Fixtures.Scene();
        _seam = new ConversationSeam(
            Fixtures.ConversationId,
            [
                new TestParticipant("agent-a", MessageKind.Say, MessageKind.Answer, MessageKind.Pass),
                new TestParticipant("player"),
                new TestParticipant("npc", MessageKind.Ask),
            ]);
        var registry = new SeamRegistry();
        registry.Add(_seam);
        _executor = new ToolExecutor(Fixtures.Profile(), _memory, _world, registry, _gateway);
    }

    [Fact]
    public void SayMapsToALocalisedSeamCommand()
    {
        _world.Scenes["agent-a"] = Fixtures.Scene(locale: "fr");

        var outcome = Run(AgentTools.Say, new { text = " Bonjour. ", to = "player" });

        Assert.True(outcome.Succeeded);
        Assert.True(outcome.EndsThought);
        _seam.Pump();
        var command = Assert.Single(_seam.Ledger).Command;
        Assert.Equal(outcome.CommandId, command.CommandId);
        Assert.Equal("agent-a", command.SenderId);
        Assert.Equal("player", command.To);
        Assert.Equal(new MessagePayload.Say("Bonjour.", "fr"), command.Payload);
    }

    [Fact]
    public void SayToAScriptedNpcIsRejectedWithItsMenu()
    {
        var outcome = Run(AgentTools.Say, new { text = "Hello", to = "npc" });

        Assert.False(outcome.Succeeded);
        Assert.Contains("use ask", outcome.Content);
        Assert.Contains("q.one (\"Test question one?\")", outcome.Content);
        Assert.Empty(_seam.Ledger);
    }

    [Fact]
    public void SayOutsideAConversationIsRejected()
    {
        _world.Scenes["agent-a"] = Fixtures.Scene(inConversation: false);

        var outcome = Run(AgentTools.Say, new { text = "Hello" });

        Assert.False(outcome.Succeeded);
        Assert.Contains("not in a conversation", outcome.Content);
    }

    [Fact]
    public void AskMapsToAnAddressedQuestion()
    {
        var outcome = Run(AgentTools.Ask, new { npc = "npc", question_id = "q.one" });

        Assert.True(outcome.Succeeded);
        _seam.Pump();
        var command = Assert.Single(_seam.Ledger).Command;
        Assert.Equal("npc", command.To);
        Assert.Equal(new MessagePayload.Ask("q.one"), command.Payload);
    }

    [Fact]
    public void AskOffTheMenuReturnsTheValidMenu()
    {
        var outcome = Run(AgentTools.Ask, new { npc = "npc", question_id = "q.made_up" });

        Assert.False(outcome.Succeeded);
        Assert.Contains("Valid questions for npc: q.one", outcome.Content);
    }

    [Fact]
    public void AskingANonScriptedActorListsScriptedOnes()
    {
        var outcome = Run(AgentTools.Ask, new { npc = "player", question_id = "q.one" });

        Assert.False(outcome.Succeeded);
        Assert.Contains("Ask one of: npc", outcome.Content);
    }

    [Fact]
    public void SeamRejectionsBecomeToolErrors()
    {
        var seam = new ConversationSeam(
            Fixtures.ConversationId,
            [new TestParticipant("agent-a"), new TestParticipant("player")],
            [new RejectAll(RejectionCode.NotYourTurn)]);
        var registry = new SeamRegistry();
        registry.Add(seam);
        var executor = new ToolExecutor(Fixtures.Profile(), _memory, _world, registry, _gateway);

        var outcome = executor.Execute(FakeChatModel.Tool(AgentTools.Say, new { text = "Hi" }));

        Assert.False(outcome.Succeeded);
        Assert.False(outcome.EndsThought);
        Assert.StartsWith("error: NotYourTurn", outcome.Content);
        Assert.Contains("call pass", outcome.Content);
    }

    [Fact]
    public void RejectionsAtPumpTimeAreReportedOnce()
    {
        var rule = new SwitchRule();
        var seam = new ConversationSeam(
            Fixtures.ConversationId,
            [new TestParticipant("agent-a"), new TestParticipant("player")],
            [rule]);
        var registry = new SeamRegistry();
        registry.Add(seam);
        var executor = new ToolExecutor(Fixtures.Profile(), _memory, _world, registry, _gateway);

        Assert.True(executor.Execute(FakeChatModel.Tool(AgentTools.Say, new { text = "first" })).Succeeded);
        Assert.Empty(executor.TakeLateRejections());
        seam.Pump();
        Assert.True(executor.Execute(FakeChatModel.Tool(AgentTools.Say, new { text = "second" })).Succeeded);
        rule.Rejection = new MessageRejection(RejectionCode.NotYourTurn, "Wait.");
        seam.Pump();

        var error = Assert.Single(executor.TakeLateRejections());
        Assert.Equal("error: your earlier say was not heard. NotYourTurn: Wait. Wait for your turn: call pass.", error);
        Assert.Empty(executor.TakeLateRejections());
        Assert.Equal(["first"], seam.Ledger.Select(m => ((MessagePayload.Say)m.Command.Payload).Text));
    }

    [Fact]
    public void SayBeatSpeaksTheLocalisedLineAndNotifiesTheGame()
    {
        _world.Scenes["agent-a"] = Fixtures.Scene(locale: "ar_EG", beats: [new StoryBeat("beat.1", "test beat text", true)]);
        _world.BeatTexts[("beat.1", "ar_EG")] = "test beat ar";

        var outcome = Run(AgentTools.SayBeat, new { beat_id = "beat.1" });

        Assert.True(outcome.Succeeded);
        _seam.Pump();
        Assert.Equal(new MessagePayload.Say("test beat ar", "ar_EG"), Assert.Single(_seam.Ledger).Command.Payload);
        Assert.Equal(["beat agent-a beat.1"], _gateway.Calls);
    }

    [Fact]
    public void UnknownBeatsListTheAllowedOnes()
    {
        _world.Scenes["agent-a"] = Fixtures.Scene(beats: [new StoryBeat("beat.1", "test beat text", true)]);

        var outcome = Run(AgentTools.SayBeat, new { beat_id = "beat.9" });

        Assert.False(outcome.Succeeded);
        Assert.Contains("Available beats: beat.1", outcome.Content);
        Assert.Empty(_gateway.Calls);
    }

    [Fact]
    public void LeakGuardRejectsLockedSecretPhrases()
    {
        var outcome = Run(AgentTools.Say, new { text = "Well... PHRASE, one! That is all." });

        Assert.False(outcome.Succeeded);
        Assert.Contains("secret 's1'", outcome.Content);
        Assert.Empty(_seam.Ledger);
    }

    [Fact]
    public void LeakGuardAllowsUnlockedSecrets()
    {
        _world.Scenes["agent-a"] = Fixtures.Scene(unlocked: new HashSet<string> { "s1" });

        Assert.True(Run(AgentTools.Say, new { text = "phrase one" }).Succeeded);
    }

    [Fact]
    public void RevealRequiresAKnownUnlockedFact()
    {
        Assert.Contains("do not know", Run(AgentTools.Reveal, new { fact_id = "fact.other" }).Content);
        Assert.Contains("locked", Run(AgentTools.Reveal, new { fact_id = "fact.locked" }).Content);
        Assert.Empty(_gateway.Calls);

        var open = Run(AgentTools.Reveal, new { fact_id = "fact.open" });
        Assert.True(open.Succeeded);
        Assert.False(open.EndsThought);

        _world.Scenes["agent-a"] = Fixtures.Scene(unlocked: new HashSet<string> { "s2" });
        Assert.True(Run(AgentTools.Reveal, new { fact_id = "fact.locked" }).Succeeded);
        Assert.Equal(["reveal agent-a fact.open", "reveal agent-a fact.locked"], _gateway.Calls);
    }

    [Fact]
    public void GatewayRefusalsAreReported()
    {
        _gateway.NextResult = ActionResult.Fail("door locked");

        var outcome = Run(AgentTools.MoveTo, new { location = "loc.garden" });

        Assert.False(outcome.Succeeded);
        Assert.Equal("error: door locked", outcome.Content);
    }

    [Fact]
    public void MoveToUnknownPlaceListsExits()
    {
        var outcome = Run(AgentTools.MoveTo, new { location = "loc.roof" });

        Assert.Contains("Exits: loc.garden", outcome.Content);
        Assert.Empty(_gateway.Calls);
        Assert.True(Run(AgentTools.MoveTo, new { location = "loc.garden" }).EndsThought);
    }

    [Fact]
    public void MemoryToolsUpdateMemoryWithoutEndingTheThought()
    {
        var belief = Run(AgentTools.NoteBelief, new { key = "k", text = "test belief", confidence = 3 });
        var attitude = Run(AgentTools.AdjustAttitude, new { actor = "player", trust_delta = 5, fear_delta = -2 });

        Assert.False(belief.EndsThought);
        Assert.False(attitude.EndsThought);
        Assert.Equal(1, _memory.Beliefs["k"].Confidence);
        Assert.Equal(new Attitude(1, 0), _memory.AttitudeTowards("player"));
        Assert.Contains("trust 1.00, fear 0.00", attitude.Content);
    }

    [Fact]
    public void AnAttitudeTowardsSomeoneNamedAsThePromptNamesThemIsKeptUnderTheirId()
    {
        Run(AgentTools.AdjustAttitude, new { actor = "player", trust_delta = 0.5, fear_delta = 0 });
        Run(AgentTools.AdjustAttitude, new { actor = "Name-player (player)", trust_delta = 0.25, fear_delta = 0 });

        Assert.Equal(new Attitude(0.75, 0), Assert.Single(_memory.Attitudes).Value);
        Assert.Contains("another actor id", Run(AgentTools.AdjustAttitude, new { actor = "Test agent-a (agent-a)", trust_delta = 1, fear_delta = 0 }).Content);
        Assert.Contains("another actor id", Run(AgentTools.AdjustAttitude, new { actor = "Nobody ()", trust_delta = 1, fear_delta = 0 }).Content);
        Assert.Single(_memory.Attitudes);
    }

    [Fact]
    public void PassOutsideAConversationEndsTheThoughtQuietly()
    {
        _world.Scenes["agent-a"] = Fixtures.Scene(inConversation: false);

        var outcome = Run(AgentTools.Pass, new { });

        Assert.True(outcome.EndsThought);
        Assert.Null(outcome.CommandId);
    }

    [Fact]
    public void AToolThatWasNotOfferedIsUnknown()
    {
        var registry = new SeamRegistry();
        registry.Add(_seam);
        var executor = new ToolExecutor(Fixtures.Profile(), _memory, _world, registry, _gateway, tools: AgentTools.Remark);

        var refused = executor.Execute(FakeChatModel.Tool(AgentTools.NoteBelief, new { key = "k", text = "t", confidence = 0.5 }));

        Assert.False(refused.Succeeded);
        Assert.Contains("unknown tool 'note_belief'. Use one of: say, pass.", refused.Content);
        Assert.True(executor.Execute(FakeChatModel.Tool(AgentTools.Say, new { text = "Hi" })).Succeeded);
    }

    [Theory]
    [InlineData("shout", "{}", "unknown tool")]
    [InlineData("say", "not json", "JSON object")]
    [InlineData("say", "[1]", "JSON object")]
    [InlineData("say", "{}", "non-empty text")]
    [InlineData("note_belief", "{\"key\":\"k\"}", "needs key")]
    public void MalformedCallsAreToolErrors(string name, string arguments, string expected)
    {
        var outcome = _executor.Execute(new ToolCall("c", name, arguments));

        Assert.False(outcome.Succeeded);
        Assert.Contains(expected, outcome.Content);
    }

    private ToolOutcome Run(string name, object args) => _executor.Execute(FakeChatModel.Tool(name, args));

    private sealed class RejectAll(RejectionCode code) : IMessageRule
    {
        public MessageRejection? Validate(SendCommand command) => new(code, "Rejected by test rule.");
    }
}
