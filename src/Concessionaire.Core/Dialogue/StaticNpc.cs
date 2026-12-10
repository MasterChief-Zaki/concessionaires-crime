using System;
using System.Collections.Generic;
using Concessionaire.Core.Seam;
using Concessionaire.Core.World;

namespace Concessionaire.Core.Dialogue;

/// <summary>
/// A scripted NPC on the seam. It accepts only Ask. When an Ask addressed to it commits,
/// it resolves the answer against the world, applies the answer's effects, logs the ask
/// and sends the Answer back to the asker, which commits on the next pump.
/// Attach it to every seam it is a member of.
/// </summary>
public sealed class StaticNpc : IParticipant
{
    private static readonly IReadOnlySet<MessageKind> AcceptedKinds = new HashSet<MessageKind> { MessageKind.Ask };

    private readonly WorldState _world;
    private readonly Dictionary<Guid, ConversationSeam> _seams = new();

    public StaticNpc(StaticNpcDef definition, WorldState world)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(world);
        Definition = definition;
        _world = world;
    }

    public StaticNpcDef Definition { get; }

    public string Id => Definition.Npc.Value;

    public IReadOnlySet<MessageKind> Accepts => AcceptedKinds;

    public void Attach(ConversationSeam seam)
    {
        ArgumentNullException.ThrowIfNull(seam);
        _seams[seam.ConversationId] = seam;
    }

    /// <summary>Forgets a conversation that has closed. Returns whether it was attached.</summary>
    public bool Detach(Guid conversationId) => _seams.Remove(conversationId);

    /// <summary>
    /// The command ID of the Answer to an Ask. It is derived from the Ask's ID, so a replayed
    /// Ask yields the same Answer command and callers can query its result on the seam.
    /// </summary>
    public static Guid AnswerCommandIdFor(Guid askCommandId)
    {
        Span<byte> bytes = stackalloc byte[16];
        askCommandId.TryWriteBytes(bytes);
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] ^= 0xA5;
        }

        return new Guid(bytes);
    }

    public void Receive(ConversationMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var command = message.Command;
        if (command.To != Id || command.Payload is not MessagePayload.Ask ask)
        {
            return;
        }

        if (!_seams.TryGetValue(command.ConversationId, out var seam))
        {
            throw new InvalidOperationException($"Attach {Id} to conversation {command.ConversationId} first.");
        }

        var question = Definition.FindQuestion(ask.QuestionId)
            ?? throw new InvalidOperationException($"{Id} has no question '{ask.QuestionId}'.");
        var context = new WorldContext(new ActorId(command.SenderId), Definition.Npc);
        var answer = question.Resolve(_world, context);
        for (var i = 0; i < answer.Effects.Count; i++)
        {
            _world.Apply(answer.Effects[i], context);
        }

        _world.Apply(new LogAsk(question.Id), context);
        seam.Send(new SendCommand(
            AnswerCommandIdFor(command.CommandId),
            command.ConversationId,
            Id,
            command.SenderId,
            new MessagePayload.Answer(question.Id, answer.AnswerId)));
    }
}
