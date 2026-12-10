using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Voice;

namespace Concessionaire.Llm.Speech;

/// <summary>
/// A local Piper process. The text goes only on stdin, never in the arguments; the voice is
/// <c>&lt;PiperVoicesDir&gt;/&lt;VoiceName&gt;.onnx</c>. Rate maps to Piper's length scale; Piper has no pitch control,
/// so <see cref="VoiceSpec.PitchSemitones"/> and <see cref="VoiceSpec.Style"/> are ignored. Runs off the main thread.
/// </summary>
public sealed class PiperSpeechSynth : ISpeechSynth
{
    private const int MaxStderrInMessage = 300;

    private readonly IProcessRunner _runner;
    private readonly SpeechOptions _options;

    public PiperSpeechSynth(IProcessRunner runner, SpeechOptions options)
    {
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        if (_options.Provider != SpeechOptions.Piper)
        {
            throw new ArgumentException("These speech options are not for Piper.", nameof(options));
        }

        _options.Validate();
    }

    public async Task<SpeechAudio> SynthesizeAsync(SpeechRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var voice = request.Voice;
        if (!string.Equals(voice.Provider, SpeechOptions.Piper, StringComparison.OrdinalIgnoreCase))
        {
            throw new SpeechException($"Voice '{voice.VoiceName}' is cast for '{voice.Provider}', not Piper.");
        }

        if (string.IsNullOrWhiteSpace(voice.VoiceName) || voice.VoiceName.Contains("..", StringComparison.Ordinal)
            || voice.VoiceName.IndexOfAny([.. Path.GetInvalidFileNameChars(), '/', '\\']) >= 0)
        {
            throw new SpeechException($"Piper voice name '{voice.VoiceName}' must be a plain file name.");
        }

        var args = new List<string> { "--model", Path.Combine(_options.PiperVoicesDir!, voice.VoiceName + ".onnx"), "--output_file", "-" };
        if (voice.Rate > 0 && Math.Abs(voice.Rate - 1.0) > 1e-6)
        {
            args.Add("--length_scale");
            args.Add((1.0 / voice.Rate).ToString("0.###", CultureInfo.InvariantCulture));
        }

        // Piper speaks one utterance per stdin line, so the line is flattened to one.
        var stdin = string.Join(' ', request.Text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)) + "\n";

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(_options.Timeout);
        ProcessResult result;
        try
        {
            result = await _runner.RunAsync(_options.PiperExe!, args, stdin, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (!ct.IsCancellationRequested)
        {
            throw new SpeechException($"Piper did not finish within {_options.TimeoutSeconds} s.", exception);
        }
        catch (Exception exception) when (exception is IOException or Win32Exception or InvalidOperationException)
        {
            throw new SpeechException($"Could not run Piper at '{_options.PiperExe}': {exception.Message}", exception);
        }

        if (result.ExitCode != 0)
        {
            var stderr = result.Stderr.Length > MaxStderrInMessage ? result.Stderr[..MaxStderrInMessage] + "…" : result.Stderr;
            throw new SpeechException($"Piper exited with code {result.ExitCode}: {stderr.Trim()}");
        }

        try
        {
            return WavReader.Read(result.Stdout);
        }
        catch (FormatException exception)
        {
            throw new SpeechException("Piper returned unreadable audio: " + exception.Message, exception);
        }
    }
}
