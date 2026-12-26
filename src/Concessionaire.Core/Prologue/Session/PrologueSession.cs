using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Dialogue;
using Concessionaire.Core.Seam;
using Concessionaire.Core.Seam.Rules;
using Concessionaire.Core.World;

namespace Concessionaire.Core.Prologue.Session;

/// <summary>
/// The prologue on the real systems: one <see cref="WorldState"/>, one rule-checked
/// <see cref="ConversationSeam"/> per group, the <see cref="PrologueDirector"/> and the
/// <see cref="AgentRunner"/>.
/// <list type="bullet">
/// <item>Actors stand at their group's table (<see cref="GroupLocation"/>), set by effects;
/// fillers and Nadia start in the hall. Nadia's location follows the group she is hearing.</item>
/// <item>Group seams check the floor (handed to the director before each scripted line), the
/// speaker's location and static question menus.</item>
/// <item><c>agent:*</c> speakers are <see cref="AgentNpc"/> participants driven by the runner;
/// <c>static:*</c> speakers are <see cref="StaticNpc"/> participants whose prologue lines stay
/// director-driven; <c>scripted:*</c> speakers and fillers are silent seats whose lines the director says.</item>
/// <item>What Nadia overhears reaches her as <see cref="MessagePayload.Observe"/> messages on the
/// perception conversation, and only then the <see cref="PlayerEars"/> (the subtitles). Agents
/// overhear the hall's ambient chatter the same way.</item>
/// </list>
/// Single-threaded: create it and call everything on the main thread, which must have a
/// <see cref="System.Threading.SynchronizationContext"/> for the runner's model calls.
/// </summary>
public sealed class PrologueSession : IDisposable
{
    public const string PlayerId = "player";

    /// <summary>The narrator that delivers observations on the perception conversation.</summary>
    public const string NarratorId = "prologue:narrator";

    /// <summary>Where the fillers mill about and Nadia walks between tables.</summary>
    public static readonly LocationId HallLocation = new("l.prologue.hall");

    /// <summary>
    /// What every prologue agent is told of the scene, from the opening scenario's facts only.
    /// </summary>
    public const string Setting =
        "New Year's Eve, in Metwally's mansion in Zamalek, Cairo. It is raining. The party began at seven. " +
        "You are at your table in the grand hall among the guests, and the waiting staff move between the tables.";

    /// <summary>Conversation ID of the perception seam that carries observations.</summary>
    public static readonly Guid PerceptionConversationId = new("50726f6c-6f67-7565-0000-0000000000ff");

    private readonly ManualClock _clock;
    private readonly SeamRegistry _registry = new();
    private readonly HeldAgentSpeech _speech;
    private readonly Dictionary<Guid, ConversationSeam> _seams = new();
    private readonly Dictionary<Guid, FloorState> _floors = new();
    private readonly Dictionary<string, AgentNpc> _agents = new(StringComparer.Ordinal);
    private readonly Dictionary<string, StaticNpc> _statics = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ConversationGroupSpec> _groupOf = new(StringComparer.Ordinal);
    private readonly Dictionary<ActorId, StaticNpcDef> _dialogue = new();
    private readonly PlayerPerception _player;
    private readonly ConversationSeam _perception;
    private readonly Action<string> _log;
    private readonly double _tickSeconds;
    private long _observeCounter;
    private double _sinceTick;

    /// <param name="content">The prologue content.</param>
    /// <param name="clock">The clock, advanced by <see cref="Update"/>.</param>
    /// <param name="text">Resolves line IDs.</param>
    /// <param name="gate">The stair gate.</param>
    /// <param name="model">The agents' model, such as the offline <see cref="ScriptedChatModel"/>.</param>
    /// <param name="dialogue">Static NPC dialogue; a static speaker without one has an empty menu.</param>
    /// <param name="log">Receives notes about agent actions the prologue ignores.</param>
    /// <param name="runnerOptions">Agent runner limits.</param>
    /// <param name="tickSeconds">Seconds between idle ticks of the runner.</param>
    /// <param name="profiles">The agents' prologue profiles, by speaker ID; an agent without one gets a placeholder profile, logged.</param>
    public PrologueSession(
        PrologueContent content,
        ManualClock clock,
        ILineText text,
        IStairGate gate,
        IChatModel model,
        IEnumerable<StaticNpcDef>? dialogue = null,
        Action<string>? log = null,
        AgentRunnerOptions? runnerOptions = null,
        double tickSeconds = 45,
        IReadOnlyDictionary<string, AgentProfile>? profiles = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(gate);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tickSeconds);
        _clock = clock;
        _log = log ?? (_ => { });
        _tickSeconds = tickSeconds;
        foreach (var definition in dialogue ?? [])
        {
            _dialogue.Add(definition.Npc, definition);
        }

