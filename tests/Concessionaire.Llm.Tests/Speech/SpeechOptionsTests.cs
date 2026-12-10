using System;
using System.Collections.Generic;
using System.IO;
using Concessionaire.Llm.Speech;
using Xunit;

namespace Concessionaire.Llm.Tests.Speech;

public class SpeechOptionsTests
{
    [Fact]
    public void No_file_means_no_speech()
    {
        var options = SpeechOptions.Load(null, _ => null);

        Assert.Equal("none", options.Provider);
        Assert.False(options.IsConfigured);
    }

    [Fact]
    public void Reads_file_then_applies_environment_overrides()
    {
        var env = new Dictionary<string, string>
        {
            ["CONCESSIONAIRE_SPEECH_REGION"] = "uksouth",
            ["CONCESSIONAIRE_SPEECH_TIMEOUT_SECONDS"] = "7",
        };

        var options = SpeechOptions.Load(
            """
            { // comments allowed
              "provider": "Azure", "region": "westeurope", "apiKeyEnv": "MY_SPEECH_KEY", "timeoutSeconds": 12,
            }
            """,
            name => env.GetValueOrDefault(name));

        Assert.Equal(new SpeechOptions("azure", "uksouth", "MY_SPEECH_KEY", null, null, 7), options);
        Assert.True(options.IsConfigured);
        Assert.Equal("k", options.ResolveApiKey(name => name == "MY_SPEECH_KEY" ? "k" : null));
    }

    [Fact]
    public void Piper_needs_exe_and_voices_dir()
    {
        Assert.Throws<FormatException>(() => SpeechOptions.Load("""{"provider":"piper","piperExe":"piper.exe"}""", _ => null));
        var options = SpeechOptions.Load("""{"provider":"piper","piperExe":"piper.exe","piperVoicesDir":"voices"}""", _ => null);
        Assert.True(options.IsConfigured);
    }

    [Fact]
    public void Rejects_unknown_provider_bad_region_and_bad_timeout()
    {
        Assert.Throws<FormatException>(() => SpeechOptions.Load("""{"provider":"elevenlabs"}""", _ => null));
        Assert.Throws<FormatException>(() => SpeechOptions.Load("""{"provider":"azure","region":"west europe/x","apiKeyEnv":"K"}""", _ => null));
        Assert.Throws<FormatException>(() => SpeechOptions.Load("""{"provider":"azure","region":"westeurope"}""", _ => null));
        Assert.Throws<FormatException>(() => SpeechOptions.Load("""{"timeoutSeconds":0}""", _ => null));
        Assert.Throws<FormatException>(() => SpeechOptions.Load(null, n => n == "CONCESSIONAIRE_SPEECH_TIMEOUT_SECONDS" ? "soon" : null));
        Assert.Throws<FormatException>(() => SpeechOptions.Load("{ not json", _ => null));
    }

    [Theory]
    [InlineData("apiKey")]
    [InlineData("key")]
    [InlineData("subscriptionKey")]
    public void Literal_key_is_never_kept_or_printed(string field)
    {
        const string Planted = "planted-secret-9f8e7d6c5b4a";
        var json = $$"""{"provider":"azure","region":"westeurope","apiKeyEnv":"MY_SPEECH_KEY","{{field}}":"{{Planted}}"}""";

        var options = SpeechOptions.Load(json, _ => null, validate: false);
        var error = Assert.Throws<FormatException>(() => SpeechOptions.Load(json, _ => null));

        Assert.True(options.HasLiteralKey);
        Assert.Throws<FormatException>(options.Validate);
        Assert.DoesNotContain(Planted, options.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Planted, error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Timeout_is_capped()
    {
        Assert.Throws<FormatException>(() => SpeechOptions.Load($$"""{"timeoutSeconds":{{SpeechOptions.MaxTimeoutSeconds + 1}}}""", _ => null));
        Assert.Equal(SpeechOptions.MaxTimeoutSeconds, SpeechOptions.Load($$"""{"timeoutSeconds":{{SpeechOptions.MaxTimeoutSeconds}}}""", _ => null).TimeoutSeconds);
    }

    [Fact]
    public void Shipped_example_parses_and_holds_no_key()
    {
        var path = Path.Combine(RepoRoot(), "src", "Concessionaire.Llm", "Speech", "speech.example.json");

        var options = SpeechOptions.LoadFile(path);

        Assert.Equal("azure", options.Provider);
        Assert.NotNull(options.ApiKeyEnv);
        Assert.False(options.HasLiteralKey);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Concessionaire.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("No repository root.");
    }
}
