using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Seam;
using Xunit;

namespace Concessionaire.Core.Tests;

public class ConversationSeamTests
{
    private static Guid ConversationId => new("5ee8b521-ac8a-4a5e-90c6-dc0fed805014");

    [Fact]
    public void SendQueuesWithoutCommittingOrDelivering()
    {
        var player = new Participant("player");
        var npc = new Participant("npc");
        var seam = new ConversationSeam(ConversationId, [player, npc]);
        var command = Speech();

        Assert.Equal(CommandStatus.Queued, seam.Send(command).Status);
        Assert.Empty(seam.Ledger);
        Assert.Empty(player.Received);
        Assert.Empty(npc.Received);

        Assert.Empty(seam.Pump());

        var message = Assert.Single(seam.Ledger);
        Assert.Equal(1, message.SequenceNumber);
        Assert.Equal(command, message.Command);
        Assert.Same(message, Assert.Single(player.Received));
        Assert.Same(message, Assert.Single(npc.Received));
        Assert.Equal(CommandStatus.Committed, seam.GetResult(command.CommandId)!.Status);
        Assert.Same(message, seam.GetResult(command.CommandId)!.Message);
        Assert.Null(seam.GetResult(Guid.NewGuid()));
    }

    [Fact]
    public void PumpCommitsEveryPayloadInFifoOrder()
    {
        var player = new Participant("player");
        var npc = new Participant("npc");
        var seam = new ConversationSeam(ConversationId, [player, npc]);
        MessagePayload[] payloads =
        [
            new MessagePayload.Say("Hello", "ar_EG"),
            new MessagePayload.Ask("q.test.question"),
            new MessagePayload.Answer("q.test.question", "a.test.answer"),
            new MessagePayload.Pass(),
            MessagePayload.Observe.Seen("npc", "[test event a]"),
        ];
        var commands = payloads.Select(payload => Speech() with { Payload = payload }).ToArray();
        foreach (var command in commands)
        {
            seam.Send(command);
        }

        Assert.Empty(seam.Pump());

        Assert.Equal(commands, seam.Ledger.Select(message => message.Command));
        Assert.Equal(new long[] { 1, 2, 3, 4, 5 }, seam.Ledger.Select(message => message.SequenceNumber));
        Assert.Equal(seam.Ledger, player.Received);
        Assert.Equal(seam.Ledger, npc.Received);
    }

    [Fact]
    public void DuplicateCommandsReturnTheExistingOutcomeWithoutRedelivery()
    {
        var player = new Participant("player");
        var seam = new ConversationSeam(ConversationId, [player]);
        var command = Speech() with { To = null };

        var queued = seam.Send(command);
        Assert.Same(queued, seam.Send(command with { }));
        seam.Pump();
        var committed = seam.GetResult(command.CommandId);

        Assert.Same(committed, seam.Send(command with { }));
        seam.Pump();
        Assert.Single(seam.Ledger);
        Assert.Single(player.Received);
    }

    [Fact]
    public void ConflictingCommandIdDoesNotReplaceTheOriginal()
    {
        var seam = new ConversationSeam(ConversationId, [new Participant("player"), new Participant("npc")]);
        var command = Speech();
        var original = seam.Send(command);
        var changed = command with { Payload = new MessagePayload.Say("Different", "fr") };

        Assert.Equal(RejectionCode.CommandIdConflict, seam.Send(changed).Rejection!.Code);
        Assert.Same(original, seam.GetResult(command.CommandId));

        seam.Pump();

        Assert.Equal(RejectionCode.CommandIdConflict, seam.Send(changed).Rejection!.Code);
        Assert.Equal(command, Assert.Single(seam.Ledger).Command);
        Assert.Equal(CommandStatus.Committed, seam.GetResult(command.CommandId)!.Status);
    }

    [Fact]
    public void InvalidCommandsNeverEnterTheLedger()
    {
        var seam = new ConversationSeam(ConversationId, [new Participant("player"), new Participant("npc")]);
        (SendCommand Command, RejectionCode Code)[] cases =
        [
            (Speech() with { CommandId = Guid.Empty }, RejectionCode.InvalidCommand),
            (Speech() with { ConversationId = Guid.NewGuid() }, RejectionCode.NotInConversation),
            (Speech() with { SenderId = "absent" }, RejectionCode.NotInConversation),
            (Speech() with { To = "absent" }, RejectionCode.RecipientNotPresent),
            (Speech() with { Payload = new MessagePayload.Say("  ", "en_GB") }, RejectionCode.EmptyText),
            (Speech() with { Payload = new MessagePayload.Say("Hello", "de") }, RejectionCode.InvalidCommand),
            (Speech() with { Payload = new MessagePayload.Ask("") }, RejectionCode.InvalidCommand),
            (Speech() with { Payload = new MessagePayload.Answer("q", "") }, RejectionCode.InvalidCommand),
            (Speech() with { Payload = null! }, RejectionCode.InvalidCommand),
        ];

        foreach (var (command, code) in cases)
        {
            var result = seam.Send(command);
            Assert.Equal(CommandStatus.Rejected, result.Status);
            Assert.Equal(code, result.Rejection!.Code);
            Assert.False(string.IsNullOrWhiteSpace(result.Rejection.Message));
        }

        Assert.Empty(seam.Pump());
        Assert.Empty(seam.Ledger);
    }

