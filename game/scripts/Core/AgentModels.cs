using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;
using Concessionaire.Llm;
using Godot;
using HttpClient = System.Net.Http.HttpClient;

namespace Concessionaire.Game.Core;

/// <summary>
/// Chooses the agents' model. A configured <c>llm.json</c> gives the network model with the
/// offline <see cref="ScriptedChatModel"/> as its fallback. With no <c>llm.json</c> but an OpenRouter key,
/// the built-in budget model (<see cref="OpenRouterPreset.Defaults"/>) is used; with neither, the game runs offline.
/// Case generation and the model check use <see cref="CreateNetwork"/>, which has no fallback. Each
/// use names its <see cref="LlmRole"/>, whose overrides in <c>llm.json</c> apply. An OpenRouter model
/// sends the key <see cref="PlayerKeys"/> resolves; with none, there is no model. A network model tries a call again
/// when it failed in a way that can clear by itself (<see cref="RetryingChatModel"/>).
/// <para>
/// <c>llm.json</c> is looked for first in the user data folder (<c>user://llm.json</c>, on
/// Windows <c>%APPDATA%\Godot\app_userdata\Concessionaire's Crime\llm.json</c>), then next to the
/// game executable. Copy <c>src/Concessionaire.Llm/llm.example.json</c> and name a model; the
/// file holds no API key, only the name of the environment variable that does. It is never
/// committed. <c>CONCESSIONAIRE_LLM_*</c> environment variables override it.
/// </para>
/// </summary>
public static class AgentModels
{
    public const string FileName = "llm.json";

    private static readonly Lazy<HttpClient> Http = new(() => new HttpClient { Timeout = Timeout.InfiniteTimeSpan });

    /// <summary>How many times a network model was asked for (a test drive of the offline Tutorial asserts none).</summary>
    public static int NetworkRequests { get; private set; }

    /// <summary>How many HTTP models were built (a test drive of the offline Tutorial asserts none).</summary>
    public static int NetworkModelsCreated { get; private set; }

    /// <summary>The client every network model and the account check share.</summary>
    internal static HttpClient SharedHttp => Http.Value;

    /// <summary>The model to drive agents with, for <paramref name="role"/>, and a line saying which it is.</summary>
    public static (IChatModel Model, string Description) Create(LlmRole role = LlmRole.Agents)
    {
        var (network, description) = CreateNetwork(role);
        return network is null
            ? (new ScriptedChatModel(), description)
            : (new FallbackChatModel(network, new ScriptedChatModel(), failed: LogFallback), description + ", offline fallback");
    }

    /// <summary>
    /// The configured network model for <paramref name="role"/> with no offline fallback, or null and the
    /// reason when <c>llm.json</c> is missing, invalid or names no model, or OpenRouter has no key.
    /// The role's options apply first, then <paramref name="adjust"/>, which may change them for one use
    /// (a shorter timeout, a larger token budget).
    /// </summary>
    public static (IChatModel? Model, string Description) CreateNetwork(LlmRole role, Func<LlmOptions, LlmOptions>? adjust = null)
    {
        var built = Build(role, adjust);
        return (built.Model, built.Description);
    }

    /// <summary>
    /// The options from <c>llm.json</c> and the <c>CONCESSIONAIRE_LLM_*</c> environment, or null (with a
    /// warning) when the file is invalid. With no file, the built-in OpenRouter budget model when a key is
    /// available, otherwise the environment's options, which may name no model.
    /// </summary>
    public static LlmOptions? LoadOptions() => LoadOptions(out _);

    /// <summary>
    /// True when an <c>llm.json</c> was found and it names another provider than OpenRouter, so a
    /// player's OpenRouter key is not used (an invalid file is not counted).
    /// </summary>
    public static bool ConfigUsesAnotherProvider() =>
        LoadOptions(out var path) is { IsOpenRouter: false } && path is not null;

    /// <summary>As <see cref="CreateNetwork"/>, with what the model check needs to explain a failure.</summary>
    internal static NetworkModel Build(LlmRole role, Func<LlmOptions, LlmOptions>? adjust) => Build(role, adjust, create: true);

    /// <summary>
    /// What <see cref="Build(LlmRole, Func{LlmOptions, LlmOptions}?)"/> would find for <paramref name="role"/> now, without building a model or
    /// counting a request: the role's options and whether the fix is an OpenRouter key. <c>Model</c> is null.
    /// </summary>
    internal static NetworkModel Inspect(LlmRole role) => Build(role, null, create: false);

