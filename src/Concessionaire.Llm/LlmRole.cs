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
}
