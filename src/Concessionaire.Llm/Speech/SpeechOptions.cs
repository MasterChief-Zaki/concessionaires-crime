using System;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Concessionaire.Llm.Speech;

/// <summary>
/// Which speech provider to use and how to reach it, read from <c>speech.json</c> (never committed) with
/// <c>CONCESSIONAIRE_SPEECH_*</c> environment overrides. <see cref="ApiKeyEnv"/> names an environment variable; the key
/// itself is never stored in the file, and a file that carries one is rejected.
/// </summary>
/// <param name="Provider"><c>azure</c>, <c>piper</c> or <c>none</c>.</param>
/// <param name="Region">Azure region, e.g. <c>westeurope</c>.</param>
/// <param name="ApiKeyEnv">Name of the environment variable that holds the Azure key.</param>
/// <param name="PiperExe">Path of the Piper executable.</param>
/// <param name="PiperVoicesDir">Folder of Piper <c>.onnx</c> voices, named by the cast's voice names.</param>
/// <param name="TimeoutSeconds">Longest wait for one line.</param>
public sealed partial record SpeechOptions(
    string Provider,
    string? Region,
    string? ApiKeyEnv,
    string? PiperExe,
    string? PiperVoicesDir,
    int TimeoutSeconds = 20)
{
    public const string EnvPrefix = "CONCESSIONAIRE_SPEECH_";
    public const string Azure = "azure";
    public const string Piper = "piper";
    public const string None = "none";

    public const int MaxTimeoutSeconds = 300;

    /// <summary>
    /// True when the file carried a literal key (apiKey, key or subscriptionKey). The key itself is never kept;
    /// this flag makes <see cref="Validate"/> fail.
    /// </summary>
    public bool HasLiteralKey { get; init; }

    public TimeSpan Timeout => TimeSpan.FromSeconds(TimeoutSeconds);

    /// <summary>
    /// Reads JSON (provider, region, apiKeyEnv, piperExe, piperVoicesDir, timeoutSeconds), then applies
    /// CONCESSIONAIRE_SPEECH_* overrides (PROVIDER, REGION, API_KEY_ENV, PIPER_EXE, PIPER_VOICES_DIR, TIMEOUT_SECONDS).
    /// Missing JSON means provider <c>none</c>.
    /// </summary>
    public static SpeechOptions Load(string? json, Func<string, string?> getEnvironment, bool validate = true)
    {
        ArgumentNullException.ThrowIfNull(getEnvironment);
        var options = new SpeechOptions(None, null, null, null, null);
        if (!string.IsNullOrWhiteSpace(json))
        {
            FileModel file;
            try
            {
                file = JsonSerializer.Deserialize<FileModel>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true,
                    ReadCommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true,
                }) ?? new FileModel();
            }
            catch (JsonException exception)
            {
                throw new FormatException("speech.json is not valid JSON: " + exception.Message, exception);
            }

            options = options with
            {
                Provider = file.Provider ?? options.Provider,
                Region = file.Region,
                ApiKeyEnv = file.ApiKeyEnv,
                PiperExe = file.PiperExe,
                PiperVoicesDir = file.PiperVoicesDir,
                TimeoutSeconds = file.TimeoutSeconds ?? options.TimeoutSeconds,
                HasLiteralKey = file.ApiKey is not null || file.Key is not null || file.SubscriptionKey is not null,
            };
        }

        string? Env(string name) => getEnvironment(EnvPrefix + name) is { Length: > 0 } value ? value : null;
        options = options with
        {
            Provider = (Env("PROVIDER") ?? options.Provider).Trim().ToLowerInvariant(),
            Region = Env("REGION") ?? options.Region,
            ApiKeyEnv = Env("API_KEY_ENV") ?? options.ApiKeyEnv,
            PiperExe = Env("PIPER_EXE") ?? options.PiperExe,
            PiperVoicesDir = Env("PIPER_VOICES_DIR") ?? options.PiperVoicesDir,
            TimeoutSeconds = Env("TIMEOUT_SECONDS") is { } timeout
                ? int.TryParse(timeout, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds)
                    ? seconds
                    : throw new FormatException($"{EnvPrefix}TIMEOUT_SECONDS must be a whole number.")
                : options.TimeoutSeconds,
        };
        if (validate)
        {
            options.Validate();
        }

        return options;
    }

    /// <summary>Loads from a JSON file if it exists, with process environment overrides.</summary>
    public static SpeechOptions LoadFile(string? path) =>
        Load(path is not null && File.Exists(path) ? File.ReadAllText(path) : null, Environment.GetEnvironmentVariable);

    /// <summary>True when a provider is chosen and has what it needs; the Azure key's presence is checked separately.</summary>
    public bool IsConfigured => Provider switch
    {
        Azure => !string.IsNullOrWhiteSpace(Region) && !string.IsNullOrWhiteSpace(ApiKeyEnv),
        Piper => !string.IsNullOrWhiteSpace(PiperExe) && !string.IsNullOrWhiteSpace(PiperVoicesDir),
        _ => false,
    };

    /// <summary>The key from the environment variable named by <see cref="ApiKeyEnv"/>, or null.</summary>
    public string? ResolveApiKey(Func<string, string?> getEnvironment)
    {
        ArgumentNullException.ThrowIfNull(getEnvironment);
        return string.IsNullOrWhiteSpace(ApiKeyEnv) ? null : getEnvironment(ApiKeyEnv) is { Length: > 0 } key ? key : null;
    }

    public void Validate()
    {
        if (HasLiteralKey)
        {
            throw new FormatException("speech.json must not contain a key. Put the key in an environment variable and name it in apiKeyEnv.");
        }

        if (TimeoutSeconds is < 1 or > MaxTimeoutSeconds)
        {
            throw new FormatException($"Speech timeoutSeconds must be between 1 and {MaxTimeoutSeconds}.");
        }

        switch (Provider)
        {
            case None:
                break;
            case Azure:
                if (string.IsNullOrWhiteSpace(Region) || !RegionPattern().IsMatch(Region))
                {
                    throw new FormatException("Azure speech needs a region such as \"westeurope\".");
                }

                if (string.IsNullOrWhiteSpace(ApiKeyEnv) || !EnvNamePattern().IsMatch(ApiKeyEnv) || KeyLikePattern().IsMatch(ApiKeyEnv))
                {
                    throw new FormatException("Azure speech needs apiKeyEnv: the name of an environment variable holding the key, not the key.");
                }

                break;
            case Piper:
                if (string.IsNullOrWhiteSpace(PiperExe) || string.IsNullOrWhiteSpace(PiperVoicesDir))
                {
                    throw new FormatException("Piper speech needs piperExe and piperVoicesDir.");
                }

                break;
            default:
                throw new FormatException($"Unknown speech provider '{Provider}'; use azure, piper or none.");
        }
    }

    [GeneratedRegex("^[a-z0-9]+$")]
    private static partial Regex RegionPattern();

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]*$")]
    private static partial Regex EnvNamePattern();

    /// <summary>A 32+ character hex or long mixed-case token is a key pasted into the wrong field.</summary>
    [GeneratedRegex("^(?:[0-9a-fA-F]{32,}|(?=.*[0-9])(?=.*[a-z])(?=.*[A-Z])[A-Za-z0-9]{40,})$")]
    private static partial Regex KeyLikePattern();

    private sealed record FileModel
    {
        public string? Provider { get; init; }

        public string? Region { get; init; }

        public string? ApiKeyEnv { get; init; }

        public string? PiperExe { get; init; }

        public string? PiperVoicesDir { get; init; }

        public int? TimeoutSeconds { get; init; }

        public string? ApiKey { get; init; }

        public string? Key { get; init; }

        public string? SubscriptionKey { get; init; }
    }
}
