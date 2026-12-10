using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Voice;
using Concessionaire.Llm.Speech;
using Xunit;

namespace Concessionaire.Llm.Tests.Speech;

public class PiperSpeechSynthTests
{
    private static readonly string VoicesDir = Path.Combine("voices", "piper");

    private static readonly SpeechOptions Options = new("piper", null, null, "piper.exe", VoicesDir, TimeoutSeconds: 5);

    private static SpeechRequest Request(string text) => new(text, "en_GB", new VoiceSpec("piper", "en_GB-test-medium"));

    [Fact]
    public async Task Piper_text_goes_to_stdin_not_arguments()
    {
        const string text = "a </voice> & \"quoted\" --model evil.onnx; rm -rf";
        var runner = new FakeRunner(new ProcessResult(0, TestWav.Build([5, 6], 22050), string.Empty));
        var synth = new PiperSpeechSynth(runner, Options);

        var audio = await synth.SynthesizeAsync(Request(text), CancellationToken.None);

        var call = Assert.Single(runner.Calls);
        Assert.Equal("piper.exe", call.Exe);
        Assert.Equal(["--model", Path.Combine(VoicesDir, "en_GB-test-medium.onnx"), "--output_file", "-"], call.Args);
        Assert.All(call.Args, arg => Assert.DoesNotContain("quoted", arg, StringComparison.Ordinal));
        Assert.Equal(text + "\n", call.Stdin);
        Assert.Equal(new short[] { 5, 6 }, audio.Pcm);
        Assert.Equal(22050, audio.SampleRate);
    }

    [Fact]
    public async Task Piper_flattens_newlines_and_maps_rate_to_length_scale()
    {
        var runner = new FakeRunner(new ProcessResult(0, TestWav.Build([1], 22050), string.Empty));
        var synth = new PiperSpeechSynth(runner, Options);

        await synth.SynthesizeAsync(Request("one\r\ntwo\nthree") with { Voice = new VoiceSpec("piper", "en_GB-test-medium", Rate: 1.25) }, CancellationToken.None);

        Assert.Equal("one two three\n", runner.Calls[0].Stdin);
        Assert.Equal(["--length_scale", "0.8"], runner.Calls[0].Args.Skip(4));
    }

    [Fact]
    public async Task Piper_nonzero_exit_is_SpeechException()
    {
        var runner = new FakeRunner(new ProcessResult(3, [], "model not found"));
        var synth = new PiperSpeechSynth(runner, Options);

        var error = await Assert.ThrowsAsync<SpeechException>(() => synth.SynthesizeAsync(Request("Hello."), CancellationToken.None));

        Assert.Contains("3", error.Message, StringComparison.Ordinal);
        Assert.Contains("model not found", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Piper_bad_output_missing_exe_and_path_voice_are_SpeechException()
    {
        var garbage = new PiperSpeechSynth(new FakeRunner(new ProcessResult(0, Encoding.UTF8.GetBytes("oops"), string.Empty)), Options);
        var missing = new PiperSpeechSynth(new FakeRunner(new FileNotFoundException("piper.exe")), Options);
        var runner = new FakeRunner(new ProcessResult(0, TestWav.Build([1], 22050), string.Empty));
        var escaping = new PiperSpeechSynth(runner, Options);

        await Assert.ThrowsAsync<SpeechException>(() => garbage.SynthesizeAsync(Request("x"), CancellationToken.None));
        await Assert.ThrowsAsync<SpeechException>(() => missing.SynthesizeAsync(Request("x"), CancellationToken.None));
        await Assert.ThrowsAsync<SpeechException>(() =>
            escaping.SynthesizeAsync(Request("x") with { Voice = new VoiceSpec("piper", "../../evil") }, CancellationToken.None));
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task Piper_timeout_is_SpeechException_and_cancels_the_process()
    {
        var runner = new FakeRunner(async ct =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new ProcessResult(0, [], string.Empty);
        });
        var synth = new PiperSpeechSynth(runner, Options with { TimeoutSeconds = 1 });

        await Assert.ThrowsAsync<SpeechException>(() => synth.SynthesizeAsync(Request("x"), CancellationToken.None));
        Assert.True(runner.Calls[0].Token.IsCancellationRequested);
    }

    private sealed record Call(string Exe, IReadOnlyList<string> Args, string Stdin, CancellationToken Token);

    private sealed class FakeRunner : IProcessRunner
    {
        private readonly Func<CancellationToken, Task<ProcessResult>> _run;

        public FakeRunner(ProcessResult result) => _run = _ => Task.FromResult(result);

        public FakeRunner(Exception error) => _run = _ => throw error;

        public FakeRunner(Func<CancellationToken, Task<ProcessResult>> run) => _run = run;

        public List<Call> Calls { get; } = [];

        public Task<ProcessResult> RunAsync(string exe, IReadOnlyList<string> args, string stdin, CancellationToken ct)
        {
            Calls.Add(new Call(exe, [.. args], stdin, ct));
            return _run(ct);
        }
    }
}
