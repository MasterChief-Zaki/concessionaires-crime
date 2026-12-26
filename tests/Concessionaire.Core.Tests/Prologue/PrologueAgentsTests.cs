using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Prologue.Session;
using Xunit;

namespace Concessionaire.Core.Tests.Prologue;

/// <summary>Loading the prologue's agents: the shipped files, and each way one of them can be bad.</summary>
public sealed class PrologueAgentsTests
{
    private const string Setting = "setting.json";
    private const string Unsaid = "unsaid.json";
    private const string Gamal = "agents/gamal.json";
    private const string Samir = "agents/samir.json";

    private readonly Dictionary<string, string> _files = new[] { Setting, Unsaid, Gamal, Samir }.ToDictionary(f => f, Shipped);
    private readonly List<string> _errors = [];

    [Fact]
    public void TheShippedFilesSeatEveryAgentSpeaker()
    {
        var speakers = PrologueContentParser.Parse(Shipped("prologue.json")).Groups.SelectMany(g => g.AgentSpeakers).ToList();

        var agents = Load(speakers);

        Assert.Empty(_errors);
        Assert.Equal("Your table in the grand hall", agents!.Setting.LocationName);
        Assert.Equal(speakers.Order(), agents.Profiles.Keys.Order());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("""{"id": "agent:A", "name": "Gamal", "persona": "p", "background": "b"}""")]
    [InlineData("""{"id": "agent:A", "name": "Gamal", "persona": "p", "background": "b", "secrets": [null], "goals": [], "knows": [], "voiceNotes": {}}""")]
    [InlineData("""{"id": "agent:A", "name": "Gamal", "persona": "[PLACEHOLDER persona]", "background": "b", "secrets": [], "goals": [], "knows": [], "voiceNotes": {}}""")]
    public void ABadProfileIsAnErrorAndCostsOnlyItsAgent(string? json)
    {
        Put(Gamal, json);

        var agents = Load(["agent:A", "agent:B"]);

        Assert.Equal(["agent:B"], agents!.Profiles.Keys);
        Assert.Contains(_errors, e => e.StartsWith(Gamal, StringComparison.Ordinal));
        Assert.Contains(_errors, e => e.StartsWith("agent:A has no profile", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("""{"brief": "[PLACEHOLDER setting brief]", "locationName": "n", "locationDescription": "d"}""")]
    public void WithoutASettingNobodyIsPutOnTheModel(string? json)
    {
        Put(Setting, json);

        Assert.Null(Load(["agent:A", "agent:B"]));

        Assert.Contains(_errors, e => e.StartsWith(Setting, StringComparison.Ordinal));
        Assert.Contains(_errors, e => e.Contains("every agent keeps to his written lines", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"en_GB": []}""")]
    [InlineData("""{"en_GB": ["tomb"], "fr": null}""")]
    [InlineData("""{"en_GB": ["tomb", "*"]}""")]
    [InlineData("""{"en_GB": ["tomb", null]}""")]
    public void WithoutTheUnsaidWordsNobodyIsPutOnTheModel(string? json)
    {
        Put(Unsaid, json);

        Assert.Null(Load(["agent:A", "agent:B"]));

        Assert.Contains(_errors, e => e.StartsWith(Unsaid, StringComparison.Ordinal));
        Assert.Contains(_errors, e => e.Contains("every agent keeps to his written lines", StringComparison.Ordinal));
    }

    private PrologueAgents? Load(IEnumerable<string> speakers) => PrologueAgents.Load(
        speakers,
        Setting,
        Unsaid,
        [Gamal, Samir],
        path => _files.TryGetValue(path, out var text) ? text : throw new FileNotFoundException($"Could not open {path}."),
        _errors.Add);

    /// <summary>Replaces a file, or takes it away.</summary>
    private void Put(string path, string? json)
    {
        _files.Remove(path);
        if (json is not null)
        {
            _files.Add(path, json);
        }
    }

    private static string Shipped(string file) =>
        File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", "prologue", file), Encoding.UTF8);
}
