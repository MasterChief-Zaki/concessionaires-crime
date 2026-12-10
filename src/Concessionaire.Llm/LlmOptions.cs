using System;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace Concessionaire.Llm;

/// <summary>
/// Settings for an OpenAI-compatible endpoint (Ollama, OpenRouter, Vercel AI Gateway and others).
/// <see cref="ApiKeyEnv"/> names an environment variable; the key itself is never stored here.
/// </summary>
public sealed record LlmOptions
{
    public const string EnvPrefix = "CONCESSIONAIRE_LLM_";

    public string BaseUrl { get; init; } = "http://localhost:11434/v1";

    public string Model { get; init; } = string.Empty;

    /// <summary>The name of the environment variable holding the API key; null for keyless local servers.</summary>
    public string? ApiKeyEnv { get; init; }

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);

    public int MaxTokens { get; init; } = 400;

    public double Temperature { get; init; } = 0.7;

    /// <summary>
    /// Reads JSON (baseUrl, model, apiKeyEnv, timeoutSeconds, maxTokens, temperature), then applies
    /// CONCESSIONAIRE_LLM_* environment overrides. Missing JSON means defaults.
    /// </summary>
    public static LlmOptions Load(string? json, Func<string, string?> getEnvironment)
    {
        ArgumentNullException.ThrowIfNull(getEnvironment);
        var options = new LlmOptions();
        if (!string.IsNullOrWhiteSpace(json))
        {
            var file = JsonSerializer.Deserialize<FileModel>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            }) ?? new FileModel();
            options = options with
            {
                BaseUrl = file.BaseUrl ?? options.BaseUrl,
                Model = file.Model ?? options.Model,
                ApiKeyEnv = file.ApiKeyEnv ?? options.ApiKeyEnv,
                Timeout = file.TimeoutSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : options.Timeout,
                MaxTokens = file.MaxTokens ?? options.MaxTokens,
                Temperature = file.Temperature ?? options.Temperature,
            };
        }

        string? Env(string name) => getEnvironment(EnvPrefix + name) is { Length: > 0 } value ? value : null;
        options = options with
        {
            BaseUrl = Env("BASE_URL") ?? options.BaseUrl,
            Model = Env("MODEL") ?? options.Model,
            ApiKeyEnv = Env("API_KEY_ENV") ?? options.ApiKeyEnv,
            Timeout = Env("TIMEOUT_SECONDS") is { } timeout ? TimeSpan.FromSeconds(ParseNumber(timeout, "TIMEOUT_SECONDS")) : options.Timeout,
            MaxTokens = Env("MAX_TOKENS") is { } tokens ? (int)ParseNumber(tokens, "MAX_TOKENS") : options.MaxTokens,
            Temperature = Env("TEMPERATURE") is { } temperature ? ParseNumber(temperature, "TEMPERATURE") : options.Temperature,
        };
        options.Validate();
        return options;
    }

    /// <summary>Loads from a JSON file if it exists, with process environment overrides.</summary>
    public static LlmOptions LoadFile(string? path) =>
        Load(path is not null && File.Exists(path) ? File.ReadAllText(path) : null, Environment.GetEnvironmentVariable);

    /// <summary>True when a model is named, so a network client can be built.</summary>
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Model) && !Model.StartsWith("[PLACEHOLDER", StringComparison.Ordinal);

    public string? ResolveApiKey(Func<string, string?> getEnvironment)
    {
        ArgumentNullException.ThrowIfNull(getEnvironment);
        return string.IsNullOrWhiteSpace(ApiKeyEnv) ? null : getEnvironment(ApiKeyEnv) is { Length: > 0 } key ? key : null;
    }

    public void Validate()
    {
        if (!Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new FormatException("LLM baseUrl must be an absolute http or https URL.");
        }

        if (Timeout <= TimeSpan.Zero || MaxTokens < 1 || Temperature is < 0 or > 2)
        {
            throw new FormatException("LLM timeout and maxTokens must be positive and temperature within 0..2.");
        }
    }

    private static double ParseNumber(string value, string name) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            ? number
            : throw new FormatException($"{EnvPrefix}{name} must be a number.");

    private sealed record FileModel
    {
        public string? BaseUrl { get; init; }

        public string? Model { get; init; }

        public string? ApiKeyEnv { get; init; }

        public double? TimeoutSeconds { get; init; }

        public int? MaxTokens { get; init; }

        public double? Temperature { get; init; }
    }
}
