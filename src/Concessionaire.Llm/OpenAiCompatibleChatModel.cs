using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;

namespace Concessionaire.Llm;

/// <summary>
/// An <see cref="IChatModel"/> over the OpenAI-compatible <c>/chat/completions</c> API with tools.
/// Works with Ollama locally and with routers such as OpenRouter or Vercel AI Gateway.
/// </summary>
public sealed class OpenAiCompatibleChatModel : IChatModel
{
    private readonly HttpClient _http;
    private readonly LlmOptions _options;
    private readonly Func<ResolvedKey?> _key;
    private readonly bool _keyRequired;
    private readonly Uri _endpoint;

    /// <summary>Reads the key from the environment variable named in the options, as before player keys.</summary>
    public OpenAiCompatibleChatModel(HttpClient http, LlmOptions options, Func<string, string?>? getEnvironment = null)
        : this(http, options, options is null ? null : ApiKeyResolver.Resolve(options, getEnvironment ?? Environment.GetEnvironmentVariable, null, null))
    {
    }

    /// <summary>
    /// Sends <paramref name="key"/>, or no key when null. A key that did not come from the environment
    /// variable is only ever sent to https://openrouter.ai; any other endpoint refuses every call.
    /// </summary>
    public OpenAiCompatibleChatModel(HttpClient http, LlmOptions options, ResolvedKey? key)
        : this(http, options, () => key, keyRequired: false)
    {
    }

    /// <summary>
    /// Asks <paramref name="keySource"/> for the key on every call, so a key changed or forgotten in
    /// Options applies to the next call. When it gives none, the call fails as
    /// <see cref="ChatErrorKind.Unauthorized"/> before any request is built. A key that did not come
    /// from the environment variable is only ever sent to https://openrouter.ai.
    /// </summary>
    public OpenAiCompatibleChatModel(HttpClient http, LlmOptions options, Func<ResolvedKey?> keySource)
        : this(http, options, keySource, keyRequired: true)
    {
    }

    private OpenAiCompatibleChatModel(HttpClient http, LlmOptions options, Func<ResolvedKey?> keySource, bool keyRequired)
    {
        _key = keySource ?? throw new ArgumentNullException(nameof(keySource));
        _keyRequired = keyRequired;
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _options.Validate();
        if (!_options.IsConfigured)
        {
            throw new ArgumentException("Name a model in the LLM options.", nameof(options));
        }

        _endpoint = new Uri(_options.BaseUrl.TrimEnd('/') + "/chat/completions");
    }

    public async Task<ChatResult> CompleteAsync(ChatRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var key = _key();
        if (key is null && _keyRequired)
        {
            throw new ChatModelException(
                ChatErrorKind.Unauthorized,
                $"There is no key for {_options.BaseUrl}: connect or paste one in Options, or set {_options.ApiKeyEnv ?? OpenRouterPreset.ApiKeyEnv}.");
        }

        if (key is not null && key.Source != KeySource.Environment && !IsOpenRouterHost(_endpoint))
        {
            // Checked before anything is built, so the player's key never leaves for another host.
            throw new ChatModelException(
                ChatErrorKind.BadRequest,
                $"A key from Options or the saved key is only sent to https://{OpenRouterPreset.Host}; set baseUrl to {OpenRouterPreset.BaseUrl}, or put the key in the {_options.ApiKeyEnv ?? OpenRouterPreset.ApiKeyEnv} environment variable.");
        }

        var apiKey = key?.Value;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.Timeout);
        using var message = new HttpRequestMessage(HttpMethod.Post, _endpoint)
        {
            Content = new StringContent(BuildRequestJson(request, _options), Encoding.UTF8, "application/json"),
        };
        if (apiKey is not null)
        {
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }

        if (_options.IsOpenRouter && _options.SendAttribution)
        {
            // Per request, never on the HttpClient: it is shared by options for other endpoints.
            message.Headers.TryAddWithoutValidation("HTTP-Referer", OpenRouterPreset.AppUrl);
            message.Headers.TryAddWithoutValidation("X-OpenRouter-Title", OpenRouterPreset.AppTitle);
            message.Headers.TryAddWithoutValidation("X-Title", OpenRouterPreset.AppTitle);
        }

