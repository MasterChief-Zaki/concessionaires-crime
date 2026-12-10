using System;
using System.Collections.Generic;
using Concessionaire.Core.Seam;

namespace Concessionaire.Core.Agents;

/// <summary>
/// A seam participant driven by an <see cref="AgentRunner"/>. Receive only records and enqueues.
/// Observations (overheard speech, seen events) may be addressed to it; they are remembered
/// but never call for a response.
/// </summary>
public sealed class AgentNpc : IParticipant
{
    private static readonly IReadOnlySet<MessageKind> AcceptedKinds =
        new HashSet<MessageKind> { MessageKind.Say, MessageKind.Answer, MessageKind.Pass, MessageKind.Observe };

    private readonly AgentRunner _runner;

    internal AgentNpc(AgentRunner runner, AgentProfile profile, AgentMemory memory)
    {
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        Profile = profile ?? throw new ArgumentNullException(nameof(profile));
        Memory = memory ?? throw new ArgumentNullException(nameof(memory));
    }

    public string Id => Profile.Id;

    public IReadOnlySet<MessageKind> Accepts => AcceptedKinds;

    public AgentProfile Profile { get; }

    public AgentMemory Memory { get; }

    public void Receive(ConversationMessage message) => _runner.Notify(Id, message);
}
