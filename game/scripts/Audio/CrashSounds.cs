using Concessionaire.Core.Audio;
using Godot;

namespace Concessionaire.Game.Audio;

/// <summary>
/// The prologue's crash, synthesised like the UI sounds: the silver tray hitting the floor and,
/// a beat later, the two glasses breaking. Each picks one of several rendered variants with a
/// little random pitch and level, and both play on the SFX bus. The tray is loud on purpose:
/// it is what cuts the conversation short.
/// </summary>
public partial class CrashSounds : Node
{
    private const float TrayDb = -2f;
    private const float GlassDb = -6f;
    private const double GlassDelay = 0.06;

    private AudioStreamPlayer _tray = null!;
    private AudioStreamPlayer _glass = null!;

    public override void _Ready()
    {
        Name = "CrashSounds";
        _tray = Add("Tray", MakeTrays(), TrayDb);
        _glass = Add("Glass", MakeGlasses(), GlassDb);
    }

    /// <summary>The tray lands now; the glass breaks just after.</summary>
    public void Play()
    {
        _tray.Play();
        GetTree().CreateTimer(GlassDelay).Timeout += () =>
        {
            if (IsInstanceValid(_glass))
            {
                _glass.Play();
            }
        };
    }

    /// <summary>Three trays of slightly different size; ±0.6 semitone, ±1.5 dB.</summary>
    private static AudioStreamRandomizer MakeTrays()
    {
        var set = new AudioStreamRandomizer
        {
            PlaybackMode = AudioStreamRandomizer.PlaybackModeEnum.RandomNoRepeats,
            RandomPitchSemitones = 0.6f,
            RandomVolumeOffsetDb = 1.5f,
        };
        for (var i = 0; i < 3; i++)
        {
            set.AddStream(-1, Wav.From(Synth.TrayCrash(21 + i * 31, 0.94f + 0.06f * i)));
        }

        return set;
    }

    /// <summary>Three breaks; ±1 semitone, ±2 dB.</summary>
    private static AudioStreamRandomizer MakeGlasses()
    {
        var set = new AudioStreamRandomizer
        {
            PlaybackMode = AudioStreamRandomizer.PlaybackModeEnum.RandomNoRepeats,
            RandomPitchSemitones = 1f,
            RandomVolumeOffsetDb = 2f,
        };
        for (var i = 0; i < 3; i++)
        {
            set.AddStream(-1, Wav.From(Synth.GlassShatter(5 + i * 19)));
        }

        return set;
    }

    private AudioStreamPlayer Add(string name, AudioStream stream, float volumeDb)
    {
        var player = new AudioStreamPlayer { Name = name, Stream = stream, VolumeDb = volumeDb, Bus = AudioMix.SfxBus };
        AddChild(player);
        return player;
    }
}
