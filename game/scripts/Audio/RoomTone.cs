using System;
using Concessionaire.Core.Audio;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Audio;

/// <summary>
/// A small steady sound that belongs to one place in a room: the range hissing, water dripping. Synthesised, positioned
/// in 3D and kept short of the next room, on the Ambience bus with the rain. Fades in with the scene and out with the
/// screen. The quiet of the room itself is not one of these: that is its <see cref="RoomSound"/>.
/// </summary>
public partial class RoomTone : Node3D
{
    /// <summary>What is heard.</summary>
    public enum Sound
    {
        /// <summary>A lit range: hiss, a low roar and ticking coals.</summary>
        Stove,

        /// <summary>Water dripping into water.</summary>
        Drip,
    }

    private const float RenderRmsDb = -20f;
    private const double FadeInSeconds = 3;

    private readonly Fade _fade = new(FadeInSeconds, fadingIn: true);
    private AudioStreamPlayer3D _player = null!;
    private SceneFader? _fader;

    /// <summary>Which sound this place makes.</summary>
    [Export]
    public Sound Kind { get; set; }

    /// <summary>Its level two metres away.</summary>
    [Export]
    public float LevelDb { get; set; } = -14f;

    /// <summary>Where it can no longer be heard.</summary>
    [Export]
    public float Reach { get; set; } = 9f;

    public override void _Ready()
    {
        var seed = 61 + (int)Kind;
        var samples = Kind == Sound.Stove ? HouseSynth.StoveHiss(seed, 6f) : HouseSynth.Drips(seed, 11f);
        Synth.Normalise(samples, RenderRmsDb);
        _player = new AudioStreamPlayer3D
        {
            Name = "Player",
            Stream = Wav.From(samples, loop: true),
            Bus = AudioMix.AmbienceBus,
            AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
            UnitSize = 2f,
            MaxDb = 0f,
            MaxDistance = Reach,
            VolumeDb = AudioMath.SilenceDb,
        };
        AddChild(_player);
        _player.Play((float)(GD.Randf() * _player.Stream.GetLength()));
        _fader = SceneFader.Instance;
        _fader.FadingOut += OnFadingOut;
    }

    public override void _ExitTree()
    {
        if (_fader is not null)
        {
            _fader.FadingOut -= OnFadingOut;
            _fader = null;
        }
    }

    public override void _Process(double delta) => _player.VolumeDb = Math.Max(LevelDb + _fade.Step(delta), AudioMath.SilenceDb);

    private void OnFadingOut(double seconds) => _fade.Restart(seconds, fadingIn: false);
}
