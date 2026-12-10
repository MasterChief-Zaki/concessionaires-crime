using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Dialogue;
using Concessionaire.Core.Seam;
using Concessionaire.Core.World;
using Xunit;

namespace Concessionaire.Core.Tests.Dialogue;

public class StaticNpcTests
{
    private static readonly Guid _conversationId = new("0b7f3c2e-61f4-4f43-8d0e-3f0c1a9b2d11");
    private static readonly ActorId _player = new("player");
    private static readonly ActorId _other = new("other");
    private static readonly ActorId _npcId = new("static:test");
    private static readonly FlagId _flag = new("f.test");
    private static readonly ClueId _clue = new("c.test");
    private static readonly ClueId _next = new("c.test.next");

    private static StaticNpcDef Definition() => new(_npcId,
    [
        new QuestionDef("q1", null,
        [
            new AnswerRule(new All(new ClueKnown(_clue), new AskerIs(_player)), "a1.full", [new RevealClue(_next)]),
            new AnswerRule(new Asked("q1"), "a1.again", []),
            new AnswerRule("a1.default"),
        ]),
        new QuestionDef("q2", new FlagIs(_flag), [new AnswerRule("a2.default", new SetFlag(new("f.test.done")))]),
    ]);

    [Fact]
    public void MenuShowsQuestionsWhoseShowIfHolds()
    {
        var world = new WorldState();
        var npc = Definition();

        Assert.Equal(["q1"], QuestionMenu.For(npc, _player, world).Select(question => question.Id));
        Assert.False(QuestionMenu.Contains(npc, _player, world, "q2"));
        Assert.False(QuestionMenu.Contains(npc, _player, world, "missing"));

        world.Apply(new SetFlag(_flag));

        Assert.Equal(["q1", "q2"], QuestionMenu.For(npc, _player, world).Select(question => question.Id));
        Assert.True(QuestionMenu.Contains(npc, _player, world, "q2"));
    }

    [Fact]
    public void FirstMatchingRuleWinsAndDefaultIsLast()
    {
        var world = new WorldState();
        var question = Definition().Questions[0];
        var asking = new WorldContext(_player, _npcId);

        Assert.Equal("a1.default", question.Resolve(world, asking).AnswerId);
        world.Apply(new RevealClue(_clue, _player));
        Assert.Equal("a1.full", question.Resolve(world, asking).AnswerId);
        Assert.Equal("a1.default", question.Resolve(world, new WorldContext(_other, _npcId)).AnswerId);

        var broken = new QuestionDef("q", null, [new AnswerRule(new FlagIs(_flag), "a", [])]);
        Assert.Throws<InvalidOperationException>(() => broken.Resolve(world, asking));
    }

    [Fact]
    public void AnswerIsSentThroughTheSeamAndCommitsOnTheNextPump()
    {
        var world = new WorldState();
        world.Apply(new RevealClue(_clue, _player));
        var (seam, npc, player) = Setup(world);
        var events = new List<WorldEvent>();
        world.Changed += events.Add;
        var ask = AskCommand("q1");

        seam.Send(ask);
        Assert.Empty(seam.Pump());

        Assert.Single(seam.Ledger);
        var answerId = StaticNpc.AnswerCommandIdFor(ask.CommandId);
        Assert.Equal(CommandStatus.Queued, seam.GetResult(answerId)!.Status);
        Assert.True(world.IsClueKnownBy(_next, _player));
        Assert.Equal(new AskRecord(_player, _npcId, "q1", 0), Assert.Single(world.AskLog));
        Assert.Equal(
            new WorldEvent[]
            {
                new WorldEvent.ClueRevealed(_next, _player),
                new WorldEvent.AskLogged(new AskRecord(_player, _npcId, "q1", 0)),
            },
            events);

        Assert.Empty(seam.Pump());

        var answer = seam.Ledger[1];
        Assert.Equal(2, answer.SequenceNumber);
        Assert.Equal(answerId, answer.Command.CommandId);
        Assert.Equal(npc.Id, answer.Command.SenderId);
        Assert.Equal("player", answer.Command.To);
        Assert.Equal(new MessagePayload.Answer("q1", "a1.full"), answer.Command.Payload);
        Assert.Equal(seam.Ledger, player.Received);
    }

