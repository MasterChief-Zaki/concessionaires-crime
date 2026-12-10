using System;
using System.Threading;
using System.Threading.Tasks;

namespace Concessionaire.Core.Voice;

/// <summary>Text to speak, in a locale, with a voice.</summary>
public sealed record SpeechRequest(string Text, string Locale, VoiceSpec Voice);

/// <summary>Synthesised speech: 16-bit mono PCM samples at a sample rate.</summary>
public sealed record SpeechAudio(short[] Pcm, int SampleRate)
{
    public double Seconds => (double)Pcm.Length / SampleRate;
}

/// <summary>Synthesis failed: the provider refused, timed out or returned audio that could not be read.</summary>
public sealed class SpeechException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// A text-to-speech engine. Implementations live in <c>Concessionaire.Llm.Speech</c> and run off the main thread;
/// callers apply results on the main thread and drop cancelled ones.
/// </summary>
public interface ISpeechSynth
{
    /// <exception cref="SpeechException">Synthesis failed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    Task<SpeechAudio> SynthesizeAsync(SpeechRequest request, CancellationToken ct);
}
