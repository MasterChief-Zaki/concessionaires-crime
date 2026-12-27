using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace Concessionaire.Llm.Tests;

public class LlmOptionsTests
{
    private const string Json = """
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
    public void HandsAreCheckedOnlyWhenTheFileSaysSo()
    {
        Assert.False(LlmOptions.Load("{}", _ => null).CheckHands);
        Assert.True(LlmOptions.Load("""{"checkHands":true}""", _ => null).ForRole(LlmRole.Generation).CheckHands);
    }

    [Fact]
    public void LoadsJson()
    {
        var options = LlmOptions.Load(Json, _ => null);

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

        var options = LlmOptions.Load(Json, name => env.GetValueOrDefault(name));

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

    [Fact]
    public void OpenRouterPresetFillsBaseUrlKeyEnvAndRouting()
    {
        var o = LlmOptions.Load("""{"provider":"openrouter","model":"openai/gpt-6-luna"}""", _ => null);

        Assert.Equal("https://openrouter.ai/api/v1", o.BaseUrl);
        Assert.Equal("OPENROUTER_API_KEY", o.ApiKeyEnv);
        Assert.True(o.RequireParameters);
        Assert.True(o.SendAttribution);
        Assert.True(o.ForceToolChoice);
        Assert.Equal("deny", o.DataCollection);
        Assert.True(o.IsOpenRouter);
        Assert.Equal(LlmProvider.OpenRouter, o.Provider);
    }

    [Fact]
    public void OpenRouterPresetOmitsTemperature() =>
        Assert.Null(LlmOptions.Load("""{"provider":"openrouter","model":"m"}""", _ => null).Temperature);

    [Fact]
    public void GenericKeepsTheOldDefaults()
    {
        var o = LlmOptions.Load("""{"model":"m"}""", _ => null);

        Assert.Equal(LlmProvider.Generic, o.Provider);
        Assert.False(o.IsOpenRouter);
        Assert.Equal("http://localhost:11434/v1", o.BaseUrl);
        Assert.Null(o.ApiKeyEnv);
        Assert.Equal(0.7, o.Temperature);
        Assert.False(o.RequireParameters);
        Assert.False(o.SendAttribution);
        Assert.False(o.ForceToolChoice);
        Assert.Null(o.DataCollection);
        Assert.Null(o.ReasoningEffort);
        Assert.Empty(o.FallbackModels);
        Assert.Empty(o.Roles);
        Assert.Equal(new LlmOptions { Model = "m" }, o);
    }

    [Fact]
    public void GenericTemperatureCanBeOmittedWithNull() =>
        Assert.Null(LlmOptions.Load("""{"model":"m","temperature":null}""", _ => null).Temperature);

    [Fact]
    public void ExplicitValuesBeatThePreset()
    {
        var o = LlmOptions.Load(
            """
            {"provider":"openrouter","model":"m","baseUrl":"https://proxy.test/v1","apiKeyEnv":"TEST_KEY_VAR","temperature":0.3,
             "openRouter":{"requireParameters":false,"dataCollection":"allow","sendAttribution":false,"forceToolChoice":false}}
            """,
            _ => null);

        Assert.Equal("https://proxy.test/v1", o.BaseUrl);
        Assert.Equal("TEST_KEY_VAR", o.ApiKeyEnv);
        Assert.Equal(0.3, o.Temperature);
        Assert.False(o.RequireParameters);
        Assert.Equal("allow", o.DataCollection);
        Assert.False(o.SendAttribution);
        Assert.False(o.ForceToolChoice);
    }

    [Fact]
    public void ForRoleMergesOverridesOverTheBase()
    {
        var o = LlmOptions.Load(
            """
            {"provider":"openrouter","model":"a","fallbackModels":["b"],"maxTokens":400,
             "roles":{"generation":{"model":"g","fallbackModels":["h"],"maxTokens":16000,"timeoutSeconds":180}}}
            """,
            _ => null);

        var g = o.ForRole(LlmRole.Generation);
        Assert.Equal(("g", 16000, TimeSpan.FromSeconds(180)), (g.Model, g.MaxTokens, g.Timeout));
        Assert.Equal(["h"], g.FallbackModels);
        var j = o.ForRole(LlmRole.Judge);
        Assert.Equal(("a", 400), (j.Model, j.MaxTokens));
        Assert.Equal(["b"], j.FallbackModels);
    }

    [Fact]
    public void ForRoleKeepsTheBaseReasoningUnlessOverridden()
    {
        var o = LlmOptions.Load(
            """{"provider":"openrouter","model":"a","reasoningEffort":"low","roles":{"probe":{"reasoningEffort":"minimal"}}}""",
            _ => null);

        Assert.Equal("minimal", o.ForRole(LlmRole.Probe).ReasoningEffort);
        Assert.Equal("low", o.ForRole(LlmRole.Agents).ReasoningEffort);
    }

    [Fact]
    public void ShippedTemplatesLoadAndHoldNoKey()
    {
        var folder = TemplateFolder();
        var files = Directory.GetFiles(folder, "llm*.example.json");
        Assert.True(files.Length >= 3, "expected the generic, OpenRouter and free templates");
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("sk-or-", text);
            Assert.DoesNotContain("\"apiKey\"", text, StringComparison.OrdinalIgnoreCase);
            var options = LlmOptions.Load(text, _ => null);
            Assert.NotNull(options);
        }
    }

    [Fact]
    public void FreeTemplateListsOnlyFreeModelsAndAllowsDataCollection()
    {
        var options = LoadTemplate("llm.openrouter-free.example.json");

        Assert.True(options.IsOpenRouter);
        Assert.Equal("allow", options.DataCollection);
        foreach (var role in Enum.GetValues<LlmRole>())
        {
            var forRole = options.ForRole(role);
            Assert.All(forRole.FallbackModels.Prepend(forRole.Model), id => Assert.EndsWith(":free", id, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void FreeTemplateLeavesRoomForReasoningTokens()
    {
        // A live run on the free models spent up to 774 reasoning tokens on one suspect turn and 1321 tokens on one verdict.
        var options = LoadTemplate("llm.openrouter-free.example.json");

        Assert.True(options.ForRole(LlmRole.Agents).MaxTokens >= 2000);
        Assert.True(options.ForRole(LlmRole.Judge).MaxTokens >= 2500);
    }

    [Fact]
    public void OpenRouterTemplateUsesTheBudgetModelAndDeniesDataCollection()
    {
        var options = LoadTemplate("llm.openrouter.example.json");

        Assert.Equal("openai/gpt-6-luna", options.Model);
        Assert.Equal("deny", options.DataCollection);
        Assert.Equal(16000, options.ForRole(LlmRole.Generation).MaxTokens);
        Assert.Equal(TimeSpan.FromSeconds(180), options.ForRole(LlmRole.Generation).Timeout);
        Assert.Null(options.ForRole(LlmRole.Probe).ReasoningEffort);
        Assert.Null(options.Temperature);
    }

    private static LlmOptions LoadTemplate(string name) =>
        LlmOptions.Load(File.ReadAllText(Path.Combine(TemplateFolder(), name)), _ => null);

    private static string TemplateFolder()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "src", "Concessionaire.Llm");
            if (File.Exists(Path.Combine(candidate, "llm.example.json")))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("src/Concessionaire.Llm was not found above the test output.");
    }

    [Fact]
    public void DefaultsMatchTheShippedTemplate()
    {
        var template = LoadTemplate("llm.openrouter.example.json");
        var defaults = OpenRouterPreset.Defaults();

        Assert.Equal((template.BaseUrl, template.ApiKeyEnv, template.DataCollection), (defaults.BaseUrl, defaults.ApiKeyEnv, defaults.DataCollection));
        Assert.Equal((template.RequireParameters, template.ForceToolChoice, template.SendAttribution), (defaults.RequireParameters, defaults.ForceToolChoice, defaults.SendAttribution));
        Assert.Equal(template.Temperature, defaults.Temperature);
        foreach (var role in Enum.GetValues<LlmRole>())
        {
            var (expected, actual) = (template.ForRole(role), defaults.ForRole(role));
            Assert.Equal((expected.Model, expected.MaxTokens, expected.Timeout, expected.ReasoningEffort), (actual.Model, actual.MaxTokens, actual.Timeout, actual.ReasoningEffort));
            Assert.Equal(expected.FallbackModels, actual.FallbackModels);
        }
    }

    [Fact]
    public void DefaultsAreConfiguredAndOpenRouter()
    {
        var defaults = OpenRouterPreset.Defaults();

        Assert.True(defaults.IsConfigured);
        Assert.True(defaults.IsOpenRouter);
        Assert.Equal("openai/gpt-6-luna", defaults.Model);
        Assert.All(Enum.GetValues<LlmRole>(), role => Assert.Equal("openai/gpt-6-luna", defaults.ForRole(role).Model));
        defaults.Validate();
    }

    [Theory]
    [InlineData(false, true, true, true)]
    [InlineData(false, false, true, false)]
    [InlineData(false, true, false, false)]
    [InlineData(false, false, false, false)]
    [InlineData(true, true, true, false)]
    [InlineData(true, false, true, false)]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, false, false)]
    public void TheFileAlwaysWinsAndTheDefaultsNeedNoFileAndAKey(bool fileFound, bool hasKey, bool loadedNamesNoModel, bool expectDefaults)
    {
        var loaded = loadedNamesNoModel ? new LlmOptions() : new LlmOptions { Model = "local-model" };

        var chosen = OpenRouterPreset.Choose(fileFound, loaded, hasKey);

        Assert.Equal(expectDefaults, chosen.IsOpenRouter);
        if (expectDefaults)
        {
            Assert.Equal("openai/gpt-6-luna", chosen.Model);
        }
        else
        {
            Assert.Same(loaded, chosen);
        }
    }

    [Theory]
    [InlineData("""{"reasoningEffort":"loud"}""")]
    [InlineData("""{"fallbackModels":[""]}""")]
    [InlineData("""{"openRouter":{"dataCollection":"maybe"}}""")]
    [InlineData("""{"roles":{"cook":{}}}""")]
    [InlineData("""{"provider":"elsewhere"}""")]
    [InlineData("""{"roles":{"judge":{"maxTokens":0}}}""")]
    [InlineData("""{"roles":{"judge":{"reasoningEffort":"loud"}}}""")]
    [InlineData("""{"roles":{"judge":{"fallbackModels":[" "]}}}""")]
    public void RejectsInvalidOpenRouterValues(string json) =>
        Assert.Throws<FormatException>(() => LlmOptions.Load(json, _ => null));

    [Fact]
    public void ProviderEnvironmentOverrideSwitchesToThePreset()
    {
        var o = LlmOptions.Load("""{"model":"m"}""", n => n == "CONCESSIONAIRE_LLM_PROVIDER" ? "openrouter" : null);

        Assert.True(o.IsOpenRouter);
        Assert.Equal("https://openrouter.ai/api/v1", o.BaseUrl);
        Assert.Null(o.Temperature);
        Assert.False(LlmOptions.Load("""{"provider":"openrouter"}""", n => n == "CONCESSIONAIRE_LLM_PROVIDER" ? "generic" : null).IsOpenRouter);
        Assert.Throws<FormatException>(() => LlmOptions.Load(null, n => n == "CONCESSIONAIRE_LLM_PROVIDER" ? "other" : null));
    }
}
