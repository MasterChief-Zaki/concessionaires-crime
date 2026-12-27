using Concessionaire.Core.Audio;
using Concessionaire.Game.Audio;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.World;

/// <summary>
/// A low fire in a grate (art/rooms/props/hearth_fire.tscn): moves its flames, lets its light breathe slowly and slightly, and
/// crackles softly on the Ambience bus, within the room. With Reduced motion on, flames and light hold still.
/// </summary>
public partial class HearthFire : Node3D
{
    private const float LoopSeconds = 24f;
    private static readonly StringName Phase = "phase";

    private readonly FastNoiseLite _noise = new() { Seed = 11, Frequency = 1f, FractalOctaves = 2 };
    private OmniLight3D _light = null!;
    private AudioStreamPlayer3D _sound = null!;
    private ShaderMaterial? _flames;
    private SceneFader? _fader;
    private float _energy;
    private double _time;

    /// <summary>How far the light swings either way, as a fraction.</summary>
    [Export(PropertyHint.Range, "0,0.3,0.01")]
    public float Amount { get; set; } = 0.09f;

    /// <summary>Speed of the light's swing.</summary>
    [Export(PropertyHint.Range, "0,3,0.1")]
    public float Speed { get; set; } = 0.7f;

    public override void _Ready()
    {
        _light = GetNode<OmniLight3D>("Light");
        _energy = _light.LightEnergy;
        _flames = GetNode<MeshInstance3D>("Flame1").MaterialOverride as ShaderMaterial;
        _sound = GetNode<AudioStreamPlayer3D>("Crackle");
        _sound.Stream = Wav.From(Synth.LowFire(5, LoopSeconds), loop: true);
        _sound.Bus = AudioMix.AmbienceBus;
        _sound.Play();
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

    public override void _Process(double delta)
    {
        if (UiTheme.ReducedMotion)
        {
            _light.LightEnergy = _energy;
            return;
        }

        _time += delta;
        _light.LightEnergy = _energy * (1f + (Amount * Mathf.Clamp(_noise.GetNoise1D((float)_time * Speed) * 2f, -1f, 1f)));
        _flames?.SetShaderParameter(Phase, (float)_time);
    }

    /// <summary>The scene stays up behind the loading card: its fire must not go on crackling there.</summary>
    private void OnFadingOut(double seconds) => _sound.CreateTween().TweenProperty(_sound, "volume_db", AudioMath.SilenceDb, seconds);
}