    private static NetworkModel Build(LlmRole role, Func<LlmOptions, LlmOptions>? adjust, bool create)
    {
        if (create)
        {
            NetworkRequests++;
        }

        if (LoadOptions(out var path) is not { } loaded)
        {
            return new NetworkModel(null, "offline (llm.json is invalid)", false, null, null);
        }

        LlmOptions options;
        try
        {
            options = loaded.ForRole(role);
            if (adjust is not null)
            {
                options = adjust(options);
            }

            options.Validate();
        }
        catch (FormatException exception)
        {
            GD.PushWarning($"Ignoring {path ?? FileName}: {exception.Message}");
            return new NetworkModel(null, "offline (llm.json is invalid)", false, loaded, null);
        }

        if (!options.IsConfigured)
        {
            // With no file at all, Campaign's way in is an OpenRouter key: say so, rather than "no model".
            return path is null
                ? new NetworkModel(null, "offline (no llm.json, no key)", true, options, null)
                : new NetworkModel(null, "offline (llm.json names no model)", false, options, null);
        }

        var key = PlayerKeys.Resolve(options);
        if (options.IsOpenRouter && key is null)
        {
            return new NetworkModel(null, "offline (no key)", true, options, null);
        }

        if (!create)
        {
            return new NetworkModel(null, "not built", false, options, key);
        }

        NetworkModelsCreated++;
        var description = $"{role} model {options.Model} at {options.BaseUrl}" + (key is null ? string.Empty : $", {key}");
        // An OpenRouter model asks for the player's key on every call, so a key changed or forgotten in
        // Options (from the pause card, say) applies at once; any other model keeps the environment key.
        var client = options.IsOpenRouter
            ? new OpenAiCompatibleChatModel(Http.Value, options, () => PlayerKeys.Resolve(options))
            : new OpenAiCompatibleChatModel(Http.Value, options, key);
        // Retries sit inside the player's notices (a failure is only reported once retrying gave up) and outside the
        // timing log (each attempt is logged). The role's timeout bounds the whole call, retries included.
        var model = new RetryingChatModel(new TimedChatModel(client), options.Timeout, retrying: LogRetry);
        return new NetworkModel(model, description, false, options, key);
    }

    private static LlmOptions? LoadOptions(out string? path)
    {
        path = FindConfig();
        try
        {
            var loaded = LlmOptions.LoadFile(path);
            // No llm.json: a key from Connect, a paste, a stored copy or the environment alone is enough,
            // and the built-in budget model is used. A file always wins.
            return OpenRouterPreset.Choose(
                path is not null,
                loaded,
                path is null && PlayerKeys.Resolve(OpenRouterPreset.Defaults()) is not null);
        }
        catch (Exception exception) when (exception is FormatException or System.Text.Json.JsonException or IOException)
        {
            GD.PushWarning($"Ignoring {path ?? "the CONCESSIONAIRE_LLM_* settings"}: {exception.Message}");
            return null;
        }
    }

    private static string? FindConfig()
    {
        var candidates = new[]
        {
            ProjectSettings.GlobalizePath("user://" + FileName),
            Path.Combine(Path.GetDirectoryName(OS.GetExecutablePath()) ?? string.Empty, FileName),
        };
        return Array.Find(candidates, File.Exists);
    }

    /// <summary>
    /// A network model for one role, or null with the reason. <c>NoKey</c> is true when the way to fix it
    /// is an OpenRouter key; <c>Options</c> are the role's (null when the file is invalid), and <c>Key</c>
    /// the key the model sends, which prints masked.
    /// </summary>
    internal sealed record NetworkModel(IChatModel? Model, string Description, bool NoKey, LlmOptions? Options, ResolvedKey? Key);

    private static void LogFallback(ChatModelException failure, bool gaveUp)
    {
        if (!gaveUp)
        {
            GD.Print($"[agents] the model failed ({failure.Kind}); this turn uses the scripted fallback.");
            return;
        }

        var message = $"[agents] the model failed {failure.Kind} too often; the agents now use the scripted fallback for the rest of the run.";
        GD.Print(message);
        GD.PushWarning(message);
    }

    private static void LogRetry(ChatModelException failure, int attempt, TimeSpan wait) =>
        GD.Print($"[agents] {failure.Kind} on attempt {attempt}/{RetryingChatModel.MaxAttempts}; trying again in {wait.TotalSeconds:0.#} s");

    /// <summary>Logs how long each network model call takes.</summary>
    private sealed class TimedChatModel(IChatModel inner) : IChatModel
    {
        public async Task<ChatResult> CompleteAsync(ChatRequest request, CancellationToken cancellationToken)
        {
            var clock = Stopwatch.StartNew();
            try
            {
                var result = await inner.CompleteAsync(request, cancellationToken);
                var tools = string.Join(",", Array.ConvertAll([.. result.ToolCalls], call => call.Name));
                GD.Print($"[agents] {request.Turn?.AgentId ?? "summary"}: {clock.ElapsedMilliseconds} ms, " +
                    $"{result.Usage.PromptTokens}+{result.Usage.CompletionTokens} tokens, tools [{tools}]");
                return result;
            }
            catch (ChatModelException exception)
            {
                GD.Print($"[agents] {request.Turn?.AgentId ?? "summary"}: failed after {clock.ElapsedMilliseconds} ms: {exception.Message}");
                throw;
            }
        }
    }
}
