using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Tests.Save;
using Xunit;
using CaseSamples = Concessionaire.Core.Tests.Case.CaseSamples;

namespace Concessionaire.Core.Tests.Agents;

public sealed class AgentSettingTests
{
    [Fact]
    public void Reads_the_three_texts()
    {
        var setting = AgentSetting.FromJson("""{"brief": "It is raining.", "locationName": "The hall", "locationDescription": "It is full."}""");

        Assert.Equal(("It is raining.", "The hall", "It is full."), (setting.Brief, setting.LocationName, setting.LocationDescription));
    }

    [Theory]
    [InlineData("brief", null)]
    [InlineData("brief", "")]
    [InlineData("brief", "[PLACEHOLDER setting brief]")]
    [InlineData("locationName", " \n")]
    [InlineData("locationName", "The hall [placeholder]")]
    [InlineData("locationDescription", null)]
    [InlineData("locationDescription", "[PLACEHOLDER location house]")]
    public void Refuses_a_text_that_was_never_written_and_names_it(string field, string? text)
    {
        var fields = new Dictionary<string, string?> { ["brief"] = "b", ["locationName"] = "n", ["locationDescription"] = "d", [field] = text };

        var error = Assert.Throws<FormatException>(() => AgentSetting.FromJson(JsonSerializer.Serialize(fields)));

        Assert.Contains($"'{field}'", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{"brief": "It is raining.",""")]
    public void Refuses_a_file_that_is_not_a_setting(string json) =>
        Assert.Throws<FormatException>(() => AgentSetting.FromJson(json));

    [Theory]
    [InlineData("investigation")]
    [InlineData("prologue")]
    public void The_shipped_settings_give_nothing_away(string chapter)
    {
        var setting = AgentSetting.FromJson(Shipped(chapter, "setting.json"));
        var texts = new[] { setting.Brief, setting.LocationName, setting.LocationDescription };
        var guard = new PhraseLeakGuard();
        var guarded = SaveSamples.Template.Agents.SelectMany(killer =>
            ShippedPromptTests.Compile(CaseSamples.ValidCase(SaveSamples.Template) with { KillerId = killer }).Agents.SelectMany(a => a.Secrets)).ToList();

        Assert.NotEmpty(guarded);
        Assert.All(texts, t => Assert.Null(guard.FindLeak(t, guarded)));
        Assert.All(texts, t => Assert.DoesNotContain("Sabri", t, StringComparison.OrdinalIgnoreCase));
    }

    private static string Shipped(params string[] parts) =>
        File.ReadAllText(Path.Combine([RepoPaths.Root, "game", "content", .. parts]), Encoding.UTF8);
}
