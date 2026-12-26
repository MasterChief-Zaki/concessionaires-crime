using System;
using Concessionaire.Core.Agents;
using Xunit;

namespace Concessionaire.Core.Tests.Agents;

public class AgentProfileTests
{
    private const string Json = """
        {
          // comments are allowed
          "id": "agent-a",
          "name": "test-name",
          "persona": "test-persona",
          "background": "test-background",
          "secrets": [
            { "id": "s1", "text": "secret s1 text", "policy": "guard", "keyPhrases": ["phrase one"] },
            { "id": "s2", "text": "secret s2 text", "policy": "revealWhenUnlocked", "factId": "fact.x" },
            { "id": "s3", "text": "secret s3 text", "policy": "Lie", "cover": "test cover" }
          ],
          "goals": ["test goal"],
          "knows": ["fact.x"],
          "voiceNotes": { "en_GB": "test voice en", "ar_EG": "test voice ar", "fr": "test voice fr" },
        }
        """;

    [Fact]
    public void ParsesAProfile()
    {
        var profile = AgentProfile.FromJson(Json);

        Assert.Equal("agent-a", profile.Id);
        Assert.Equal(3, profile.Secrets.Count);
        Assert.Equal(SecretPolicy.Guard, profile.Secrets[0].Policy);
        Assert.Equal(["phrase one"], profile.Secrets[0].KeyPhrases!);
        Assert.Equal(SecretPolicy.RevealWhenUnlocked, profile.Secrets[1].Policy);
        Assert.Equal("fact.x", profile.Secrets[1].FactId);
        Assert.Equal("test cover", profile.Secrets[2].Cover);
        Assert.Equal("test voice ar", profile.VoiceNotes["ar_EG"]);
    }

    [Theory]
    [InlineData("""{"id":"a","name":"n","persona":"p","background":"b","goals":[],"knows":[],"voiceNotes":{}}""")]
    [InlineData("""{"id":"","name":"n","persona":"p","background":"b","secrets":[],"goals":[],"knows":[],"voiceNotes":{}}""")]
    [InlineData("""{"id":"a","name":"n","persona":"p","background":"b","secrets":[{"id":"s","text":"t","policy":"guard"},{"id":"s","text":"t","policy":"guard"}],"goals":[],"knows":[],"voiceNotes":{}}""")]
    public void RejectsInvalidProfiles(string json)
    {
        Assert.Throws<FormatException>(() => AgentProfile.FromJson(json));
    }

    [Theory]
    [InlineData("test-name")]
    [InlineData("test-persona")]
    [InlineData("test-background")]
    [InlineData("test goal")]
    [InlineData("fact.x")]
    [InlineData("test voice fr")]
    [InlineData("secret s1 text")]
    [InlineData("test cover")]
    public void RefusesTextThatWasNeverWritten(string text)
    {
        var json = Json.Replace($"\"{text}\"", "\"[PLACEHOLDER persona agent-a]\"", StringComparison.Ordinal);

        var error = Assert.Throws<FormatException>(() => AgentProfile.FromJson(json));

        Assert.Contains("[PLACEHOLDER persona agent-a]", error.Message, StringComparison.Ordinal);
    }
}
