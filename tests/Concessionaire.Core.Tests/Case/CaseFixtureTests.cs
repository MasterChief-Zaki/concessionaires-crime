using System.IO;
using System.Linq;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Case;
using Concessionaire.Core.Dialogue;
using Concessionaire.Core.Prologue;
using Xunit;

namespace Concessionaire.Core.Tests.Case;

/// <summary>The saved case the <c>--case=</c> test drive plays must stay loadable and compile on the shipped template.</summary>
public class CaseFixtureTests
{
    private sealed class Strings : ILineText
    {
        public string Resolve(string lineId, string locale) => $"[PLACEHOLDER {lineId}]";
    }

    private static string Content(params string[] parts) =>
        Path.Combine([RepoPaths.Root, "game", "content", "investigation", .. parts]);

    private static GeneratedCase Load() => CaseJson.DeserializeCase(
        File.ReadAllText(Path.Combine(RepoPaths.Root, "tests", "Concessionaire.Core.Tests", "Case", "Fixtures", "case_fixture.json")));

    [Fact]
    public void Fixture_loads_and_validates_against_the_template()
    {
        var template = CaseSamples.Template();

        var fixture = Load();

        Assert.Empty(CaseValidator.Validate(fixture, template));
        Assert.Equal(template.Slots.Count, fixture.Slots.Count);
    }

    [Fact]
    public void Fixture_compiles()
    {
        var template = CaseSamples.Template();
        var testimony = template.StaticNpcs.ToDictionary(
            n => n.NpcId, n => StaticDialogueLoader.Parse(File.ReadAllText(Content("npcs", n.NpcId + ".json"))));
        var profiles = template.Agents.ToDictionary(
            a => a, a => AgentProfile.FromJson(File.ReadAllText(Content("agents", a + ".json"))));

        var compiled = CaseCompiler.Compile(Load(), template, testimony, profiles, new Strings());

        Assert.Equal(template.Agents.Count, compiled.Agents.Count);
    }
}
