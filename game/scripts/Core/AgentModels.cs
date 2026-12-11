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
/// offline <see cref="ScriptedChatModel"/> as its fallback; otherwise the game runs offline.
/// Case generation and the model check use <see cref="CreateNetwork"/>, which has no fallback.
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

    /// <summary>The model to drive agents with, and a line saying which it is.</summary>
    public static (IChatModel Model, string Description) Create()
    {
        var (network, description) = CreateNetwork();
        return network is null
            ? (new ScriptedChatModel(), description)
            : (new FallbackChatModel(network, new ScriptedChatModel()), description + ", offline fallback");
    }

    /// <summary>
    /// The configured network model with no offline fallback, or null and the reason when
    /// <c>llm.json</c> is missing, invalid or names no model. <paramref name="adjust"/> may change
    /// the options for one use (a shorter timeout, a larger token budget).
    /// </summary>
    public static (IChatModel? Model, string Description) CreateNetwork(Func<LlmOptions, LlmOptions>? adjust = null)
    {
        NetworkRequests++;
        var path = FindConfig();
        LlmOptions options;
        try
        {
            options = LlmOptions.LoadFile(path);
            if (adjust is not null)
            {
                options = adjust(options);
                options.Validate();
            }
        }
        catch (Exception exception) when (exception is FormatException or System.Text.Json.JsonException or IOException)
        {
            GD.PushWarning($"Ignoring {path}: {exception.Message}");
            return (null, "offline (llm.json is invalid)");
        }

        if (!options.IsConfigured)
        {
            return (null, path is null ? "offline (no llm.json)" : "offline (llm.json names no model)");
        }

        NetworkModelsCreated++;
        return (new TimedChatModel(new OpenAiCompatibleChatModel(Http.Value, options)), $"{options.Model} at {options.BaseUrl}");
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