    [Fact]
    public void CapabilitiesRestrictAddressingButDoNotFilterGroupDelivery()
    {
        var player = new Participant("player");
        var staticNpc = new Participant("static", [MessageKind.Ask]);
        var observer = new Participant("observer", []);
        var seam = new ConversationSeam(ConversationId, [player, staticNpc, observer]);

        var rejected = seam.Send(Speech() with { To = "static" });
        Assert.Equal(RejectionCode.KindNotAccepted, rejected.Rejection!.Code);
        var question = Speech() with { To = "static", Payload = new MessagePayload.Ask("q.test") };
        seam.Send(question);
        seam.Pump();

        Assert.Equal(question, Assert.Single(observer.Received).Command);
        Assert.Single(player.Received);
        Assert.Single(staticNpc.Received);
    }

    [Fact]
    public void CurrentStateIsRevalidatedBeforeCommitment()
    {
        var rule = new ToggleRule();
        var seam = new ConversationSeam(ConversationId, [new Participant("player"), new Participant("npc")], [rule]);
        var command = Speech();
        Assert.Equal(CommandStatus.Queued, seam.Send(command).Status);

        rule.Rejection = new MessageRejection(RejectionCode.NotYourTurn, "Wait for a new speaking grant.");
        seam.Pump();

        Assert.Equal(2, rule.Calls);
        Assert.Equal(rule.Rejection, seam.GetResult(command.CommandId)!.Rejection);
        Assert.Equal(CommandStatus.Rejected, seam.GetResult(command.CommandId)!.Status);
        Assert.Empty(seam.Ledger);
    }

    [Fact]
    public void RulesStopAtTheFirstRejection()
    {
        var first = new ToggleRule
        {
            Rejection = new MessageRejection(RejectionCode.ConversationClosed, "Start a new conversation."),
        };
        var second = new ToggleRule();
        var seam = new ConversationSeam(ConversationId, [new Participant("player")], [first, second]);

        var command = Speech() with { To = null };
        var result = seam.Send(command);

        Assert.Equal(first.Rejection, result.Rejection);
        Assert.Same(result, seam.Send(command));
        Assert.Equal(1, first.Calls);
        Assert.Equal(0, second.Calls);
        Assert.Empty(seam.Pump());
    }

    [Fact]
    public void CallbacksSeeCommittedStateAndCannotReenterThePump()
    {
        var player = new Participant("player");
        var npc = new Participant("npc");
        var seam = new ConversationSeam(ConversationId, [player, npc]);
        var first = Speech();
        var second = Speech();
        player.OnReceive = message =>
        {
            Assert.Equal(CommandStatus.Committed, seam.GetResult(message.Command.CommandId)!.Status);
            Assert.Contains(message, seam.Ledger);
            if (message.Command == first)
            {
                seam.Send(second);
                Assert.Empty(seam.Pump());
                Assert.Empty(npc.Received);
            }
        };

        seam.Send(first);
        Assert.Empty(seam.Pump());

        Assert.Single(npc.Received);
        Assert.Single(seam.Ledger);
        Assert.Equal(CommandStatus.Queued, seam.GetResult(second.CommandId)!.Status);

        Assert.Empty(seam.Pump());
        Assert.Equal(new[] { first, second }, npc.Received.Select(message => message.Command));
    }

    [Fact]
    public void ReceiverFailuresDoNotUndoCommitmentOrBlockOtherDeliveries()
    {
        var broken = new Participant("broken")
        {
            OnReceive = _ => throw new InvalidOperationException("Receiver failed."),
        };
        var player = new Participant("player");
        var seam = new ConversationSeam(ConversationId, [broken, player]);
        var command = Speech() with { To = null };
        seam.Send(command);

        var failure = Assert.Single(seam.Pump());

        Assert.Equal("broken", failure.ParticipantId);
        Assert.IsType<InvalidOperationException>(failure.Exception);
        Assert.Same(Assert.Single(seam.Ledger), failure.Message);
        Assert.Single(player.Received);
        Assert.Equal(CommandStatus.Committed, seam.GetResult(command.CommandId)!.Status);
        seam.Send(Speech() with { To = null });
        Assert.Single(seam.Pump());
        Assert.Equal(2, player.Received.Count);
    }

    [Fact]
    public void DeliveryFollowsConstructorOrder()
    {
        var order = new List<string>();
        string[] ids = ["zeta", "alpha", "mu", "beta", "omega"];
        var participants = ids
            .Select(id => new Participant(id) { OnReceive = _ => order.Add(id) })
            .ToArray();
        var seam = new ConversationSeam(ConversationId, participants);

        seam.Send(Speech() with { SenderId = "zeta", To = null });
        seam.Send(Speech() with { SenderId = "beta", To = null });
        seam.Pump();

        Assert.Equal(ids.Concat(ids), order);
    }

