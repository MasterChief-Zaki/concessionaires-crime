using System;
using System.Collections.Generic;
using Concessionaire.Core.Dialogue;
using Concessionaire.Core.World;

namespace Concessionaire.Core.Seam.Rules;

/// <summary>Admits an Ask only when it is addressed to a static NPC and on the asker's current menu.</summary>
public sealed class QuestionOnMenuRule : IMessageRule
{
    private static readonly MessageRejection _notAvailable =
        new(RejectionCode.QuestionNotAvailable, "Ask a question from the addressed NPC's current menu.");

    private readonly WorldState _world;
    private readonly Dictionary<ActorId, StaticNpcDef> _npcs = new();

    public QuestionOnMenuRule(WorldState world, IEnumerable<StaticNpcDef> npcs)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(npcs);
        _world = world;
        foreach (var npc in npcs)
        {
            ArgumentNullException.ThrowIfNull(npc);
            _npcs.Add(npc.Npc, npc);
        }
    }

    public MessageRejection? Validate(SendCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Payload is not MessagePayload.Ask ask)
        {
            return null;
        }

        return command.To is not null && command.SenderId is not null &&
            _npcs.TryGetValue(new ActorId(command.To), out var npc) &&
            QuestionMenu.Contains(npc, new ActorId(command.SenderId), _world, ask.QuestionId)
            ? null
            : _notAvailable;
    }
}
