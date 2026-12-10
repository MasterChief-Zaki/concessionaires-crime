using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Voice;

namespace Concessionaire.Llm.Speech;

/// <summary>
/// Azure AI Speech over REST. The key is read from the environment variable named by <see cref="SpeechOptions.ApiKeyEnv"/>
/// on every call and never appears in an error message. Runs off the main thread.
/// </summary>
public sealed class AzureSpeechSynth : ISpeechSynth
{
    public const string OutputFormat = "riff-24khz-16bit-mono-pcm";

    private readonly HttpClient _http;
    private readonly SpeechOptions _options;
    private readonly Func<string, string?> _getEnvironment;

    public AzureSpeechSynth(HttpClient http, SpeechOptions options)
        : this(http, options, Environment.GetEnvironmentVariable)
    {
    }

    public AzureSpeechSynth(HttpClient http, SpeechOptions options, Func<string, string?> getEnvironment)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _getEnvironment = getEnvironment ?? throw new ArgumentNullException(nameof(getEnvironment));
        if (_options.Provider != SpeechOptions.Azure)
        {
            throw new ArgumentException("These speech options are not for Azure.", nameof(options));
        }

        _options.Validate();
    }

    public Uri Endpoint => new($"https://{_options.Region}.tts.speech.microsoft.com/cognitiveservices/v1");

    public async Task<SpeechAudio> SynthesizeAsync(SpeechRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!string.Equals(request.Voice.Provider, SpeechOptions.Azure, StringComparison.OrdinalIgnoreCase))
        {
            throw new SpeechException($"Voice '{request.Voice.VoiceName}' is cast for '{request.Voice.Provider}', not Azure.");
        }

        var key = _options.ResolveApiKey(_getEnvironment)
            ?? throw new SpeechException($"Set the environment variable {_options.ApiKeyEnv} to the Azure speech key.");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(_options.Timeout);
        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, Endpoint)
            {
                Content = new StringContent(Ssml.Build(request), Encoding.UTF8, "application/ssml+xml"),
            };
            message.Headers.Add("Ocp-Apim-Subscription-Key", key);
            message.Headers.Add("X-Microsoft-OutputFormat", OutputFormat);
            message.Headers.UserAgent.Add(new ProductInfoHeaderValue("Concessionaire", "1.0"));

            using var response = await _http.SendAsync(message, HttpCompletionOption.ResponseContentRead, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                // The body is not quoted: an auth error can echo the key back.
                throw new SpeechException($"Azure speech returned {(int)response.StatusCode} ({response.ReasonPhrase}).");
            }

            var bytes = await response.Content.ReadAsByteArrayAsync(timeout.Token).ConfigureAwait(false);
            return WavReader.Read(bytes);
        }
        catch (OperationCanceledException exception) when (!ct.IsCancellationRequested)
        {
            throw new SpeechException($"Azure speech did not answer within {_options.TimeoutSeconds} s.", exception);
        }
        catch (HttpRequestException exception)
        {
            throw new SpeechException("Could not reach Azure speech: " + exception.Message, exception);
        }
        catch (FormatException exception)
        {
            throw new SpeechException("Azure speech returned unreadable audio: " + exception.Message, exception);
        }
    }
}