        string body;
        HttpStatusCode status;
        TimeSpan? retryAfter;
        try
        {
            using var response = await _http.SendAsync(message, timeout.Token).ConfigureAwait(false);
            status = response.StatusCode;
            retryAfter = OpenRouterErrors.RetryAfter(response.Headers);
            body = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ChatModelException(ChatErrorKind.Timeout, $"The model did not answer within {_options.Timeout.TotalSeconds:0.#} s.", null, Safe(exception, apiKey));
        }
        catch (HttpRequestException exception)
        {
            throw new ChatModelException(ChatErrorKind.Network, OpenRouterErrors.Redact("Could not reach the model endpoint: " + exception.Message, apiKey), null, Safe(exception, apiKey));
        }

        if ((int)status is < 200 or > 299)
        {
            var (kind, detail) = OpenRouterErrors.Classify((int)status, body, apiKey);
            throw new ChatModelException(kind, $"The model endpoint returned {(int)status}: {detail}", (int)status, null, retryAfter);
        }

        // OpenRouter may report a failure after the headers went out: a 200 whose body is an error.
        if (OpenRouterErrors.InOkBody(body, apiKey) is { } error)
        {
            throw new ChatModelException(error.Kind, $"The model endpoint returned error {error.Code} in a 200 response: {error.Detail}", error.Code, null, retryAfter);
        }

