using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Dialogue;
using Concessionaire.Core.Seam;
using Concessionaire.Core.World;
using AgentMenu = Concessionaire.Core.Agents.QuestionMenu;
using DialogueMenu = Concessionaire.Core.Dialogue.QuestionMenu;

namespace Concessionaire.Core.Prologue.Session;

/// <summary>
/// What a prologue agent perceives, read from the <see cref="WorldState"/> and the prologue
/// content. An agent sits in its group's conversation at its table. Its required beats are
/// listed only while Nadia is at that table to hear them; the group's round says them anyway.
/// Agents read authored text in British English and speak in the director's locale.
/// </summary>
public sealed class PrologueAgentWorld : IAgentWorldView
{
    /// <summary>The locale agents read authored content in.</summary>
    public const string ReadingLocale = "en_GB";

    /// <summary>Who the agents see when the player comes by.</summary>
    public const string PlayerName = "Nadia, a waitress";

    private readonly PrologueSession _session;
    private readonly ILineText _text;
    private readonly IReadOnlyDictionary<ActorId, StaticNpcDef> _dialogue;
    private readonly AgentSetting? _setting;

    internal PrologueAgentWorld(
        PrologueSession session, ILineText text, IReadOnlyDictionary<ActorId, StaticNpcDef> dialogue, AgentSetting? setting)
    {
        _session = session;
        _text = text;
        _dialogue = dialogue;
        _setting = setting;
    }

    public AgentScene GetScene(string agentId)
    {
        var setting = _setting ?? throw new InvalidOperationException("This session has no agents, so it was given no setting to show one.");
        var director = _session.Director;
        var group = _session.GroupOf(agentId);
        var world = _session.World;
        var self = new ActorId(agentId);
        var location = world.LocationOf(self);
        var present = new List<SceneActor>();
        if (group is not null)
        {
            present.AddRange(group.Speakers.Select(id => new SceneActor(id, ActorName(id), KindOf(id))));
        }

        var playerHere = location is not null && world.LocationOf(new ActorId(PrologueSession.PlayerId)) == location;
        if (playerHere)
        {
            present.Add(new SceneActor(PrologueSession.PlayerId, ActorName(PrologueSession.PlayerId), ActorKind.Player));
        }

        var menus = present
            .Where(actor => actor.Kind == ActorKind.Scripted && _dialogue.ContainsKey(new ActorId(actor.Id)))
            .Select(actor => new AgentMenu(
                actor.Id,
                DialogueMenu.For(_dialogue[new ActorId(actor.Id)], self, world)
                    .Select(q => new MenuQuestion(q.Id, _text.Resolve(q.Id, ReadingLocale)))
                    .ToArray()))
            .ToArray();
        var beats = playerHere && group is not null
            ? director.RemainingBeats(agentId)
                .Where(beat => group.Beats.Contains(beat))
                .Select(beat => new StoryBeat(beat.LineId, _text.Resolve(beat.LineId, ReadingLocale), Required: true))
                .ToArray()
            : [];

        return new AgentScene(
            new SceneLocation(location?.Value ?? string.Empty, setting.LocationName),
            setting.LocationDescription,
            present,
            group is null ? null : director.Conversation(group.Id).ConversationId,
            director.Locale,
            menus,
            beats,
            [],
            new HashSet<string>(),
            []);
    }

    public string? BeatText(string beatId, string locale) => _text.Resolve(beatId, locale);

    public string? QuestionText(string questionId) => _text.Resolve(questionId, ReadingLocale);

    public string? AnswerText(string questionId, string answerId) => _text.Resolve(answerId, ReadingLocale);

    public string ActorName(string actorId) =>
        actorId == PrologueSession.PlayerId ? PlayerName
        : _session.Director.Content.SpeakerNames.TryGetValue(actorId, out var key) ? _text.Resolve(key, ReadingLocale) : actorId;

    public string? OverheardText(Guid conversationId, long sequenceNumber)
    {
        var seam = _session.Seam(conversationId);
        return seam is not null && sequenceNumber >= 1 && sequenceNumber <= seam.Ledger.Count &&
            seam.Ledger[(int)sequenceNumber - 1].Command.Payload is MessagePayload.Say say
            ? say.Text
            : null;
    }

    private static ActorKind KindOf(string speakerId) =>
        SpeakerIds.IsAgent(speakerId) ? ActorKind.Agent : ActorKind.Scripted;
}
