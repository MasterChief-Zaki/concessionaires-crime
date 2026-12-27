using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace Concessionaire.Llm;

/// <summary>
/// Settings for an OpenAI-compatible endpoint (Ollama, OpenRouter, Vercel AI Gateway and others).
/// <see cref="ApiKeyEnv"/> names an environment variable; the key itself is never stored here.
/// The property defaults are the generic ones; <see cref="Load"/> fills in the
/// <see cref="OpenRouterPreset"/> for fields an OpenRouter file leaves out.
/// </summary>
public sealed record LlmOptions
{
    public const string EnvPrefix = "CONCESSIONAIRE_LLM_";

    private static readonly string[] ReasoningEfforts = ["xhigh", "high", "medium", "low", "minimal", "none"];

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public LlmProvider Provider { get; init; } = LlmProvider.Generic;

    public string BaseUrl { get; init; } = "http://localhost:11434/v1";

    public string Model { get; init; } = string.Empty;

    /// <summary>Models to try in order when <see cref="Model"/> fails; sent only to OpenRouter.</summary>
    public IReadOnlyList<string> FallbackModels { get; init; } = Array.Empty<string>();

    /// <summary>The name of the environment variable holding the API key; null for keyless local servers.</summary>
    public string? ApiKeyEnv { get; init; }

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);

    public int MaxTokens { get; init; } = 400;

    /// <summary>Sampling temperature; null leaves it out of the request (the OpenRouter default).</summary>
    public double? Temperature { get; init; } = 0.7;

    /// <summary>One of xhigh, high, medium, low, minimal or none; null leaves it out.</summary>
    public string? ReasoningEffort { get; init; }

    /// <summary>OpenRouter routes only to providers that support every parameter sent.</summary>
    public bool RequireParameters { get; init; }

    /// <summary>OpenRouter's <c>provider.data_collection</c>: allow, deny or null to leave it out.</summary>
    public string? DataCollection { get; init; }

    /// <summary>Name the required tool in <c>tool_choice</c> when a request asks for one.</summary>
    public bool ForceToolChoice { get; init; }

    /// <summary>Send the app's referer and title headers to OpenRouter.</summary>
    public bool SendAttribution { get; init; }

    /// <summary>
    /// Ask the model to solve a new case's card puzzles without their keys, and drop those it disagrees with. Off by
    /// default: how often it is right has not been measured.
    /// </summary>
    public bool CheckHands { get; init; }

    public IReadOnlyDictionary<LlmRole, LlmRoleOverrides> Roles { get; init; } = ReadOnlyDictionary<LlmRole, LlmRoleOverrides>.Empty;

    public bool IsOpenRouter => Provider == LlmProvider.OpenRouter;

    /// <summary>True when a model is named, so a network client can be built.</summary>
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Model) && !Model.StartsWith("[PLACEHOLDER", StringComparison.Ordinal);

    /// <summary>
    /// Reads JSON (provider, baseUrl, model, fallbackModels, apiKeyEnv, timeoutSeconds, maxTokens,
    /// temperature, reasoningEffort, checkHands, roles, openRouter), then applies CONCESSIONAIRE_LLM_* environment
    /// overrides, then fills the provider's defaults into fields neither set. Missing JSON means defaults.
    /// </summary>
    public static LlmOptions Load(string? json, Func<string, string?> getEnvironment)
    {
        ArgumentNullException.ThrowIfNull(getEnvironment);
        var file = new FileModel();
        var temperatureIsNull = false;
        if (!string.IsNullOrWhiteSpace(json))
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });
            file = document.RootElement.Deserialize<FileModel>(SerializerOptions) ?? new FileModel();
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in document.RootElement.EnumerateObject())
                {
                    if (string.Equals(property.Name, "temperature", StringComparison.OrdinalIgnoreCase))
                    {
                        temperatureIsNull = property.Value.ValueKind == JsonValueKind.Null;
                    }
                }
            }
        }

        string? Env(string name) => getEnvironment(EnvPrefix + name) is { Length: > 0 } value ? value : null;
        var provider = ParseProvider(Env("PROVIDER") ?? file.Provider);
        var openRouter = provider == LlmProvider.OpenRouter;
        var defaults = new LlmOptions();
        var options = new LlmOptions
        {
            Provider = provider,
            BaseUrl = Env("BASE_URL") ?? file.BaseUrl ?? (openRouter ? OpenRouterPreset.BaseUrl : defaults.BaseUrl),
            Model = Env("MODEL") ?? file.Model ?? defaults.Model,
            FallbackModels = file.FallbackModels ?? defaults.FallbackModels,
            ApiKeyEnv = Env("API_KEY_ENV") ?? file.ApiKeyEnv ?? (openRouter ? OpenRouterPreset.ApiKeyEnv : defaults.ApiKeyEnv),
            Timeout = Env("TIMEOUT_SECONDS") is { } timeout
                ? TimeSpan.FromSeconds(ParseNumber(timeout, "TIMEOUT_SECONDS"))
                : file.TimeoutSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : defaults.Timeout,
            MaxTokens = Env("MAX_TOKENS") is { } tokens ? (int)ParseNumber(tokens, "MAX_TOKENS") : file.MaxTokens ?? defaults.MaxTokens,
            Temperature = Env("TEMPERATURE") is { } temperature
                ? ParseNumber(temperature, "TEMPERATURE")
                : file.Temperature ?? (temperatureIsNull || openRouter ? null : defaults.Temperature),
            ReasoningEffort = file.ReasoningEffort,
            RequireParameters = file.OpenRouter?.RequireParameters ?? openRouter,
            DataCollection = file.OpenRouter?.DataCollection ?? (openRouter ? OpenRouterPreset.DataCollection : null),
            ForceToolChoice = file.OpenRouter?.ForceToolChoice ?? openRouter,
            SendAttribution = file.OpenRouter?.SendAttribution ?? openRouter,
            CheckHands = file.CheckHands ?? defaults.CheckHands,
            Roles = file.Roles is { } roles ? ParseRoles(roles) : defaults.Roles,
        };
        options.Validate();
        return options;
    }

    /// <summary>Loads from a JSON file if it exists, with process environment overrides.</summary>
    public static LlmOptions LoadFile(string? path) =>
        Load(path is not null && File.Exists(path) ? File.ReadAllText(path) : null, Environment.GetEnvironmentVariable);

    /// <summary>These options with the role's non-null overrides applied.</summary>
    public LlmOptions ForRole(LlmRole role) =>
        Roles.TryGetValue(role, out var o) && o is not null
            ? this with
            {
                Model = o.Model ?? Model,
                FallbackModels = o.FallbackModels ?? FallbackModels,
                Timeout = o.TimeoutSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : Timeout,
                MaxTokens = o.MaxTokens ?? MaxTokens,
                ReasoningEffort = o.ReasoningEffort ?? ReasoningEffort,
            }
            : this;

    public string? ResolveApiKey(Func<string, string?> getEnvironment)
    {
        ArgumentNullException.ThrowIfNull(getEnvironment);
        return string.IsNullOrWhiteSpace(ApiKeyEnv) ? null : getEnvironment(ApiKeyEnv) is { Length: > 0 } key ? key : null;
    }

    public void Validate()
    {
        ValidateValues();
        foreach (var role in Roles.Keys)
        {
            ForRole(role).ValidateValues();
        }
    }

    private void ValidateValues()
    {
        if (!Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new FormatException("LLM baseUrl must be an absolute http or https URL.");
        }

        if (Timeout <= TimeSpan.Zero || MaxTokens < 1 || Temperature is < 0 or > 2)
        {
            throw new FormatException("LLM timeout and maxTokens must be positive and temperature within 0..2.");
        }

        if (ReasoningEffort is not null && Array.IndexOf(ReasoningEfforts, ReasoningEffort) < 0)
        {
            throw new FormatException("LLM reasoningEffort must be one of " + string.Join(", ", ReasoningEfforts) + ".");
        }

        if (DataCollection is not null and not "allow" and not "deny")
        {
            throw new FormatException("LLM openRouter.dataCollection must be allow or deny.");
        }

        foreach (var fallback in FallbackModels)
        {
            if (string.IsNullOrWhiteSpace(fallback))
            {
                throw new FormatException("LLM fallbackModels must not contain blank model ids.");
            }
        }
    }

    private static LlmProvider ParseProvider(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        null or "generic" => LlmProvider.Generic,
        "openrouter" => LlmProvider.OpenRouter,
        _ => throw new FormatException("LLM provider must be openrouter or generic."),
    };

    private static ReadOnlyDictionary<LlmRole, LlmRoleOverrides> ParseRoles(Dictionary<string, LlmRoleOverrides?> roles)
    {
        var parsed = new Dictionary<LlmRole, LlmRoleOverrides>();
        foreach (var (name, overrides) in roles)
        {
            var role = name.ToLowerInvariant() switch
            {
                "agents" => LlmRole.Agents,
                "generation" => LlmRole.Generation,
                "judge" => LlmRole.Judge,
                "probe" => LlmRole.Probe,
                _ => throw new FormatException($"LLM roles may be agents, generation, judge or probe, not \"{name}\"."),
            };
            parsed[role] = overrides ?? new LlmRoleOverrides();
        }

        return new ReadOnlyDictionary<LlmRole, LlmRoleOverrides>(parsed);
    }

    private static double ParseNumber(string value, string name) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            ? number
            : throw new FormatException($"{EnvPrefix}{name} must be a number.");

    private sealed record FileModel
    {
        public string? Provider { get; init; }

        public string? BaseUrl { get; init; }

        public string? Model { get; init; }

        public string[]? FallbackModels { get; init; }

        public string? ApiKeyEnv { get; init; }

        public double? TimeoutSeconds { get; init; }

        public int? MaxTokens { get; init; }

        public double? Temperature { get; init; }

        public string? ReasoningEffort { get; init; }

        public bool? CheckHands { get; init; }

        public Dictionary<string, LlmRoleOverrides?>? Roles { get; init; }

        public OpenRouterFileModel? OpenRouter { get; init; }
    }

    private sealed record OpenRouterFileModel
    {
        public bool? RequireParameters { get; init; }

        public string? DataCollection { get; init; }

        public bool? SendAttribution { get; init; }

        public bool? ForceToolChoice { get; init; }
    }
}