        return ParseResponse(body, apiKey);
    }

    private static bool IsOpenRouterHost(Uri endpoint) =>
        endpoint.Scheme == Uri.UriSchemeHttps
        && string.Equals(endpoint.IdnHost, OpenRouterPreset.Host, StringComparison.OrdinalIgnoreCase)
        && endpoint.IsDefaultPort
        && string.IsNullOrEmpty(endpoint.UserInfo);

    /// <summary>Serialises a request in the OpenAI chat completions shape.</summary>
    public static string BuildRequestJson(ChatRequest request, LlmOptions options)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(options);
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream))
        {
            w.WriteStartObject();
            w.WriteString("model", options.Model);
            w.WriteStartArray("messages");
            foreach (var m in request.Messages)
            {
                WriteMessage(w, m);
            }

            w.WriteEndArray();
            if (request.Tools.Count > 0)
            {
                w.WriteStartArray("tools");
                foreach (var tool in request.Tools)
                {
                    w.WriteStartObject();
                    w.WriteString("type", "function");
                    w.WriteStartObject("function");
                    w.WriteString("name", tool.Name);
                    w.WriteString("description", tool.Description);
                    w.WritePropertyName("parameters");
                    using (var schema = JsonDocument.Parse(tool.ParametersJsonSchema))
                    {
                        schema.RootElement.WriteTo(w);
                    }

                    w.WriteEndObject();
                    w.WriteEndObject();
                }

                w.WriteEndArray();
                if (options.ForceToolChoice && request.RequiredTool is { } required && request.Tools.Any(t => t.Name == required))
                {
                    w.WriteStartObject("tool_choice");
                    w.WriteString("type", "function");
                    w.WriteStartObject("function");
                    w.WriteString("name", required);
                    w.WriteEndObject();
                    w.WriteEndObject();
                }
                else
                {
                    w.WriteString("tool_choice", "auto");
                }
            }

            w.WriteNumber("max_tokens", options.MaxTokens);
            if (options.Temperature is { } temperature)
            {
                w.WriteNumber("temperature", temperature);
            }

            if (options.ReasoningEffort is { } effort)
            {
                w.WriteString("reasoning_effort", effort);
            }

            if (options.IsOpenRouter)
            {
                WriteOpenRouterRouting(w, options);
            }

            w.WriteBoolean("stream", false);
            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteOpenRouterRouting(Utf8JsonWriter w, LlmOptions options)
    {
        if (options.FallbackModels.Count > 0)
        {
            w.WriteStartArray("models");
            w.WriteStringValue(options.Model);
            foreach (var fallback in options.FallbackModels)
            {
                w.WriteStringValue(fallback);
            }

            w.WriteEndArray();
        }

        if (options.RequireParameters || options.DataCollection is not null)
        {
            w.WriteStartObject("provider");
            if (options.RequireParameters)
            {
                w.WriteBoolean("require_parameters", true);
            }

            if (options.DataCollection is { } dataCollection)
            {
                w.WriteString("data_collection", dataCollection);
            }

            w.WriteEndObject();
        }
    }

    /// <summary>Parses the first choice of a chat completions response.</summary>
    public static ChatResult ParseResponse(string body) => ParseResponse(body, null);

    /// <summary>Parses a response; <paramref name="key"/> is removed from any body quoted in an error.</summary>
    private static ChatResult ParseResponse(string body, string? key)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            // A cold start can answer 200 with nothing but whitespace: the caller may retry.
            throw new ChatModelException(ChatErrorKind.Server, "The model response was empty.");
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
            {
                // A cold start or a provider failing after the headers: the caller may retry.
                throw new ChatModelException(ChatErrorKind.Server, "The model response has no choices: " + Detail(body, key));
            }

            var choice = choices[0];
            var message = choice.GetProperty("message");
            var content = message.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
            var calls = new List<ToolCall>();
            if (message.TryGetProperty("tool_calls", out var toolCalls) && toolCalls.ValueKind == JsonValueKind.Array)
            {
                var index = 0;
                foreach (var call in toolCalls.EnumerateArray())
                {
                    var function = call.GetProperty("function");
                    var id = call.TryGetProperty("id", out var i) && i.ValueKind == JsonValueKind.String ? i.GetString()! : $"call_{index}";
                    var arguments = function.TryGetProperty("arguments", out var a)
                        ? a.ValueKind == JsonValueKind.String ? a.GetString() ?? "{}" : a.GetRawText()
                        : "{}";
                    calls.Add(new ToolCall(id, function.GetProperty("name").GetString() ?? string.Empty, arguments));
                    index++;
                }
            }

            var stop = (choice.TryGetProperty("finish_reason", out var f) && f.ValueKind == JsonValueKind.String ? f.GetString() : null) switch
            {
                "stop" => StopReason.Stop,
                "tool_calls" or "function_call" => StopReason.ToolCalls,
                "length" => StopReason.Length,
                "content_filter" => StopReason.ContentFilter,
                _ => calls.Count > 0 ? StopReason.ToolCalls : StopReason.Other,
            };
            return new ChatResult(
                new ChatMessage(ChatRole.Assistant, content, calls.Count > 0 ? calls : null),
                ParseUsage(root),
                stop);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new ChatModelException(ChatErrorKind.BadResponse, "The model response was malformed: " + Detail(body, key), null, exception);
        }
    }

    private static void WriteMessage(Utf8JsonWriter w, ChatMessage m)
    {
        w.WriteStartObject();
        w.WriteString("role", m.Role switch
        {
            ChatRole.System => "system",
            ChatRole.User => "user",
            ChatRole.Assistant => "assistant",
            _ => "tool",
        });
        if (m.Content is null)
        {
            w.WriteNull("content");
        }
        else
        {
            w.WriteString("content", m.Content);
        }

        if (m.ToolCalls is { Count: > 0 } calls)
        {
            w.WriteStartArray("tool_calls");
            foreach (var call in calls)
            {
                w.WriteStartObject();
                w.WriteString("id", call.Id);
                w.WriteString("type", "function");
                w.WriteStartObject("function");
                w.WriteString("name", call.Name);
                w.WriteString("arguments", call.ArgumentsJson);
                w.WriteEndObject();
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        if (m.ToolCallId is not null)
        {
            w.WriteString("tool_call_id", m.ToolCallId);
        }

        w.WriteEndObject();
    }

    private static ChatUsage ParseUsage(JsonElement root)
    {
        if (!root.TryGetProperty("usage", out var usage) || usage.ValueKind != JsonValueKind.Object)
        {
            return ChatUsage.None;
        }

        static int Int(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : 0;

        var cached = usage.TryGetProperty("prompt_tokens_details", out var details) && details.ValueKind == JsonValueKind.Object
            ? Int(details, "cached_tokens")
            : 0;
        decimal? cost = usage.TryGetProperty("cost", out var c) && c.ValueKind == JsonValueKind.Number && c.TryGetDecimal(out var d) ? d : null;
        return new ChatUsage(Int(usage, "prompt_tokens"), Int(usage, "completion_tokens"), cached, cost);
    }

    private static string Detail(string body, string? key) => OpenRouterErrors.Cap(OpenRouterErrors.Redact(body, key));

    /// <summary>The exception to keep as an inner exception, or null if its text would leak the key.</summary>
    private static Exception? Safe(Exception exception, string? apiKey) =>
        apiKey is { Length: > 0 } key && exception.ToString().Contains(key, StringComparison.Ordinal) ? null : exception;
}
