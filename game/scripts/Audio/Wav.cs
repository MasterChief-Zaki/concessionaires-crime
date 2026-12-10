using System;
using Concessionaire.Core.Audio;
using Godot;

namespace Concessionaire.Game.Audio;

/// <summary>Turns rendered <see cref="Synth"/> samples into Godot streams.</summary>
public static class Wav
{
    /// <summary>16-bit PCM at the synth's rate. Stereo samples are interleaved; a looped stream loops the whole buffer.</summary>
    public static AudioStreamWav From(float[] samples, bool stereo = false, bool loop = false)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var data = new byte[samples.Length * 2];
        for (var i = 0; i < samples.Length; i++)
        {
            var s = float.IsFinite(samples[i]) ? samples[i] : 0f;
            var v = (short)Math.Clamp(s * short.MaxValue, short.MinValue, short.MaxValue);
            data[i * 2] = (byte)(v & 0xFF);
            data[i * 2 + 1] = (byte)((v >> 8) & 0xFF);
        }

        var frames = stereo ? samples.Length / 2 : samples.Length;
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
