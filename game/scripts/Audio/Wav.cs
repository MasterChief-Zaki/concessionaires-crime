using System;
using Concessionaire.Core.Audio;
using Godot;

namespace Concessionaire.Game.Audio;

/// <summary>Turns rendered <see cref="Synth"/> samples into Godot streams.</summary>
public static class Wav
{
    /// <summary>
    /// Frames of the loop's start repeated after its end. The mixer reads a little past the loop point to
    /// interpolate; with nothing there it reads silence, which is a click at every turn.
    /// </summary>
    private const int GuardFrames = 16;

    /// <summary>16-bit PCM at the synth's rate. Stereo samples are interleaved; a looped stream loops the whole buffer.</summary>
    public static AudioStreamWav From(float[] samples, bool stereo = false, bool loop = false)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var channels = stereo ? 2 : 1;
        var guard = loop ? Math.Min(GuardFrames * channels, samples.Length) : 0;
        var data = new byte[(samples.Length + guard) * 2];
        for (var i = 0; i < samples.Length + guard; i++)
        {
            var sample = samples[i % samples.Length];
            var s = float.IsFinite(sample) ? sample : 0f;
            var v = (short)Math.Clamp(s * short.MaxValue, short.MinValue, short.MaxValue);
            data[i * 2] = (byte)(v & 0xFF);
            data[i * 2 + 1] = (byte)((v >> 8) & 0xFF);
        }

        var frames = samples.Length / channels;
        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = Synth.SampleRate,
            Stereo = stereo,
            Data = data,
            LoopMode = loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled,
            LoopBegin = 0,
            LoopEnd = loop ? frames : 0,
        };
    }
}
