using Concessionaire.Core.Audio;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Audio;

/// <summary>
/// The main menu's music (DarkOud). It loops on the Music bus, so it follows the master slider
/// and ducks with the mix; it fades in when the menu opens and fades out with the screen when
/// the menu is left, then stops, rather than cutting off.
/// </summary>
public partial class MenuMusic : AudioStreamPlayer
{
    /// <summary>
    /// The track's own level. DarkOud measures −14.4 LUFS integrated (true peak −0.3 dBFS);
    /// −7.6 dB and the 8 dB lift on Master (<see cref="AudioMix"/>) sit it at about −14 LUFS before the
    /// sliders: within 2 LU of the reception that follows it, by its quiet opening and as a whole.
    /// </summary>
    [Export]
    public float LevelDb { get; set; } = -7.6f;

    [Export]
    public double FadeInSeconds { get; set; } = 2.5;

    // Where the track was when the last menu scene left it, so the menu and the topic screen
    // carry one continuous track instead of restarting it.
    private static float _resumeAt;

    private Fade _fade = null!;
    private SceneFader? _fader;

    public override void _Ready()
    {
        Bus = AudioMix.MusicBus;
        _fade = new Fade(FadeInSeconds, fadingIn: true);
        VolumeDb = LevelDb + _fade.Db;
        Play(_resumeAt);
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
        if (!Playing)
        {
            return;
        }

        VolumeDb = LevelDb + _fade.Step(delta);
        if (_fade.Done && !_fade.FadingIn)
        {
            _resumeAt = GetPlaybackPosition();
            Stop();
        }
    }

    private void OnFadingOut(double seconds) => _fade.Restart(seconds, fadingIn: false);
}
