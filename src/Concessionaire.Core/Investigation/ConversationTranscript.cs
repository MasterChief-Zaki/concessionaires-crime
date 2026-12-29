using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Seam;

namespace Concessionaire.Core.Investigation;

public enum TranscriptKind
{
    /// <summary>Free speech, in the speaker's words.</summary>
    Speech,

    /// <summary>A menu question, in its authored text.</summary>
    Question,

    /// <summary>A static answer, in its authored text.</summary>
    Answer,

    /// <summary>The speaker let the turn pass without a word.</summary>
    Silence,

    /// <summary>The player left before the speaker could answer: a note kept locally, never said on the seam.</summary>
    Unanswered,
}

/// <summary>One line of a conversation as the player reads it. <see cref="Text"/> is empty for a silence or an unanswered line.</summary>
public sealed record TranscriptLine(string SpeakerId, TranscriptKind Kind, string Text);

/// <summary>
/// What the player has heard in a conversation, as lines to read, and which agents the player is waiting on. An agent
/// is awaited from the moment the player addresses it until it speaks or passes, or until it is released (its thought
/// came to nothing). Static lines are resolved to text as they are read, so they follow the player's language.
/// </summary>
public sealed class ConversationTranscript
{
    private readonly Func<string, string> _lineText;
    private readonly List<(TranscriptLine Line, string? Id)> _lines = [];
    private readonly HashSet<Guid> _seen = [];
    private readonly List<string> _awaiting = [];

    /// <param name="lineText">Resolves a question or answer id to its text in the player's language.</param>
    public ConversationTranscript(Func<string, string> lineText)
    {
        _lineText = lineText ?? throw new ArgumentNullException(nameof(lineText));
    }

    public IReadOnlyList<TranscriptLine> Lines => [.. _lines.Select(l => l.Id is null ? l.Line : l.Line with { Text = _lineText(l.Id) })];

    /// <summary>The agents the player is waiting on, in the order addressed.</summary>
    public IReadOnlyList<string> Awaiting => _awaiting;

    public bool IsAwaiting(string agentId) => _awaiting.Contains(agentId);

    /// <summary>The player has just addressed <paramref name="agentId"/>: wait for its reply.</summary>
    public void Expect(string agentId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(agentId);
        if (!_awaiting.Contains(agentId))
        {
            _awaiting.Add(agentId);
        }
    }

    /// <summary>Stops waiting on <paramref name="agentId"/> without a line, as when its thought was dropped.</summary>
    public void Release(string agentId) => _awaiting.Remove(agentId);

    /// <summary>
    /// The player has left with replies still awaited: each awaited agent gets an <see cref="TranscriptKind.Unanswered"/>
    /// line, so no question stands unanswered, and nothing is awaited any more. Returns the lines added.
    /// </summary>
    public IReadOnlyList<TranscriptLine> LeaveUnanswered()
    {
        var added = _awaiting.Select(id => new TranscriptLine(id, TranscriptKind.Unanswered, string.Empty)).ToList();
        _lines.AddRange(added.Select(l => (l, (string?)null)));
        _awaiting.Clear();
        return added;
    }

    /// <summary>
    /// Adds a committed message as a line, and stops waiting on its speaker. Returns the line, or null for an
    /// observation or a message already added.
    /// </summary>
    public TranscriptLine? Add(ConversationMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var command = message.Command;
        if (command.Payload is MessagePayload.Observe || !_seen.Add(command.CommandId))
        {
            return null;
        }

        _awaiting.Remove(command.SenderId);
        (TranscriptKind Kind, string Text, string? Id) said = command.Payload switch
        {
            MessagePayload.Say say => (TranscriptKind.Speech, say.Text, null),
            MessagePayload.Ask ask => (TranscriptKind.Question, _lineText(ask.QuestionId), ask.QuestionId),
            MessagePayload.Answer answer => (TranscriptKind.Answer, _lineText(answer.AnswerId), answer.AnswerId),
            _ => (TranscriptKind.Silence, string.Empty, null),
        };
        var line = new TranscriptLine(command.SenderId, said.Kind, said.Text);
        _lines.Add((line, said.Id));
        return line;
    }
}
