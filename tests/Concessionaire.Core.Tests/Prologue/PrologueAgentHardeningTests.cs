using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Prologue.Session;
using Concessionaire.Core.Seam;
using Concessionaire.Core.Tests.Agents;
using Xunit;
using static Concessionaire.Core.Tests.Prologue.PrologueFixtures;

namespace Concessionaire.Core.Tests.Prologue;

public sealed class PrologueAgentHardeningTests : IDisposable
{
    private readonly ManualSynchronizationContext _context = new();
    private readonly ManualClock _clock = new();
    private readonly List<string> _log = [];
    private PrologueSession? _session;

    public void Dispose()
    {
        _session?.Dispose();
        _context.Dispose();
    }

    [Theory]
    [InlineData("Not tonight.", 1)]
    [InlineData("Rain again. Charming.", 2)]
    [InlineData("One. Two. Three.", 3)]
    [InlineData("مطر تاني؟ يا سلام.", 2)]
    [InlineData("Well, perhaps", 1)]
    [InlineData("", 0)]
    public void SentencesAreCountedInEveryScript(string text, int sentences)
    {
        Assert.Equal(sentences, PrologueLineLimit.Sentences(text));
    }

    [Fact]
    public void TheLimitNamesWhatToChange()
    {
        Assert.Null(PrologueLineLimit.Check("Look at them. Toasting a year they haven't paid for."));

        var rejection = PrologueLineLimit.Check("One. Two. Three.");
        Assert.Equal(RejectionCode.TooLong, rejection!.Code);
        Assert.Contains("one or two short sentences", rejection.Message, StringComparison.Ordinal);
        Assert.Contains("3 sentences", rejection.Message, StringComparison.Ordinal);

        Assert.NotNull(PrologueLineLimit.Check(new string('a', PrologueLineLimit.MaxCharacters + 1)));
    }

    [Fact]
    public void AnOverlongAgentLineIsRefusedWithAToolErrorAndNeverSaid()
    {
        var model = new FakeChatModel();
        model.Calls(FakeChatModel.Tool(AgentTools.Say, new { text = "One. Two. Three. Four." }));
        model.Default = _ => FakeChatModel.Result(FakeChatModel.Tool(AgentTools.Pass, new { }));
        Start(AgentWithTwoBeats(), model);

        _session!.PlayerEnteredZone("Z2");
        Run(12);

        var toolResults = model.Requests.SelectMany(r => r.Messages).Where(m => m.Role == ChatRole.Tool).Select(m => m.Content ?? string.Empty).ToArray();
        Assert.Contains(toolResults, c => c.Contains("TooLong", StringComparison.Ordinal) && c.Contains("shorter", StringComparison.Ordinal));
        Assert.DoesNotContain(
            _session.Director.Conversation("g2").Ledger,
            m => m.Command.Payload is MessagePayload.Say { Text: "One. Two. Three. Four." });
    }

    [Fact]
    public void AgentsAreCuedOnlyAtATableThatStillHasBeatsForHer()
    {
        var model = new FakeChatModel { Default = _ => FakeChatModel.Result(FakeChatModel.Tool(AgentTools.Pass, new { })) };
        Start(model: model);

        _session!.PlayerEnteredZone("Z2");
        Run(4);
        _session.PlayerExitedZone("Z2");
        Run(5);
        var calls = model.Requests.Count;
        Assert.True(calls > 0);
        Assert.True(_session.Director.Progress[1].IsComplete);

        _session.PlayerEnteredZone("Z2");
        Run(30);

        Assert.Equal(calls, model.Requests.Count);
    }

    [Fact]
    public void WithNoAgentLineReadyTheAuthoredReplyIsSaid()
    {
        var content = TwoGroups();
        var g2 = content.Groups[1] with
        {
            Beats = [new LineSpec("b3", "agent:A"), new LineSpec("b4", "agent:A")],
            Chatter = [new LineSpec("c2", "filler:f2", After: "b3")],
        };
        var model = new FakeChatModel { Default = _ => FakeChatModel.Result(FakeChatModel.Tool(AgentTools.Pass, new { })) };
        Start(content with { Groups = [content.Groups[0], g2] }, model);

        _session!.PlayerEnteredZone("Z2");
        Run(12);

        var said = _session.Director.Conversation("g2").Ledger.Select(m => m.Command.Payload).OfType<MessagePayload.Say>().Select(s => s.Text);
        Assert.Equal(["b3@en_GB", "c2@en_GB", "b4@en_GB"], said);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnAgentWithoutAProfileIsNeverPutOnTheModelAndHisTableStillPlays(bool hasSetting)
    {
        var model = new FakeChatModel();
        var agents = hasSetting ? new PrologueAgents(Fixtures.Setting, new Dictionary<string, AgentProfile>()) : null;
        _session = new PrologueSession(AgentWithTwoBeats(), _clock, new Text(), new Gate(), model, agents, log: _log.Add, tickSeconds: 5);

        _session.PlayerEnteredZone("Z1");
        Run(12);
        _session.PlayerExitedZone("Z1");
        _session.PlayerEnteredZone("Z2");
        Run(30);

        Assert.Empty(_session.Agents);
        Assert.Empty(model.Requests);
        Assert.True(_session.Director.IsAllComplete);
        Assert.Empty(_log);
        var said = _session.Director.Conversation("g2").Ledger.Select(m => ((MessagePayload.Say)m.Command.Payload).Text).ToHashSet();
        Assert.Subset(new HashSet<string> { "a1@en_GB", "a2@en_GB", "b3@en_GB", "b4@en_GB", "c2@en_GB" }, said);
        Assert.Superset(new HashSet<string> { "b3@en_GB", "b4@en_GB", "c2@en_GB" }, said);
    }

    [Fact]
    public void TheShippedProfilesSeatGamalAndSamirAndCarryNoSecrets()
    {
        var folder = Path.Combine(RepoPaths.Root, "game", "content", "prologue", "agents");
        var profiles = Directory.GetFiles(folder, "*.json")
            .Select(f => AgentProfile.FromJson(File.ReadAllText(f, Encoding.UTF8)))
            .ToDictionary(p => p.Id);
        var content = PrologueContentParser.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", "prologue", "prologue.json"), Encoding.UTF8));

        Assert.Equal(content.Groups.SelectMany(g => g.AgentSpeakers).Order(), profiles.Keys.Order());
        Assert.Equal("Gamal", profiles["agent:A"].Name);
        Assert.Equal("Samir Dawoud", profiles["agent:B"].Name);
        Assert.All(profiles.Values, p => Assert.Empty(p.Secrets));
    }

    [Fact]
    public void PrologueAgentsAreToldToKeepToTwoSentences()
    {
        var prefix = new PromptBuilder(Fixtures.Setting, PrologueLineLimit.MaxSentences).BuildStablePrefix(Fixtures.Profile("agent:A"));

        Assert.Contains("one or two short sentences", prefix, StringComparison.Ordinal);
    }

    private void Start(PrologueContent? content = null, IChatModel? model = null)
    {
        var profiles = new Dictionary<string, AgentProfile> { ["agent:A"] = Fixtures.Profile("agent:A") };
        var agents = new PrologueAgents(Fixtures.Setting, profiles);
        _session = new PrologueSession(content ?? TwoGroups(), _clock, new Text(), new Gate(), model ?? new ScriptedChatModel(), agents, log: _log.Add)
        {
            PlayerEars = new Ears(),
        };
    }

    private void Run(double until)
    {
        while (_clock.Now + 1e-9 < until)
        {
            _session!.Update(Math.Min(0.25, until - _clock.Now));
            _context.RunPending();
        }
    }
}
