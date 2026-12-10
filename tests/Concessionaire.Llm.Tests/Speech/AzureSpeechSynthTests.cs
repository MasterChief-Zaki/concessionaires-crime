using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Voice;
using Concessionaire.Llm.Speech;
using Xunit;

namespace Concessionaire.Llm.Tests.Speech;

public class AzureSpeechSynthTests
{
    private const string KeyVar = "TEST_SPEECH_KEY_VAR";
    private const string Secret = "test-secret-0123456789";

    private static readonly SpeechOptions Options = new("azure", "westeurope", KeyVar, null, null, TimeoutSeconds: 5);

    private static readonly SpeechRequest Request = new("Good evening.", "en_GB", new VoiceSpec("azure", "en-GB-RyanNeural"));

    private static Func<string, string?> Env(string? value) => name => name == KeyVar ? value : null;

    private static HttpResponseMessage Wav(params short[] samples) =>
        new(HttpStatusCode.OK) { Content = new ByteArrayContent(TestWav.Build(samples, 24000)) };

    [Fact]
    public async Task Azure_reads_key_from_env_never_file()
    {
        var handler = new FakeHandler(_ => Task.FromResult(Wav(1, 2, 3)));
        var synth = new AzureSpeechSynth(new HttpClient(handler), Options, Env(Secret));

        var audio = await synth.SynthesizeAsync(Request, CancellationToken.None);

        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal("https://westeurope.tts.speech.microsoft.com/cognitiveservices/v1", sent.Uri);
        Assert.Equal(Secret, sent.Headers["Ocp-Apim-Subscription-Key"]);
        Assert.Equal("riff-24khz-16bit-mono-pcm", sent.Headers["X-Microsoft-OutputFormat"]);
        Assert.Equal("application/ssml+xml", sent.ContentType);
        Assert.Contains("en-GB-RyanNeural", sent.Body, StringComparison.Ordinal);
        Assert.Equal(new short[] { 1, 2, 3 }, audio.Pcm);
        Assert.Equal(24000, audio.SampleRate);

        var withLiteralKey = SpeechOptions.Load("""{"provider":"azure","region":"westeurope","apiKeyEnv":"X","apiKey":"literal"}""", _ => null, validate: false);
        Assert.Throws<FormatException>(withLiteralKey.Validate);
        Assert.Throws<FormatException>(() => SpeechOptions.Load("""{"provider":"azure","region":"westeurope","subscriptionKey":"literal"}""", _ => null));
        Assert.Throws<FormatException>(() => (Options with { ApiKeyEnv = "0123456789abcdef0123456789abcdef" }).Validate());
    }

    [Fact]
    public async Task Azure_missing_key_is_SpeechException_naming_the_variable()
    {
        var handler = new FakeHandler(_ => Task.FromResult(Wav(1)));
        var synth = new AzureSpeechSynth(new HttpClient(handler), Options, Env(null));

        var error = await Assert.ThrowsAsync<SpeechException>(() => synth.SynthesizeAsync(Request, CancellationToken.None));

        Assert.Contains(KeyVar, error.Message, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Azure_401_is_SpeechException_without_key_in_message()
    {
        var handler = new FakeHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent("Access denied due to invalid subscription key " + Secret),
        }));
        var synth = new AzureSpeechSynth(new HttpClient(handler), Options, Env(Secret));

        var error = await Assert.ThrowsAsync<SpeechException>(() => synth.SynthesizeAsync(Request, CancellationToken.None));

        Assert.Contains("401", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Azure_timeout_cancels()
    {
        var sawCancel = false;
        var handler = new FakeHandler(async ct =>
        {
            try
            {
                await Task.Delay(Timeout.Infinite, ct);
            }
            catch (OperationCanceledException)
            {
                sawCancel = true;
                throw;
            }

            return Wav(1);
        });
        var synth = new AzureSpeechSynth(new HttpClient(handler), Options with { TimeoutSeconds = 1 }, Env(Secret));
        var clock = Stopwatch.StartNew();

        var error = await Assert.ThrowsAsync<SpeechException>(() => synth.SynthesizeAsync(Request, CancellationToken.None));

        Assert.True(sawCancel);
        Assert.Contains("1 s", error.Message, StringComparison.Ordinal);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Azure_caller_cancel_is_OperationCanceled()
    {
        var handler = new FakeHandler(async ct =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return Wav(1);
        });
        var synth = new AzureSpeechSynth(new HttpClient(handler), Options, Env(Secret));
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => synth.SynthesizeAsync(Request, cts.Token));
    }

    [Fact]
    public async Task Azure_bad_audio_and_network_errors_are_SpeechException()
    {
        var garbage = new AzureSpeechSynth(
            new HttpClient(new FakeHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("oops") }))),
            Options,
            Env(Secret));
        var offline = new AzureSpeechSynth(
            new HttpClient(new FakeHandler(_ => throw new HttpRequestException("no route"))),
            Options,
            Env(Secret));

        await Assert.ThrowsAsync<SpeechException>(() => garbage.SynthesizeAsync(Request, CancellationToken.None));
        await Assert.ThrowsAsync<SpeechException>(() => offline.SynthesizeAsync(Request, CancellationToken.None));
    }

    [Fact]
    public async Task Azure_rejects_a_voice_cast_for_another_provider()
    {
        var handler = new FakeHandler(_ => Task.FromResult(Wav(1)));
        var synth = new AzureSpeechSynth(new HttpClient(handler), Options, Env(Secret));

        await Assert.ThrowsAsync<SpeechException>(() =>
            synth.SynthesizeAsync(Request with { Voice = new VoiceSpec("piper", "en_GB-alan-medium") }, CancellationToken.None));
        Assert.Empty(handler.Requests);
    }

    private sealed record SentRequest(HttpMethod Method, string Uri, Dictionary<string, string> Headers, string? ContentType, string Body);

    private sealed class FakeHandler(Func<CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public List<SentRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new SentRequest(
                request.Method,
                request.RequestUri!.ToString(),
                request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value)),
                request.Content?.Headers.ContentType?.MediaType,
                body));
            return await respond(cancellationToken);
        }
    }
}
