using System;
using System.Collections.Generic;

namespace Concessionaire.Llm;

/// <summary>Which defaults <see cref="LlmOptions.Load"/> fills in for fields the file leaves out.</summary>
public enum LlmProvider
{
    /// <summary>Any OpenAI-compatible endpoint; local Ollama by default.</summary>
    Generic,

    /// <summary>OpenRouter, with its base URL, key variable and routing defaults.</summary>
    OpenRouter,
}

/// <summary>What a model call is for; each role may name its own model and budget.</summary>
public enum LlmRole
{
    Agents,
    Generation,
    Judge,
    Probe,
}

/// <summary>Per-role settings. A null field keeps the value from the top level of <c>llm.json</c>.</summary>
public sealed record LlmRoleOverrides
{
    public string? Model { get; init; }

    public IReadOnlyList<string>? FallbackModels { get; init; }

    public double? TimeoutSeconds { get; init; }

    public int? MaxTokens { get; init; }

    public string? ReasoningEffort { get; init; }
}

/// <summary>The fixed values of the OpenRouter preset.</summary>
public static class OpenRouterPreset
{
    public const string BaseUrl = "https://openrouter.ai/api/v1";

    public const string ApiKeyEnv = "OPENROUTER_API_KEY";

    public const string Host = "openrouter.ai";

    public const string AppTitle = "Concessionaire's Crime";

    public const string AppUrl = "https://github.com/MasterChief-Zaki/concessionaires-crime";

    /// <summary>Routing privacy for the preset: providers that may train on prompts are excluded.</summary>
    public const string DataCollection = "deny";

    /// <summary>The model every role uses when nothing else is configured: the budget model.</summary>
    public const string DefaultModel = "openai/gpt-6-luna";

    /// <summary>The fallback tried when <see cref="DefaultModel"/> fails.</summary>
    public const string DefaultFallbackModel = "anthropic/claude-haiku-5.5";

    /// <summary>
    /// The built-in settings, the same as <c>llm.openrouter.example.json</c>: every role on the budget model,
    /// so a key from Connect or a paste alone starts Campaign.
    /// </summary>
    public static LlmOptions Defaults() => LlmOptions.Load(
        $$"""
        {
          "provider": "openrouter",
          "model": "{{DefaultModel}}",
          "fallbackModels": ["{{DefaultFallbackModel}}"],
          "timeoutSeconds": 30,
          "maxTokens": 800,
          "roles": {
            "generation": { "maxTokens": 16000, "timeoutSeconds": 180 },
            "judge": { "maxTokens": 1500, "timeoutSeconds": 40 },
            "probe": { "reasoningEffort": "minimal", "timeoutSeconds": 30, "maxTokens": 16 }
          },
          "openRouter": { "dataCollection": "{{DataCollection}}" }
        }
        """,
        _ => null);

    /// <summary>
    /// The options to use: <paramref name="loaded"/> whenever an <c>llm.json</c> was found (it always wins, even
    /// if it names no model). With no file, the built-in <see cref="Defaults"/> when <paramref name="loaded"/>
    /// (the environment's options) names no model and a key is available, otherwise <paramref name="loaded"/>.
    /// </summary>
    public static LlmOptions Choose(bool fileFound, LlmOptions loaded, bool hasKey)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        return !fileFound && hasKey && !loaded.IsConfigured ? Defaults() : loaded;
    }
}