        foreach (var group in content.Groups)
        {
            foreach (var speaker in group.Speakers)
            {
                _groupOf.TryAdd(speaker, group);
            }
        }

        World = new WorldState();
        PlaceActors(content);

        AgentWorld = new PrologueAgentWorld(this, text, _dialogue);
        _speech = new HeldAgentSpeech(_registry, id => _floors.ContainsKey(id));
        var setting = new AgentSetting(Setting, "Your table in the grand hall", "The party goes on around you.");
        Runner = new AgentRunner(
            model, AgentWorld, _speech, new Gateway(this), new PromptBuilder(setting, PrologueLineLimit.MaxSentences), runnerOptions);
        foreach (var agent in content.Groups.SelectMany(g => g.AgentSpeakers).Distinct(StringComparer.Ordinal))
        {
            if (profiles?.GetValueOrDefault(agent) is not { } profile)
            {
                var name = content.SpeakerNames.TryGetValue(agent, out var key) ? text.Resolve(key, PrologueAgentWorld.ReadingLocale) : agent;
                profile = PlaceholderProfile(agent, name);
                _log($"No prologue profile for {agent}; it speaks from a placeholder persona.");
            }

            _agents.Add(agent, Runner.Register(profile));
        }

        _player = new PlayerPerception(this);
        _perception = new ConversationSeam(
            PerceptionConversationId,
            new IParticipant[] { new Seat(NarratorId), _player }.Concat(_agents.Values));
        _registry.Add(_perception);