    [Fact]
    public void ObservationsCarryTheSourceMessageAndOriginalSpeaker()
    {
        var source = new ConversationSeam(Guid.NewGuid(), [new Participant("npc"), new Participant("other")]);
        source.Send(Speech() with { ConversationId = source.ConversationId, SenderId = "npc", To = "other" });
        source.Pump();
        var overheard = Assert.Single(source.Ledger);

        var eavesdropper = new Participant("player");
        var seam = new ConversationSeam(ConversationId, [new Participant("narrator"), eavesdropper]);
        var observe = MessagePayload.Observe.Overheard("npc", source.ConversationId, overheard.SequenceNumber);
        seam.Send(Speech() with { SenderId = "narrator", To = "player", Payload = observe });
        seam.Pump();

        var payload = Assert.IsType<MessagePayload.Observe>(Assert.Single(eavesdropper.Received).Command.Payload);
        Assert.Equal(MessageKind.Observe, payload.Kind);
        Assert.True(payload.IsOverheardSpeech);
        Assert.Equal("npc", payload.SpeakerId);
        Assert.Equal(source.ConversationId, payload.SourceConversationId);
        Assert.Equal(1, payload.SourceSequenceNumber);
        Assert.Null(payload.EventDescription);

        var seen = MessagePayload.Observe.Seen("npc", "[test event b]");
        Assert.False(seen.IsOverheardSpeech);
        Assert.Equal(MessageKind.Observe, seen.Kind);
    }

    [Fact]
    public void MalformedObservationsAreRejected()
    {
        var seam = new ConversationSeam(ConversationId, [new Participant("player"), new Participant("npc")]);
        var sourceId = Guid.NewGuid();
        MessagePayload.Observe[] cases =
        [
            new(" ", sourceId, 1, null),
            new("npc", null, null, null),
            new("npc", null, null, " "),
            new("npc", sourceId, null, "[test event]"),
            new("npc", sourceId, 1, "[test event]"),
            new("npc", null, 1, null),
            new("npc", Guid.Empty, 1, null),
            new("npc", sourceId, 0, null),
        ];

        foreach (var payload in cases)
        {
            var result = seam.Send(Speech() with { Payload = payload });
            Assert.Equal(RejectionCode.InvalidCommand, result.Rejection!.Code);
        }

        Assert.Empty(seam.Pump());
        Assert.Empty(seam.Ledger);
    }

    [Fact]
    public void CommitObserversSeeMessagesBeforeParticipants()
    {
        var order = new List<string>();
        var rule = new ObservingRule { OnCommit = message => order.Add($"rule:{message.SequenceNumber}") };
        var broken = new ObservingRule { OnCommit = _ => throw new InvalidOperationException("Observer failed.") };
        var player = new Participant("player") { OnReceive = message => order.Add($"player:{message.SequenceNumber}") };
        var seam = new ConversationSeam(ConversationId, [player], [rule, broken]);
        var command = Speech() with { To = null };
        seam.Send(command);

        var failure = Assert.Single(seam.Pump());

        Assert.Equal(nameof(ObservingRule), failure.ParticipantId);
        Assert.Equal(["rule:1", "player:1"], order);
        Assert.Equal(CommandStatus.Committed, seam.GetResult(command.CommandId)!.Status);
    }

    [Fact]
    public void CallersCannotMutateTheLedger()
    {
        var seam = new ConversationSeam(ConversationId, [new Participant("player")]);
        seam.Send(Speech() with { To = null });
        seam.Pump();

        var collection = Assert.IsAssignableFrom<ICollection<ConversationMessage>>(seam.Ledger);
        Assert.True(collection.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => collection.Clear());
        Assert.Single(seam.Ledger);
    }

    private static SendCommand Speech() =>
        new(Guid.NewGuid(), ConversationId, "player", "npc", new MessagePayload.Say("Hello", "en_GB"));

    private sealed class Participant(string id, MessageKind[]? accepts = null) : IParticipant
    {
        public string Id { get; } = id;
        public IReadOnlySet<MessageKind> Accepts { get; } = new HashSet<MessageKind>(accepts ?? Enum.GetValues<MessageKind>());
        public List<ConversationMessage> Received { get; } = new();
        public Action<ConversationMessage>? OnReceive { get; set; }

        public void Receive(ConversationMessage message)
        {
            Received.Add(message);
            OnReceive?.Invoke(message);
        }
    }

    private sealed class ToggleRule : IMessageRule
    {
        public MessageRejection? Rejection { get; set; }
        public int Calls { get; private set; }

        public MessageRejection? Validate(SendCommand command)
        {
            Calls++;
            return Rejection;
        }
    }

    private sealed class ObservingRule : IMessageRule, ICommitObserver
    {
        public Action<ConversationMessage>? OnCommit { get; set; }

        public MessageRejection? Validate(SendCommand command) => null;

        public void OnCommitted(ConversationMessage message) => OnCommit?.Invoke(message);
    }
}
