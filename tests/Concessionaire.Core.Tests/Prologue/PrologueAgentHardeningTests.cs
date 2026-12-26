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
    private static readonly UnsaidWords Unsaid = new(["unsaid"]);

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
        Assert.Null(PrologueLineLimit.Check("Look at them. Toasting a year they haven't paid for.", "en_GB"));

        var rejection = PrologueLineLimit.Check("One. Two. Three.", "en_GB");
        Assert.Equal(RejectionCode.TooLong, rejection!.Code);
        Assert.Contains("one or two short sentences", rejection.Message, StringComparison.Ordinal);
        Assert.Contains("3 sentences", rejection.Message, StringComparison.Ordinal);

        Assert.NotNull(PrologueLineLimit.Check(new string('a', PrologueLineLimit.MaxCharacters + 1), "en_GB"));
    }

    [Theory]
    [InlineData("*sighs* Rain again.", "en_GB")]
    [InlineData("(quietly) Rain again.", "en_GB")]
    [InlineData("\"Rain again.\"", "en_GB")]
    [InlineData("Rain again.\nAnd again.", "en_GB")]
    [InlineData("Rain, 7 hours of it.", "en_GB")]
    [InlineData("Rain again.", "ar_EG")]
    [InlineData("Rain again.", "ru")]
    [InlineData("Rain again.", "zh_CN")]
    [InlineData("مطر تاني.", "en_GB")]
    public void OnlyWordsSaidAloudInTheGamesLanguageFit(string text, string locale)
    {
        Assert.Equal(RejectionCode.InvalidCommand, PrologueLineLimit.Check(text, locale)!.Code);
    }

    [Fact]
    public void ALineThatTakesTooLongToSayDoesNotFit()
    {
        // Short to write, but not to say.
        const string text = "外头的雨下个不停，大厅里的人越挤越多，烟味也越来越重，乐声都快叫笑声给盖过去了，真叫人透不过气来。";

        Assert.True(text.Length < PrologueLineLimit.MaxCharacters);
        Assert.Equal(RejectionCode.TooLong, PrologueLineLimit.Check(text, "zh_CN")!.Code);
    }

    [Fact]
    public void AnOverlongAgentLineIsNeverSaidNorAskedForAgain()
    {
        var model = new FakeChatModel();
        model.Calls(FakeChatModel.Tool(AgentTools.Say, new { text = "One. Two. Three. Four." }));
        model.Default = _ => FakeChatModel.Result(FakeChatModel.Tool(AgentTools.Say, new { text = "Short." }));
        Start(AgentWithTwoBeats(), model);

        _session!.PlayerEnteredZone("Z2");
        Run(12);

        Assert.Single(model.Requests);
        Assert.Equal(["b3@en_GB", "b4@en_GB"], _session.Director.Conversation("g2").Ledger.Select(m => m.Command.Payload).OfType<MessagePayload.Say>().Select(s => s.Text));
    }

    [Fact]
    public void AnAgentIsNotAskedAgainWhenSheComesBack()
    {
        var model = new FakeChatModel { Default = _ => FakeChatModel.Result(FakeChatModel.Tool(AgentTools.Pass, new { })) };
        Start(model: model);

        _session!.PlayerEnteredZone("Z2");
        Run(4);
        _session.PlayerExitedZone("Z2");
        Run(5);
        Assert.Single(model.Requests);
        Assert.True(_session.Director.Progress[1].IsComplete);

        _session.PlayerEnteredZone("Z2");
        Run(120);

        Assert.Single(model.Requests);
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
        var agents = hasSetting ? new PrologueAgents(Fixtures.Setting, new Dictionary<string, AgentProfile>(), Unsaid) : null;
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

    private void Start(PrologueContent? content = null, IChatModel? model = null)
    {
        var profiles = new Dictionary<string, AgentProfile> { ["agent:A"] = Fixtures.Profile("agent:A") };
        var agents = new PrologueAgents(Fixtures.Setting, profiles, Unsaid);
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