        var chatter = new RunnerAgentChatter(Runner, _speech);
        Director = new PrologueDirector(content, clock, text, gate, chatter, new Overhearing(this), new Seams(this));
    }

    public WorldState World { get; }

    public PrologueDirector Director { get; }

    public AgentRunner Runner { get; }

    public PrologueAgentWorld AgentWorld { get; }

    /// <summary>Where the overheard lines go once delivered to Nadia, such as the subtitles.</summary>
    public IOverhearListener? PlayerEars { get; set; }

    /// <summary>Observations delivered to Nadia, in order.</summary>
    public IReadOnlyList<ConversationMessage> PlayerObservations => _player.Observed;

    /// <summary>The agent participants, by speaker ID.</summary>
    public IReadOnlyDictionary<string, AgentNpc> Agents => _agents;

    /// <summary>The static NPC participants, by speaker ID.</summary>
    public IReadOnlyDictionary<string, StaticNpc> StaticNpcs => _statics;

    public string Locale
    {
        get => Director.Locale;
        set => Director.Locale = value;
    }

    public static LocationId GroupLocation(string groupId) => new($"l.prologue.{groupId}");

    /// <summary>Every conversation the session runs: groups, ambient hall and perception.</summary>
    public IEnumerable<ConversationSeam> Conversations => _seams.Values.Append(_perception);

    public ConversationSeam? Seam(Guid conversationId) =>
        conversationId == PerceptionConversationId ? _perception : _seams.GetValueOrDefault(conversationId);

    /// <summary>The group a speaker sits in, if any.</summary>
    public ConversationGroupSpec? GroupOf(string speakerId) => _groupOf.GetValueOrDefault(speakerId);

    public void PlayerEnteredZone(string zoneId)
    {
        Director.PlayerEnteredZone(zoneId);
        FollowPlayer();
    }

    public void PlayerExitedZone(string zoneId)
    {
        Director.PlayerExitedZone(zoneId);
        FollowPlayer();
    }

    /// <summary>Where Nadia stands on the floor plan, so overlapping zones go to the nearest table.</summary>
    public void UpdatePlayerPosition(double x, double z)
    {
        Director.UpdatePlayerPosition(x, z);
        FollowPlayer();
    }

    /// <summary>
    /// Advances the clock, runs the director, pumps every seam and starts ready agent thoughts.
    /// Call once per frame on the main thread.
    /// </summary>
    public void Update(double delta)
    {
        _clock.Advance(delta);
        Director.Update();
        foreach (var seam in Conversations)
        {
            Report(seam.Pump());
        }

        Runner.Update();
        _sinceTick += delta;
        if (_sinceTick >= _tickSeconds)
        {
            _sinceTick = 0;
            Runner.Tick();
        }
    }

    public void Dispose() => Runner.Dispose();

    private static AgentProfile PlaceholderProfile(string id, string name) => new(
        id,
        name,
        $"[PLACEHOLDER persona {id}]",
        $"[PLACEHOLDER background {id}]",
        [],
        [$"[PLACEHOLDER goal {id}]"],
        [],
        new Dictionary<string, string>());

    private void PlaceActors(PrologueContent content)
    {
        World.Apply(new MoveActor(new ActorId(PlayerId), HallLocation));
        foreach (var group in content.Groups)
        {
            foreach (var speaker in group.Speakers)
            {
                World.Apply(new MoveActor(new ActorId(speaker), GroupLocation(group.Id)));
            }
        }

        foreach (var line in content.Ambient)
        {
            World.Apply(new MoveActor(new ActorId(line.SpeakerId), HallLocation));
        }
    }

    private void FollowPlayer()
    {
        var focus = Director.FocusedGroupId;
        var to = focus is null ? HallLocation : GroupLocation(focus);
        if (World.Apply(new MoveActor(new ActorId(PlayerId), to)) is null || focus is null || !Director.HasUnheard(focus))
        {
            return;
        }

        // Nadia has come within earshot of a table with more to tell: its agents may speak now.
        foreach (var agent in Director.Content.Groups.First(g => g.Id == focus).AgentSpeakers)
        {
            Runner.Cue(agent);
        }
    }

    private void Observe(string recipient, string speakerId, Guid conversationId, long sequenceNumber)
    {
        _observeCounter++;
        var id = new Guid(0x4f627300, 0, 0, BitConverter.GetBytes(_observeCounter));
        var result = _perception.Send(new SendCommand(
            id, PerceptionConversationId, NarratorId, recipient, MessagePayload.Observe.Overheard(speakerId, conversationId, sequenceNumber)));
        if (result.Status == CommandStatus.Rejected)
        {
            _log($"Observation for {recipient} rejected: {result.Rejection!.Code}: {result.Rejection.Message}");
        }
    }

    private void Report(IReadOnlyList<DeliveryFailure> failures)
    {
        foreach (var failure in failures)
        {
            _log($"Delivery to {failure.ParticipantId} failed: {failure.Exception.Message}");
        }
    }

    private ConversationSeam CreateSeam(string? groupId, Guid conversationId, IReadOnlyList<string> speakerIds, IParticipant listener)
    {
        var members = new List<IParticipant>();
        foreach (var id in speakerIds)
        {
            if (_agents.TryGetValue(id, out var agent))
            {
                members.Add(agent);
            }
            else if (SpeakerIds.IsStatic(id))
            {
                if (!_statics.TryGetValue(id, out var npc))
                {
                    var npcId = new ActorId(id);
                    npc = new StaticNpc(_dialogue.GetValueOrDefault(npcId) ?? new StaticNpcDef(npcId, []), World);
                    _statics.Add(id, npc);
                }

                members.Add(npc);
            }
            else
            {
                members.Add(new Seat(id));
            }
        }

        members.Add(listener);
        var location = groupId is null ? HallLocation : GroupLocation(groupId);
        var rules = new List<IMessageRule> { new SameLocationRule(World, location, [PrologueDirector.ListenerId]) };
        FloorState? floor = null;
        if (groupId is null)
        {
            members.Add(new AmbientRelay(this));
        }
        else
        {
            floor = new FloorState(PlayerId);
            rules.Add(new FloorRule(floor));
            rules.Add(new QuestionOnMenuRule(World, _dialogue.Values));
        }

        var seam = new ConversationSeam(conversationId, members, rules);
        foreach (var id in speakerIds)
        {
            if (_statics.TryGetValue(id, out var npc))
            {
                npc.Attach(seam);
            }
        }

        _seams.Add(conversationId, seam);
        if (floor is not null)
        {
            _floors.Add(conversationId, floor);
        }

        _registry.Add(seam);
        return seam;
    }

    private sealed class Seams(PrologueSession session) : IPrologueSeams
    {
        public ConversationSeam Create(string? groupId, Guid conversationId, IReadOnlyList<string> speakerIds, IParticipant listener) =>
            session.CreateSeam(groupId, conversationId, speakerIds, listener);

        public void BeforeLine(ConversationSeam seam)
        {
            if (session._floors.TryGetValue(seam.ConversationId, out var floor))
            {
                floor.Restart();
            }
        }
    }

    /// <summary>The director's overhearing, delivered to Nadia as observations.</summary>
    private sealed class Overhearing(PrologueSession session) : IOverhearListener
    {
        public void Overhear(OverheardLine line)
        {
            var source = line.GroupId is null ? session.Director.AmbientConversation : session.Director.Conversation(line.GroupId);
            session._player.Expect(source.ConversationId, line);
            session.Observe(PlayerId, line.SpeakerId, source.ConversationId, line.SequenceNumber);
            session.Report(session._perception.Pump());
        }
    }

    /// <summary>Nadia on the perception conversation: hands each overheard line on to her ears.</summary>
    private sealed class PlayerPerception(PrologueSession session) : IParticipant
    {
        private static readonly IReadOnlySet<MessageKind> AcceptedKinds = new HashSet<MessageKind> { MessageKind.Observe };

        private readonly Dictionary<(Guid, long), OverheardLine> _expected = new();

        public string Id => PlayerId;

        public IReadOnlySet<MessageKind> Accepts => AcceptedKinds;

        public List<ConversationMessage> Observed { get; } = [];

        public void Expect(Guid conversationId, OverheardLine line) => _expected[(conversationId, line.SequenceNumber)] = line;

        public void Receive(ConversationMessage message)
        {
            if (message.Command.To != PlayerId || message.Command.Payload is not MessagePayload.Observe observe ||
                observe.SourceConversationId is not { } source || observe.SourceSequenceNumber is not { } sequence)
            {
                return;
            }

            Observed.Add(message);
            if (_expected.Remove((source, sequence), out var line))
            {
                session.PlayerEars?.Overhear(line);
            }
        }
    }

    /// <summary>Sits in the ambient conversation and lets every agent overhear the hall.</summary>
    private sealed class AmbientRelay(PrologueSession session) : IParticipant
    {
        public string Id => "prologue:ambient_relay";

        public IReadOnlySet<MessageKind> Accepts { get; } = new HashSet<MessageKind>();

        public void Receive(ConversationMessage message)
        {
            if (message.Command.Payload is not MessagePayload.Say)
            {
                return;
            }

            foreach (var agent in session._agents.Keys)
            {
                session.Observe(agent, message.Command.SenderId, message.Command.ConversationId, message.SequenceNumber);
            }
        }
    }

    /// <summary>The prologue keeps everyone in place and has no clues to share yet.</summary>
    private sealed class Gateway(PrologueSession session) : IActionGateway
    {
        public ActionResult MoveTo(string agentId, string locationId)
        {
            session._log($"{agentId} asked to move to {locationId}; everyone stays put during the reception.");
            return ActionResult.Fail("you stay at your table during the reception.");
        }

        public ActionResult Reveal(string agentId, string factId)
        {
            session._log($"{agentId} asked to reveal {factId}; the prologue has no clues to reveal.");
            return ActionResult.Fail("there is nothing to reveal yet.");
        }

        public void BeatDelivered(string agentId, string beatId, Guid commandId)
        {
            session._speech.Claim(agentId, commandId);
            var status = session.Director.SayBeat(agentId, beatId);
            if (status != SayBeatStatus.Queued)
            {
                session._log($"{agentId} tried to say beat {beatId}: {status}.");
            }
        }
    }

    /// <summary>A member who never receives anything addressed to it: fillers and the narrator.</summary>
    private sealed class Seat(string id) : IParticipant
    {
        public string Id { get; } = id;

        public IReadOnlySet<MessageKind> Accepts { get; } = new HashSet<MessageKind>();

        public void Receive(ConversationMessage message)
        {
        }
    }
}
