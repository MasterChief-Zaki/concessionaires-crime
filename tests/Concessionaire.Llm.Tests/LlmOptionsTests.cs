using System;
using System.Collections.Generic;
using Xunit;

namespace Concessionaire.Llm.Tests;

public class LlmOptionsTests
{
    private const string _json = """
        {
          // comment
          "baseUrl": "https://router.test/v1",
          "model": "test-model",
          "apiKeyEnv": "TEST_KEY_VAR",
          "timeoutSeconds": 12.5,
          "maxTokens": 200,
          "temperature": 0.3,
        }
        """;

    [Fact]
    public void DefaultsTargetLocalOllamaWithoutAModel()
    {
        var options = LlmOptions.Load(null, _ => null);

        Assert.Equal("http://localhost:11434/v1", options.BaseUrl);
        Assert.False(options.IsConfigured);
        Assert.Null(options.ResolveApiKey(_ => "x"));
    }

    [Fact]
    public void LoadsJson()
    {
        var options = LlmOptions.Load(_json, _ => null);

        Assert.Equal(
            new LlmOptions
            {
                BaseUrl = "https://router.test/v1",
                Model = "test-model",
                ApiKeyEnv = "TEST_KEY_VAR",
                Timeout = TimeSpan.FromSeconds(12.5),
                MaxTokens = 200,
                Temperature = 0.3,
            },
            options);
        Assert.True(options.IsConfigured);
        Assert.Equal("test-secret", options.ResolveApiKey(n => n == "TEST_KEY_VAR" ? "test-secret" : null));
    }

    [Fact]
    public void EnvironmentOverridesJson()
    {
        var env = new Dictionary<string, string>
        {
            ["CONCESSIONAIRE_LLM_BASE_URL"] = "http://localhost:1234/v1",
            ["CONCESSIONAIRE_LLM_MODEL"] = "other-model",
            ["CONCESSIONAIRE_LLM_API_KEY_ENV"] = "OTHER_VAR",
            ["CONCESSIONAIRE_LLM_TIMEOUT_SECONDS"] = "3",
            ["CONCESSIONAIRE_LLM_MAX_TOKENS"] = "50",
            ["CONCESSIONAIRE_LLM_TEMPERATURE"] = "1.5",
        };

        var options = LlmOptions.Load(_json, name => env.GetValueOrDefault(name));

        Assert.Equal("http://localhost:1234/v1", options.BaseUrl);
        Assert.Equal("other-model", options.Model);
        Assert.Equal("OTHER_VAR", options.ApiKeyEnv);
        Assert.Equal(TimeSpan.FromSeconds(3), options.Timeout);
        Assert.Equal(50, options.MaxTokens);
        Assert.Equal(1.5, options.Temperature);
    }

    [Fact]
    public void PlaceholderModelsAreNotConfigured()
    {
        Assert.False(LlmOptions.Load("""{"model":"[PLACEHOLDER model id]"}""", _ => null).IsConfigured);
    }

    [Theory]
    [InlineData("""{"baseUrl":"ftp://x"}""")]
    [InlineData("""{"baseUrl":"relative/path"}""")]
    [InlineData("""{"timeoutSeconds":0}""")]
    [InlineData("""{"maxTokens":0}""")]
    [InlineData("""{"temperature":3}""")]
    public void RejectsInvalidValues(string json)
    {
        Assert.Throws<FormatException>(() => LlmOptions.Load(json, _ => null));
    }

    [Fact]
    public void RejectsNonNumericOverrides()
    {
        Assert.Throws<FormatException>(() =>
            LlmOptions.Load(null, n => n == "CONCESSIONAIRE_LLM_MAX_TOKENS" ? "many" : null));
    }
}