    [Fact]
    public void AnswersAreResolvedBeforeTheAskIsLogged()
    {
        var world = new WorldState();
        var (seam, _, _) = Setup(world);

        seam.Send(AskCommand("q1"));
        seam.Pump();
        seam.Send(AskCommand("q1"));
        seam.Pump();
        seam.Pump();

        Assert.Equal(
            ["a1.default", "a1.again"],
            seam.Ledger.Select(message => message.Command.Payload).OfType<MessagePayload.Answer>()
                .Select(answer => answer.AnswerId));
    }

    [Fact]
    public void SameStateGivesTheSameAnswer()
    {
        static IReadOnlyList<ConversationMessage> Run()
        {
            var world = new WorldState();
            world.Apply(new SetFlag(_flag));
            var (seam, _, _) = Setup(world);
            foreach (var question in new[] { "q1", "q2", "q1" })
            {
                var commandId = new Guid($"00000000-0000-0000-0000-{seam.Ledger.Count + 1:D12}");
                seam.Send(AskCommand(question) with { CommandId = commandId });
                seam.Pump();
                seam.Pump();
            }

            return seam.Ledger;
        }

        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void OnlyAsksAreAcceptedAndOthersAreIgnored()
    {
        var world = new WorldState();
        var (seam, npc, _) = Setup(world);

        Assert.Equal(new HashSet<MessageKind> { MessageKind.Ask }, npc.Accepts);
        var say = new SendCommand(Guid.NewGuid(), _conversationId, "player", npc.Id, new MessagePayload.Say("Hi", "en_GB"));
        Assert.Equal(RejectionCode.KindNotAccepted, seam.Send(say).Rejection!.Code);

        seam.Send(say with { CommandId = Guid.NewGuid(), To = null });
        seam.Send(AskCommand("q1") with { To = "player" });
        seam.Pump();
        seam.Pump();

        Assert.Equal(2, seam.Ledger.Count);
        Assert.Empty(world.AskLog);
    }

    [Fact]
    public void UnknownQuestionsAndUnattachedSeamsSurfaceAsDeliveryFailures()
    {
        var world = new WorldState();
        var (seam, _, _) = Setup(world);
        seam.Send(AskCommand("missing"));
        Assert.IsType<InvalidOperationException>(Assert.Single(seam.Pump()).Exception);

        var unattached = new StaticNpc(Definition(), world);
        var other = new ConversationSeam(_conversationId, [new Recorder("player"), unattached]);
        other.Send(AskCommand("q1"));
        Assert.IsType<InvalidOperationException>(Assert.Single(other.Pump()).Exception);
        Assert.Empty(world.AskLog);
    }

    [Fact]
    public void AnswerCommandIdsAreStableAndDistinct()
    {
        var ask = Guid.NewGuid();
        Assert.Equal(StaticNpc.AnswerCommandIdFor(ask), StaticNpc.AnswerCommandIdFor(ask));
        Assert.NotEqual(ask, StaticNpc.AnswerCommandIdFor(ask));
        Assert.NotEqual(Guid.Empty, StaticNpc.AnswerCommandIdFor(Guid.Empty));
    }

    private static (ConversationSeam Seam, StaticNpc Npc, Recorder Player) Setup(WorldState world)
    {
        var npc = new StaticNpc(Definition(), world);
        var player = new Recorder("player");
        var seam = new ConversationSeam(_conversationId, [player, npc]);
        npc.Attach(seam);
        return (seam, npc, player);
    }

    private static SendCommand AskCommand(string questionId) =>
        new(Guid.NewGuid(), _conversationId, "player", _npcId.Value, new MessagePayload.Ask(questionId));

    private sealed class Recorder(string id) : IParticipant
    {
        public string Id { get; } = id;
        public IReadOnlySet<MessageKind> Accepts { get; } = new HashSet<MessageKind>(Enum.GetValues<MessageKind>());
        public List<ConversationMessage> Received { get; } = new();

        public void Receive(ConversationMessage message) => Received.Add(message);
    }
}
