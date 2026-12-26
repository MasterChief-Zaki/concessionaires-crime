using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Case;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Seam;
using Concessionaire.Core.World;
using AgentMenu = Concessionaire.Core.Agents.QuestionMenu;
using DialogueMenu = Concessionaire.Core.Dialogue.QuestionMenu;

namespace Concessionaire.Core.Investigation;

/// <summary>
/// What an investigation agent perceives. An agent in the player's conversation sees its members, the player and the
/// menus of the static NPCs there; any other agent is alone. Agents read authored and generated text in British
/// English (generated text stays in the case locale) and speak in the session's locale. Each sees the evidence the
/// player has found so far, and no more. <see cref="UnlockedSecrets"/> grows as the player earns evidence, such as the
/// killer's secret once the chain is complete.
/// </summary>
public sealed class InvestigationAgentWorld : IAgentWorldView
{
    /// <summary>The locale agents read authored content in.</summary>
    public const string ReadingLocale = "en_GB";

    private readonly InvestigationSession _session;
    private readonly ILineText _text;
    private readonly AgentSetting? _setting;
    private readonly HashSet<string> _unlocked = new(StringComparer.Ordinal);

    internal InvestigationAgentWorld(InvestigationSession session, ILineText text, AgentSetting? setting)
    {
        _session = session;
        _text = text;
        _setting = setting;
    }

    /// <summary>The secret ids the leak guard no longer blocks. A secret's policy still decides whether it is told.</summary>
    public IReadOnlySet<string> UnlockedSecrets => _unlocked;

    public AgentScene GetScene(string agentId)
    {
        var setting = _setting ?? throw new InvalidOperationException("This session has no agents, so it was given no setting to show one.");
        var conversation = _session.CurrentConversation;
        var members = _session.CurrentMembers;
        var inConversation = conversation is not null && members.Contains(agentId, StringComparer.Ordinal);
        var present = new List<SceneActor>();
        var menus = new List<AgentMenu>();
        if (inConversation)
        {
            present.Add(new SceneActor(InvestigationSession.PlayerId, ActorName(InvestigationSession.PlayerId), ActorKind.Player));
            foreach (var id in members)
            {
                var isStatic = _session.StaticDefinition(id) is not null;
                present.Add(new SceneActor(id, ActorName(id), isStatic ? ActorKind.Scripted : ActorKind.Agent));
            }

            foreach (var id in members)
            {
                if (_session.StaticDefinition(id) is { } definition)
                {
                    menus.Add(new AgentMenu(
                        id,
                        DialogueMenu.For(definition, new ActorId(agentId), _session.World)
                            .Where(q => !IsTopicId(q.Id))
                            .Select(q => new MenuQuestion(q.Id, _text.Resolve(q.Id, ReadingLocale)))
                            .ToArray()));
                }
            }
        }
        else
        {
            present.Add(new SceneActor(agentId, ActorName(agentId), ActorKind.Agent));
        }

        return new AgentScene(
            new SceneLocation(InvestigationSession.HouseLocation.Value, setting.LocationName),
            setting.LocationDescription,
            present,
            inConversation ? conversation!.ConversationId : null,
            _session.Locale,
            menus,
            [],
            [],
            new HashSet<string>(_unlocked, StringComparer.Ordinal),
            [])
        {
            FoundEvidence = _session.FoundEvidenceLines(),
        };
    }

    public string? BeatText(string beatId, string locale) => null;

    /// <summary>What agents read instead of a generated topic question or answer: they get no topic content.</summary>
    public const string TopicStandIn = "(something unrelated to the case)";

    public string? QuestionText(string questionId) =>
        IsTopicId(questionId) ? TopicStandIn : _text.Resolve(questionId, ReadingLocale);

    public string? AnswerText(string questionId, string answerId) =>
        IsTopicId(questionId) || IsTopicId(answerId) ? TopicStandIn : _text.Resolve(answerId, ReadingLocale);

    /// <summary>Whether an id is generated topic content (a <c>gen.*</c> question or answer).</summary>
    public static bool IsTopicId(string? id) => id is not null && id.StartsWith(CaseText.Prefix, StringComparison.Ordinal);

    /// <summary>
    /// A name as the agents read it. The player's comes with who they are, since the setting, the rules and the agents'
    /// goals speak of "the investigator" and only the player knows the name typed at the start.
    /// </summary>
    public string ActorName(string actorId)
    {
        var name = _session.ReadingName(actorId);
        return actorId != InvestigationSession.PlayerId ? name
            : PromptBuilder.PlainName(name) is { Length: > 0 } typed ? $"{typed}, the investigator"
            : "the investigator";
    }

    public string? OverheardText(Guid conversationId, long sequenceNumber)
    {
        var seam = _session.CurrentConversation;
        return seam is not null && seam.ConversationId == conversationId && sequenceNumber >= 1 &&
            sequenceNumber <= seam.Ledger.Count && seam.Ledger[(int)sequenceNumber - 1].Command.Payload is MessagePayload.Say say
            ? say.Text
            : null;
    }

    /// <summary>Stops the leak guard blocking a secret. Returns whether it was newly unlocked.</summary>
    internal bool Unlock(string secretId) => _unlocked.Add(secretId);
}
