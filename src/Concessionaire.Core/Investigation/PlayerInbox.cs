using System;
using System.Collections.Generic;
using Concessionaire.Core.Seam;

namespace Concessionaire.Core.Investigation;

/// <summary>
/// The player on every investigation conversation: hands each committed message, the player's own included,
/// on to <see cref="Heard"/>, such as the subtitles and the dialogue panel.
/// </summary>
internal sealed class PlayerInbox(string id) : IParticipant
{
    private static readonly IReadOnlySet<MessageKind> AcceptedKinds =
        new HashSet<MessageKind> { MessageKind.Say, MessageKind.Answer, MessageKind.Pass, MessageKind.Observe };

    public event Action<ConversationMessage>? Heard;

    public string Id { get; } = id;

    public IReadOnlySet<MessageKind> Accepts => AcceptedKinds;

    public void Receive(ConversationMessage message) => Heard?.Invoke(message);
}
