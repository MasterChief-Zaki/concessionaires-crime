using System;
using System.Collections.Generic;
using Concessionaire.Core.Seam;

namespace Concessionaire.Core.Agents;

public enum ActorKind
{
    Player,
    Agent,

    /// <summary>A scripted NPC: agents may only Ask it questions from its menu.</summary>
    Scripted,
}

public sealed record SceneActor(string Id, string Name, ActorKind Kind);

public sealed record MenuQuestion(string QuestionId, string EnglishText);

/// <summary>The static questions an agent may Ask a scripted NPC.</summary>
public sealed record QuestionMenu(string NpcId, IReadOnlyList<MenuQuestion> Questions);

/// <summary>An authored key line. Required beats must be delivered for the story to advance.</summary>
public sealed record StoryBeat(string BeatId, string EnglishText, bool Required);

public sealed record KnownFact(string FactId, string Text);

/// <summary>A written line that will be said whatever the agents do, and who says it.</summary>
public sealed record WrittenLine(string SpeakerId, string EnglishText);

public sealed record SceneLocation(string LocationId, string Name);

/// <summary>A snapshot of what one agent can perceive now. Built by the game on demand.</summary>
public sealed record AgentScene(
    SceneLocation Location,
    string LocationDescription,
    IReadOnlyList<SceneActor> Present,
    Guid? ConversationId,
    string Locale,
    IReadOnlyList<QuestionMenu> Menus,
    IReadOnlyList<StoryBeat> Beats,
    IReadOnlyList<KnownFact> KnownFacts,
    IReadOnlySet<string> UnlockedSecrets,
    IReadOnlyList<SceneLocation> Exits)
{
    /// <summary>
    /// The evidence the investigator has found so far, one line each, for the agent to react to. Empty when the game
    /// has none to show.
    /// </summary>
    public IReadOnlyList<string> FoundEvidence { get; init; } = [];

    /// <summary>
    /// What will be said here next without the agent, its own written lines included. Not for it to say: it is told so that
    /// it neither repeats them nor gets ahead of them.
    /// </summary>
    public IReadOnlyList<WrittenLine> LinesToCome { get; init; } = [];
}

/// <summary>Read-only game state for agents. Called on the game thread only.</summary>
public interface IAgentWorldView
{
    AgentScene GetScene(string agentId);

    /// <summary>The authored text of a beat in a locale, or null if unknown.</summary>
    string? BeatText(string beatId, string locale);

    /// <summary>English text of a static question, for transcripts.</summary>
    string? QuestionText(string questionId);

    /// <summary>English text of a static answer, for transcripts.</summary>
    string? AnswerText(string questionId, string answerId);

    /// <summary>A display name for any actor, present or not.</summary>
    string ActorName(string actorId);

    /// <summary>
    /// The text of a committed line the agent overheard from another conversation, or null
    /// when the game cannot or will not tell (the agent then only knows who spoke).
    /// </summary>
    string? OverheardText(Guid conversationId, long sequenceNumber) => null;
}

public sealed record ActionResult(bool Succeeded, string? Error = null)
{
    public static ActionResult Ok { get; } = new(true);

    public static ActionResult Fail(string error) => new(false, error);
}

/// <summary>Provisional world actions. The game validates and applies them.</summary>
public interface IActionGateway
{
    ActionResult MoveTo(string agentId, string locationId);

    /// <summary>Records a clue shared by the agent. Lock rules are checked before this call.</summary>
    ActionResult Reveal(string agentId, string factId);

    /// <summary>Called once a beat line has been queued on the seam.</summary>
    void BeatDelivered(string agentId, string beatId, Guid commandId);
}

/// <summary>Routes agent intents to the seam of the conversation they name.</summary>
public interface ISeamSender
{
    CommandResult Send(SendCommand command);

    /// <summary>The latest result of a sent command, or null when its conversation is not open.</summary>
    CommandResult? GetResult(Guid conversationId, Guid commandId);
}

/// <summary>An <see cref="ISeamSender"/> over the game's active conversation seams.</summary>
public sealed class SeamRegistry : ISeamSender
{
    private readonly Dictionary<Guid, ConversationSeam> _seams = new();

    public void Add(ConversationSeam seam)
    {
        ArgumentNullException.ThrowIfNull(seam);
        _seams[seam.ConversationId] = seam;
    }

    public bool Remove(Guid conversationId) => _seams.Remove(conversationId);

    public CommandResult Send(SendCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return _seams.TryGetValue(command.ConversationId, out var seam)
            ? seam.Send(command)
            : new CommandResult(
                CommandStatus.Rejected,
                Rejection: new MessageRejection(RejectionCode.ConversationClosed, "That conversation is not open."));
    }

    public CommandResult? GetResult(Guid conversationId, Guid commandId) =>
        _seams.TryGetValue(conversationId, out var seam) ? seam.GetResult(commandId) : null;
}
