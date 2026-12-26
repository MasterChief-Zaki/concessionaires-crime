using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Dialogue;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Prologue.Session;
using Concessionaire.Core.Seam;
using Concessionaire.Core.Tests.Agents;
using Concessionaire.Core.World;
using Xunit;
using static Concessionaire.Core.Tests.Prologue.PrologueFixtures;

namespace Concessionaire.Core.Tests.Prologue;

public sealed class PrologueSessionTests : IDisposable
{
    private readonly ManualSynchronizationContext _context = new();
    private readonly ManualClock _clock = new();
    private readonly Gate _gate = new();
    private readonly Ears _ears = new();
    private readonly List<string> _log = [];
    private PrologueSession _session = null!;

    public void Dispose()
    {
        _session?.Dispose();
        _context.Dispose();
    }

    [Fact]
    public void ActorsStandAtTheirTablesThroughEffects()
    {
        Start(TwoGroups(ambient: [new LineSpec("h1", "filler:f3")]));

        Assert.Equal(PrologueSession.GroupLocation("g1"), _session.World.LocationOf(new ActorId("static:S1")));
        Assert.Equal(PrologueSession.GroupLocation("g2"), _session.World.LocationOf(new ActorId("agent:A")));
        Assert.Equal(PrologueSession.HallLocation, _session.World.LocationOf(new ActorId("filler:f3")));
        Assert.Equal(PrologueSession.HallLocation, _session.World.LocationOf(new ActorId(PrologueSession.PlayerId)));

        _session.PlayerEnteredZone("Z2");
        Assert.Equal(PrologueSession.GroupLocation("g2"), _session.World.LocationOf(new ActorId(PrologueSession.PlayerId)));
        _session.PlayerExitedZone("Z2");
        Assert.Equal(PrologueSession.HallLocation, _session.World.LocationOf(new ActorId(PrologueSession.PlayerId)));
    }

    [Fact]
    public void GroupsSeatRealParticipants()
    {
        Start();

        Assert.True(_session.Agents.ContainsKey("agent:A"));
        Assert.Equal("static:S1", _session.StaticNpcs["static:S1"].Id);
        Assert.Contains(MessageKind.Observe, _session.Agents["agent:A"].Accepts);
    }

    [Fact]
    public void OfflineTheWholePrologueCompletes()
    {
        Start();

        Visit("Z1", 12);
        Visit("Z2", 12);

        Assert.True(_session.Director.IsAllComplete);
        Assert.Equal(1, _gate.Opened);
        Assert.Empty(_log);
    }

    [Fact]
    public void ScriptedSpeakersDeliverTheirBeatsOnTheSeam()
    {
        var content = new PrologueContent(
            IsPlaceholder: false,
            Timing,
            new Dictionary<string, string> { ["scripted:host"] = "n.host", ["scripted:guest"] = "n.guest" },
            [
                new ConversationGroupSpec(
                    "door",
                    "Zdoor",
                    [new LineSpec("d1", "scripted:guest"), new LineSpec("d2", "scripted:host")],
                    [],
                    new Dictionary<string, string>()),
            ],
            new Dictionary<string, IReadOnlyList<string>>(),
            []);
        Start(content);

        Visit("Zdoor", 8);

        Assert.True(_session.Director.IsAllComplete);
        Assert.Equal(["scripted:guest", "scripted:host"], _ears.Lines.Where(l => l.IsBeat).Select(l => l.SpeakerId));
        Assert.Empty(_session.Agents);
        Assert.Empty(_log);
    }

    [Fact]
    public void OverheardLinesReachThePlayerAsObservations()
    {
        Start();
        Visit("Z1", 3);

        Assert.NotEmpty(_ears.Lines);
        Assert.Equal(_ears.Lines.Count, _session.PlayerObservations.Count);
        var g1 = _session.Director.Conversation("g1").ConversationId;
        var first = _session.PlayerObservations[0].Command;
        Assert.Equal(PrologueSession.NarratorId, first.SenderId);
        Assert.Equal(PrologueSession.PlayerId, first.To);
        Assert.Equal(MessagePayload.Observe.Overheard("static:S1", g1, 1), first.Payload);
        Assert.Equal("b1", _ears.Lines[0].LineId);
    }

    [Fact]
    public void AgentsOverhearTheHall()
    {
        Start(TwoGroups(ambient: [new LineSpec("h1", "filler:f3")]));
        Run(5);

        var observed = _session.Agents["agent:A"].Memory.Recent
            .Select(e => e.Message.Command.Payload).OfType<MessagePayload.Observe>().ToArray();
        var ambient = _session.Director.AmbientConversation.ConversationId;
        Assert.Equal([MessagePayload.Observe.Overheard("filler:f3", ambient, 1)], observed);
        Assert.Equal("h1@en_GB", _session.AgentWorld.OverheardText(ambient, 1));
    }

