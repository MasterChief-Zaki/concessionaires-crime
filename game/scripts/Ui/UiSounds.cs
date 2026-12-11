using System;
using Concessionaire.Core.Audio;
using Concessionaire.Game.Audio;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// The two UI sounds, synthesised so the game needs no audio files: a dry brush swish when
/// focus lands, and a rubber stamp when something is pressed. Each picks one of several
/// rendered variants (never the same one twice running) with a little random pitch and level,
/// so scrolling a menu does not sound like a machine gun. Both play on the SFX bus.
/// </summary>
public static class UiSounds
{
    private const float SwishDb = -17f;
    private const float StampDb = -9f;

    private static AudioStreamPlayer? _swish;
    private static AudioStreamPlayer? _stamp;

    public static void Swish() => Play(ref _swish, MakeSwishes, SwishDb);

    public static void Stamp() => Play(ref _stamp, MakeStamps, StampDb);

    private static void Play(ref AudioStreamPlayer? player, Func<AudioStream> make, float volumeDb)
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

        player = new AudioStreamPlayer
        {
            Name = "UiSound",
            Stream = make(),
            VolumeDb = volumeDb,
            MaxPolyphony = 3,
            Bus = AudioMix.SfxBus,

            // Buttons on the pause card sound while the game is paused.
            ProcessMode = Node.ProcessModeEnum.Always,
        };
        tree.Root.CallDeferred(Node.MethodName.AddChild, player);
        player.CallDeferred(AudioStreamPlayer.MethodName.Play);
    }

    /// <summary>Four strokes with different bristles and speeds; ±0.7 semitone, ±1.5 dB.</summary>
    private static AudioStreamRandomizer MakeSwishes()
    {
        var set = new AudioStreamRandomizer
        {
            PlaybackMode = AudioStreamRandomizer.PlaybackModeEnum.RandomNoRepeats,
            RandomPitchSemitones = 0.7f,
            RandomVolumeOffsetDb = 1.5f,
        };
        for (var i = 0; i < 4; i++)
        {
            set.AddStream(-1, Wav.From(Synth.Swish(7 + i * 13, 0.9f + 0.065f * i, 0.09f + 0.01f * (i % 2))));
        }

        return set;
    }

    /// <summary>Three stamps from slightly different heights; ±0.5 semitone, ±1 dB.</summary>
    private static AudioStreamRandomizer MakeStamps()
    {
        var set = new AudioStreamRandomizer
        {
            PlaybackMode = AudioStreamRandomizer.PlaybackModeEnum.RandomNoRepeats,
            RandomPitchSemitones = 0.5f,
            RandomVolumeOffsetDb = 1f,
        };
        for (var i = 0; i < 3; i++)
        {
            set.AddStream(-1, Wav.From(Synth.Stamp(11 + i * 17, 0.94f + 0.06f * i)));
        }

        return set;
    }
}
