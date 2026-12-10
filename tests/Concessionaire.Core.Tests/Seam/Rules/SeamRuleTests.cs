using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Dialogue;
using Concessionaire.Core.Seam;
using Concessionaire.Core.Seam.Rules;
using Concessionaire.Core.World;
using Xunit;

namespace Concessionaire.Core.Tests.Seam.Rules;

public class SeamRuleTests
{
    private static readonly Guid ConversationId = new("3c9a1d4e-7b2f-4e8a-9c1d-5f6e7a8b9c0d");
    private static readonly ActorId Player = new("player");
    private static readonly ActorId Npc = new("static:test");
    private static readonly LocationId Here = new("l.test.a");
    private static readonly LocationId There = new("l.test.b");
    private static readonly FlagId Flag = new("f.test");

    [Fact]
    public void SameLocationRuleRejectsSendersElsewhere()
    {
        var world = new WorldState();
        world.Apply(new MoveActor(Player, Here));
        var rule = new SameLocationRule(world, Here, ["narrator"]);

        Assert.Null(rule.Validate(Command("player")));
        Assert.Null(rule.Validate(Command("narrator")));
        Assert.Equal(RejectionCode.NotSameLocation, rule.Validate(Command("absent"))!.Code);

        world.Apply(new MoveActor(Player, There));
        Assert.Equal(RejectionCode.NotSameLocation, rule.Validate(Command("player"))!.Code);
    }

    [Fact]
    public void SameLocationIsRevalidatedAtCommit()
    {
        var world = new WorldState();
        world.Apply(new MoveActor(Player, Here));
        var seam = new ConversationSeam(
            ConversationId, [new Member("player"), new Member("other")], [new SameLocationRule(world, Here)]);
        var command = Command("player");
        Assert.Equal(CommandStatus.Queued, seam.Send(command).Status);

        world.Apply(new MoveActor(Player, There));
        seam.Pump();

        Assert.Equal(RejectionCode.NotSameLocation, seam.GetResult(command.CommandId)!.Rejection!.Code);
        Assert.Empty(seam.Ledger);
    }

    [Fact]
    public void QuestionOnMenuRuleChecksTheAskersCurrentMenu()
    {
        var world = new WorldState();
        var definition = new StaticNpcDef(Npc,
        [
            new QuestionDef("q1", null, [new AnswerRule("a1")]),
            new QuestionDef("q2", new FlagIs(Flag), [new AnswerRule("a2")]),
            new QuestionDef("q3", new AskerIs(new ActorId("other")), [new AnswerRule("a3")]),
        ]);
        var rule = new QuestionOnMenuRule(world, [definition]);

        Assert.Null(rule.Validate(Ask("q1")));
        Assert.Null(rule.Validate(Command("player")));
        Assert.Equal(RejectionCode.QuestionNotAvailable, rule.Validate(Ask("q2"))!.Code);
        Assert.Equal(RejectionCode.QuestionNotAvailable, rule.Validate(Ask("q3"))!.Code);
        Assert.Equal(RejectionCode.QuestionNotAvailable, rule.Validate(Ask("missing"))!.Code);
        Assert.Equal(RejectionCode.QuestionNotAvailable, rule.Validate(Ask("q1") with { To = null })!.Code);
        Assert.Equal(RejectionCode.QuestionNotAvailable, rule.Validate(Ask("q1") with { To = "unknown" })!.Code);
        Assert.Null(rule.Validate(Ask("q3") with { SenderId = "other" }));

        world.Apply(new SetFlag(Flag));
        Assert.Null(rule.Validate(Ask("q2")));
    }

    [Fact]
    public void StaticNpcAnswersThroughTheMenuRule()
    {
        var world = new WorldState();
        var definition = new StaticNpcDef(Npc,
        [
            new QuestionDef("q1", null, [new AnswerRule("a1", new SetFlag(Flag))]),
            new QuestionDef("q2", new FlagIs(Flag), [new AnswerRule("a2")]),
        ]);
        var npc = new StaticNpc(definition, world);
        var floor = new FloorState("player");
        var seam = new ConversationSeam(
            ConversationId, [new Member("player"), npc], [new QuestionOnMenuRule(world, [definition]), new FloorRule(floor)]);
        npc.Attach(seam);

        Assert.Equal(RejectionCode.QuestionNotAvailable, seam.Send(Ask("q2")).Rejection!.Code);
        seam.Send(Ask("q1"));
        Assert.Empty(seam.Pump());
        Assert.Empty(seam.Pump());
        seam.Send(Ask("q2"));
        Assert.Empty(seam.Pump());
        Assert.Empty(seam.Pump());

        Assert.Equal(
            ["q1", "a1", "q2", "a2"],
            seam.Ledger.Select(message => message.Command.Payload switch
            {
                MessagePayload.Ask ask => ask.QuestionId,
                MessagePayload.Answer answer => answer.AnswerId,
                _ => "?",
            }));
    }

    [Fact]
    public void AddressedPartySpeaksFirstThenOthersMaySpeakOrPass()
    {
        var floor = new FloorState("player");

        Assert.Null(floor.Check(Command("a")));
        floor.Record(Message(Command("player", "b")));
        Assert.Equal("b", floor.AddressedParty);
        Assert.Equal(RejectionCode.NotYourTurn, floor.Check(Command("a"))!.Code);
        Assert.Equal(RejectionCode.NotYourTurn, floor.Check(Pass("a"))!.Code);
        Assert.Null(floor.Check(Command("b")));
        Assert.Null(floor.Check(Command("player")));
        Assert.Null(floor.Check(Observe("narrator")));

        floor.Record(Message(Command("b", "player")));
        Assert.Null(floor.AddressedParty);
        Assert.Null(floor.Check(Command("a")));
        Assert.Null(floor.Check(Pass("c")));

        floor.Record(Message(Command("a", "c")));
        Assert.Equal("c", floor.AddressedParty);
        Assert.Equal(RejectionCode.NotYourTurn, floor.Check(Command("b"))!.Code);
        floor.Record(Message(Pass("c")));
        Assert.Null(floor.AddressedParty);
        Assert.Equal(2, floor.AgentTurns);
    }