    [Fact]
    public void TheTableSaysItsLinesItselfAndTheAgentIsToldWhatIsToCome()
    {
        Start(AgentWithTwoBeats());
        Assert.Empty(_session.AgentWorld.GetScene("agent:A").LinesToCome);

        _session.PlayerEnteredZone("Z2");
        Run(1);
        var scene = _session.AgentWorld.GetScene("agent:A");
        Assert.Empty(scene.Beats);
        Assert.Equal([new WrittenLine("agent:A", "b4@en_GB")], scene.LinesToCome);
        Run(20);

        Assert.True(_session.Director.Progress[1].IsComplete);
        Assert.Empty(_session.AgentWorld.GetScene("agent:A").LinesToCome);
    }

    [Fact]
    public void AnAgentsOwnLineEndsTheTalkUnderItsOwnCommand()
    {
        var model = new FakeChatModel { Default = _ => FakeChatModel.Result(FakeChatModel.Tool(AgentTools.Say, new { text = "test free line" })) };
        Start(AgentWithTwoBeats(), model);

        _session.PlayerEnteredZone("Z2");
        Run(12);

        var ledger = _session.Director.Conversation("g2").Ledger;
        Assert.Equal(["b3@en_GB", "b4@en_GB", "test free line"], ledger.Select(m => ((MessagePayload.Say)m.Command.Payload).Text));
        Assert.Equal("agent:A", ledger[2].Command.SenderId);
        Assert.Single(model.Requests);
        Assert.Equal([AgentTools.Say, AgentTools.Pass], model.Requests[0].Tools.Select(t => t.Name));
    }

    [Fact]
    public void AnAgentRemembersWhatIsSaidAtItsTableAndIsNotSetThinkingByIt()
    {
        var model = new FakeChatModel();
        Start(model: model);
        Run(30);

        Assert.Contains(_session.Agents["agent:A"].Memory.Recent, e => e.Message.Command.Payload is MessagePayload.Say { Text: "c2@en_GB" });
        Assert.Empty(model.Requests);
    }

    [Fact]
    public void AgentsAskStaticNpcsFromTheirMenu()
    {
        var npc = StaticDialogueLoader.Parse("""
            {
              "placeholder": true,
              "npc": "static:S1",
              "questions": [
                { "id": "q.test", "answers": [ { "answer": "a.test" } ] }
              ]
            }
            """);
        var content = new PrologueContent(
            true,
            Timing,
            new Dictionary<string, string>(),
            [
                new ConversationGroupSpec(
                    "g1",
                    "Z1",
                    [new LineSpec("b1", "static:S1")],
                    [],
                    new Dictionary<string, string> { ["agent:A"] = "Seat_1a", ["static:S1"] = "Seat_1b" }),
            ],
            new Dictionary<string, IReadOnlyList<string>>(),
            []);
        var model = new FakeChatModel();
        model.Calls(FakeChatModel.Tool(AgentTools.Ask, new { npc = "static:S1", question_id = "q.test" }));
        model.Default = _ => FakeChatModel.Result(FakeChatModel.Tool(AgentTools.Pass, new { }));
        Start(content, model, [npc], new AgentRunnerOptions());

        _session.Runner.Cue("agent:A");
        Run(1);

        var ledger = _session.Director.Conversation("g1").Ledger.Select(m => m.Command.Payload).ToArray();
        Assert.Contains(new MessagePayload.Ask("q.test"), ledger);
        Assert.Contains(new MessagePayload.Answer("q.test", "a.test"), ledger);
        Assert.True(_session.World.HasAsked("q.test", new ActorId("agent:A"), new ActorId("static:S1")));
    }

    private void Start(
        PrologueContent? content = null, IChatModel? model = null, IEnumerable<StaticNpcDef>? dialogue = null, AgentRunnerOptions? options = null)
    {
        var profiles = new Dictionary<string, AgentProfile> { ["agent:A"] = Concessionaire.Core.Tests.Agents.Fixtures.Profile("agent:A") };
        var agents = new PrologueAgents(Concessionaire.Core.Tests.Agents.Fixtures.Setting, profiles, new UnsaidWords(["unsaid"]));
        _session = new PrologueSession(content ?? TwoGroups(), _clock, new Text(), _gate, model ?? new ScriptedChatModel(), agents, dialogue, _log.Add, options)
        {
            PlayerEars = _ears,
        };
    }

    private void Visit(string zone, double seconds)
    {
        _session.PlayerEnteredZone(zone);
        Run(_clock.Now + seconds);
        _session.PlayerExitedZone(zone);
    }

    private void Run(double until)
    {
        while (_clock.Now + 1e-9 < until)
        {
            _session.Update(Math.Min(0.25, until - _clock.Now));
            _context.RunPending();
        }
    }
}
