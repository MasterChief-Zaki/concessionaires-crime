using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Seam;
using Xunit;

namespace Concessionaire.Core.Tests.Agents;

public class OfflineModelTests
{
    private static readonly IReadOnlyList<ChatMessage> Prompt = [ChatMessage.System("test"), ChatMessage.User("test")];

    [Fact]
    public async Task ScriptedModelDeliversTheFirstRequiredBeat()
    {
        var turn = Turn(addressedBy: "player", beats: [new StoryBeat("beat.0", "t", false), new StoryBeat("beat.1", "t", true)]);

        var call = await Single(turn);

        Assert.Equal(AgentTools.SayBeat, call.Name);
        Assert.Equal("""{"beat_id":"beat.1","to":"player"}""", call.ArgumentsJson);
    }

    [Fact]
    public async Task ScriptedModelAnswersAddressWithPlaceholderChatter()
    {
        var call = await Single(Turn(addressedBy: "player"));

        Assert.Equal(AgentTools.Say, call.Name);
        Assert.Equal("""{"text":"[PLACEHOLDER scripted chatter agent-a #3]","to":"player"}""", call.ArgumentsJson);
    }

    [Fact]
    public async Task ScriptedModelPassesOtherwise()
    {
        Assert.Equal(AgentTools.Pass, (await Single(Turn(addressedBy: null))).Name);
        Assert.Equal(AgentTools.Pass, (await Single(Turn(addressedBy: "player") with { ConversationId = null })).Name);

        var afterError = new ChatRequest([.. Prompt, ChatMessage.ToolResult("c", "error: test")], AgentTools.All, Turn(addressedBy: "player"));
        Assert.Equal(AgentTools.Pass, (await new ScriptedChatModel().CompleteAsync(afterError, CancellationToken.None)).ToolCalls[0].Name);
    }

    [Fact]
    public async Task ScriptedModelReturnsEmptyTextWithoutATurn()
    {
        var result = await new ScriptedChatModel().CompleteAsync(new ChatRequest(Prompt, []), CancellationToken.None);

        Assert.Empty(result.ToolCalls);
        Assert.Equal(string.Empty, result.Message.Content);
    }

    [Fact]
    public async Task FallbackModelSwitchesAfterRepeatedFailures()
    {
        var primary = new FakeChatModel();
        primary.Throws(new ChatModelException(ChatErrorKind.Network, "down"))
            .Throws(new ChatModelException(ChatErrorKind.Network, "down"));
        var reported = new List<bool>();
        var model = new FallbackChatModel(primary, new ScriptedChatModel(), failureThreshold: 2, failed: (_, gaveUp) => reported.Add(gaveUp));
        var request = new ChatRequest(Prompt, AgentTools.All, Turn(addressedBy: null));

        Assert.Equal(AgentTools.Pass, (await model.CompleteAsync(request, CancellationToken.None)).ToolCalls[0].Name);
        Assert.False(model.IsDegraded);
        await model.CompleteAsync(request, CancellationToken.None);
        Assert.True(model.IsDegraded);
        await model.CompleteAsync(request, CancellationToken.None);

        Assert.Equal(2, primary.Requests.Count);
        Assert.Equal([false, true], reported);
    }

    [Fact]
    public async Task FallbackModelDoesNotSwallowCancellation()
    {
        var primary = new FakeChatModel();
        primary.Throws(new OperationCanceledException());
        var model = new FallbackChatModel(primary, new ScriptedChatModel());

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            model.CompleteAsync(new ChatRequest(Prompt, AgentTools.All), CancellationToken.None));
    }

    [Fact]
    public void ScriptedAgentsDeliverEveryRequiredBeatWithoutANetwork()
    {
        using var context = new ManualSynchronizationContext();
        var world = new FakeWorld();
        var gateway = new BeatTrackingGateway(world);
        var registry = new SeamRegistry();
        using var runner = new AgentRunner(new ScriptedChatModel(), world, registry, gateway, new PromptBuilder(Fixtures.Setting));
        var participants = new List<IParticipant> { new TestParticipant("player"), new TestParticipant("npc", MessageKind.Ask) };
        foreach (var (agent, beat) in new[] { ("agent-a", "beat.a"), ("agent-b", "beat.b") })
        {
            world.Scenes[agent] = Fixtures.Scene(self: agent, locale: "ar_EG", beats: [new StoryBeat(beat, "t", true)]);
            world.BeatTexts[(beat, "ar_EG")] = $"test {beat} ar";
            participants.Add(runner.Register(Fixtures.Profile(agent)));
        }

        var seam = new ConversationSeam(Fixtures.ConversationId, participants);
        registry.Add(seam);

        runner.Cue("agent-a");
        runner.Cue("agent-b");
        Drain(runner, context, seam);
        seam.Send(new SendCommand(Guid.NewGuid(), Fixtures.ConversationId, "player", "agent-a", new MessagePayload.Say("test", "ar_EG")));
        seam.Pump();
        Drain(runner, context, seam);

        Assert.Equal(["beat agent-a beat.a", "beat agent-b beat.b"], gateway.Calls);
        var lines = seam.Ledger.Select(m => (m.Command.SenderId, m.Command.Payload)).ToList();
        Assert.Contains(("agent-a", (MessagePayload)new MessagePayload.Say("test beat.a ar", "ar_EG")), lines);
        Assert.Contains(("agent-b", (MessagePayload)new MessagePayload.Say("test beat.b ar", "ar_EG")), lines);
        var reply = seam.Ledger[^1].Command;
        Assert.Equal("agent-a", reply.SenderId);
        Assert.StartsWith("[PLACEHOLDER scripted chatter agent-a", ((MessagePayload.Say)reply.Payload).Text);
    }

    private static void Drain(AgentRunner runner, ManualSynchronizationContext context, ConversationSeam seam)
    {
        for (var i = 0; i < 10; i++)
        {
            runner.Update();
            context.RunUntil(() => runner.ActiveThoughts == 0);
            seam.Pump();
        }
    }

    private static AgentTurnContext Turn(string? addressedBy, IReadOnlyList<StoryBeat>? beats = null) =>
        new("agent-a", "fr", Fixtures.ConversationId, addressedBy, beats ?? [], 3);

    private static async Task<ToolCall> Single(AgentTurnContext turn)
    {
        var result = await new ScriptedChatModel().CompleteAsync(new ChatRequest(Prompt, AgentTools.All, turn), CancellationToken.None);
        Assert.Equal(StopReason.ToolCalls, result.StopReason);
        return Assert.Single(result.ToolCalls);
    }

    private sealed class BeatTrackingGateway(FakeWorld world) : IActionGateway
    {
        public List<string> Calls { get; } = new();

        public ActionResult MoveTo(string agentId, string locationId) => ActionResult.Fail("test");

        public ActionResult Reveal(string agentId, string factId) => ActionResult.Fail("test");

        public void BeatDelivered(string agentId, string beatId, Guid commandId)
        {
            Calls.Add($"beat {agentId} {beatId}");
            var scene = world.Scenes[agentId];
            world.Scenes[agentId] = scene with { Beats = scene.Beats.Where(b => b.BeatId != beatId).ToArray() };
        }
    }
}
