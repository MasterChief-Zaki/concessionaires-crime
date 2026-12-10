using System;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// The two UI sounds, synthesised so the game needs no audio files: a dry brush swish when
/// focus lands, and a rubber stamp when something is pressed. Both play on the Master bus.
/// </summary>
public static class UiSounds
{
    private const int MixRate = 44100;

    private static AudioStreamPlayer? _swish;
    private static AudioStreamPlayer? _stamp;

    public static void Swish() => Play(ref _swish, MakeSwish, -17f);

    public static void Stamp() => Play(ref _stamp, MakeStamp, -9f);

    private static void Play(ref AudioStreamPlayer? player, Func<AudioStreamWav> make, float volumeDb)
    {
        if (player is not null && GodotObject.IsInstanceValid(player) && player.IsInsideTree())
        {
            player.Play();
            return;
        }

        if (Engine.GetMainLoop() is not SceneTree tree)
        {
            return;
        }

        player = new AudioStreamPlayer { Name = "UiSound", Stream = make(), VolumeDb = volumeDb, MaxPolyphony = 3 };
        tree.Root.CallDeferred(Node.MethodName.AddChild, player);
        player.CallDeferred(AudioStreamPlayer.MethodName.Play);
    }

    /// <summary>Bristles dragged over a painted board: band-limited noise that swells and dies.</summary>
    private static AudioStreamWav MakeSwish()
    {
        var random = new Random(7);
        var length = (int)(MixRate * 0.16);
        var samples = new float[length];
        float low = 0, band = 0;
        for (var i = 0; i < length; i++)
        {
            var t = (float)i / length;
            var noise = (float)(random.NextDouble() * 2 - 1);
            // A state-variable filter whose centre sweeps down as the stroke slows.
            var f = 2f * Mathf.Sin(Mathf.Pi * Mathf.Lerp(3200f, 1400f, t) / MixRate);
            low += f * band;
            var high = noise - low - 0.9f * band;
            band += f * high;
            var envelope = Mathf.Pow(Mathf.Sin(Mathf.Pi * Mathf.Min(t * 1.6f, 1f)), 1.5f) * (1f - t * 0.4f);
            samples[i] = band * envelope * 0.7f;
        }

        return ToWav(samples);
    }

    /// <summary>A rubber stamp on a desk: a short low thump with a papery click on top.</summary>
    private static AudioStreamWav MakeStamp()
    {
        var random = new Random(11);
        var length = (int)(MixRate * 0.12);
        var samples = new float[length];
        float click = 0;
        for (var i = 0; i < length; i++)
        {
            var seconds = (float)i / MixRate;
            var thump = Mathf.Sin(Mathf.Tau * Mathf.Lerp(120f, 70f, seconds / 0.12f) * seconds) * Mathf.Exp(-seconds * 38f);
            var noise = (float)(random.NextDouble() * 2 - 1);
            click += (noise - click) * 0.45f;
            samples[i] = thump * 0.8f + click * Mathf.Exp(-seconds * 160f) * 0.5f;
        }

        return ToWav(samples);
    }

    private static AudioStreamWav ToWav(float[] samples)
    {
        var data = new byte[samples.Length * 2];
        for (var i = 0; i < samples.Length; i++)
        {
            var v = (short)Mathf.Clamp(samples[i] * short.MaxValue, short.MinValue, short.MaxValue);
            data[i * 2] = (byte)(v & 0xFF);
            data[i * 2 + 1] = (byte)((v >> 8) & 0xFF);
        }

        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = MixRate,
            Stereo = false,
            Data = data,
        };
    }
}