    [Fact]
    public void AgentTurnsAreCappedPerPlayerTurn()
    {
        var floor = new FloorState("player", maxAgentTurns: 2);
        floor.Record(Message(Command("player", null)));
        floor.Record(Message(Command("a", null)));
        floor.Record(Message(Pass("b")));
        floor.Record(Message(Observe("narrator")));
        floor.Record(Message(Command("b", null)));

        Assert.Equal(2, floor.AgentTurns);
        Assert.Equal(RejectionCode.TurnLimitReached, floor.Check(Command("a"))!.Code);
        Assert.Null(floor.Check(Pass("a")));
        Assert.Null(floor.Check(Command("player")));

        floor.Record(Message(Command("player", null)));
        Assert.Equal(0, floor.AgentTurns);
        Assert.Null(floor.Check(Command("a")));
        Assert.Equal(6, new FloorState("player").MaxAgentTurns);
    }

    [Fact]
    public void RestartOpensAFreshExchangeWithoutAPlayerMessage()
    {
        var floor = new FloorState("player", maxAgentTurns: 1);
        floor.Record(Message(Command("a", "b")));
        Assert.Equal(RejectionCode.NotYourTurn, floor.Check(Command("c"))!.Code);
        floor.Record(Message(Command("b")));
        Assert.Equal(RejectionCode.TurnLimitReached, floor.Check(Command("c"))!.Code);

        floor.Restart();

        Assert.Null(floor.AddressedParty);
        Assert.Equal(0, floor.AgentTurns);
        Assert.Null(floor.Check(Command("c")));
    }

    [Fact]
    public void FloorRuleTracksCommitsAndRevalidatesQueuedSends()
    {
        var floor = new FloorState("player", maxAgentTurns: 1);
        var seam = new ConversationSeam(
            ConversationId, [new Member("player"), new Member("a"), new Member("b")], [new FloorRule(floor)]);

        seam.Send(Command("player", "a"));
        var early = Command("b");
        Assert.Equal(CommandStatus.Queued, seam.Send(early).Status);
        seam.Pump();
        Assert.Equal(RejectionCode.NotYourTurn, seam.GetResult(early.CommandId)!.Rejection!.Code);
        Assert.Single(seam.Ledger);

        var late = Command("b");
        Assert.Equal(RejectionCode.NotYourTurn, seam.Send(late).Rejection!.Code);
        var reply = Command("a", "player");
        var second = Command("b");
        seam.Send(reply);
        seam.Pump();
        Assert.Equal(RejectionCode.TurnLimitReached, seam.Send(second).Rejection!.Code);

        seam.Send(Command("player"));
        seam.Pump();
        var first = Command("a");
        var third = Command("b");
        Assert.Equal(CommandStatus.Queued, seam.Send(first).Status);
        Assert.Equal(CommandStatus.Queued, seam.Send(third).Status);
        seam.Pump();

        Assert.Equal(CommandStatus.Committed, seam.GetResult(reply.CommandId)!.Status);
        Assert.Equal(CommandStatus.Committed, seam.GetResult(first.CommandId)!.Status);
        Assert.Equal(RejectionCode.TurnLimitReached, seam.GetResult(third.CommandId)!.Rejection!.Code);
        Assert.Equal(4, seam.Ledger.Count);
    }

    [Fact]
    public void SameFloorHistoryGivesTheSameDecisions()
    {
        static List<RejectionCode?> Run()
        {
            var floor = new FloorState("player", 3);
            var decisions = new List<RejectionCode?>();
            string[] senders = ["a", "player", "b", "a", "c", "b", "a", "player", "c"];
            foreach (var sender in senders)
            {
                var command = Command(sender, sender == "player" ? "c" : null);
                var rejection = floor.Check(command);
                decisions.Add(rejection?.Code);
                if (rejection is null)
                {
                    floor.Record(Message(command));
                }
            }

            return decisions;
        }

        var first = Run();
        Assert.Equal(first, Run());
        Assert.Contains(RejectionCode.NotYourTurn, first.OfType<RejectionCode>());
    }

    private static SendCommand Command(string sender, string? to = null) =>
        new(Guid.NewGuid(), ConversationId, sender, to, new MessagePayload.Say("[test]", "en_GB"));

    private static SendCommand Pass(string sender) => Command(sender) with { Payload = new MessagePayload.Pass() };

    private static SendCommand Observe(string sender) =>
        Command(sender) with { Payload = MessagePayload.Observe.Seen("a", "[test event]") };

    private static SendCommand Ask(string questionId) =>
        Command("player", Npc.Value) with { Payload = new MessagePayload.Ask(questionId) };

    private static ConversationMessage Message(SendCommand command) => new(1, command);

    private sealed class Member(string id) : IParticipant
    {
        public string Id { get; } = id;
        public IReadOnlySet<MessageKind> Accepts { get; } = new HashSet<MessageKind>(Enum.GetValues<MessageKind>());

        public void Receive(ConversationMessage message)
        {
        }
    }
}
