using System;
using System.Collections.Generic;
using Concessionaire.Core.Animation;
using Concessionaire.Core.Audio;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Voice;
using Concessionaire.Game.Prologue;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Audio;

/// <summary>
/// Plays the recorded lines, a child of <see cref="AudioMix"/>. A clip is found by its line and the language of the
/// game in <c>res://audio/voice/manifest.json</c>; some clips are heard in every language, under translated captions
/// (<see cref="VoiceClip.EveryLocale"/>). A line with no clip, or whose text has changed since it was recorded, is
/// silent, and its caption works as it always did. One line is heard at a time. It plays on the Voice bus, which
/// ducks the music and the rain; it holds while the game is paused and goes with the scene.
/// </summary>
public partial class VoicePlayer : Node, IVoicedLines
{
    public const string Folder = "res://audio/voice/";
    public const string ManifestPath = Folder + "manifest.json";

    // The clips are levelled to −17 LUFS, and a mono clip close by comes from both speakers.
    private const float LevelDb = -4f;

    /// <summary>A voice through a door is heard from the door, and a little duller than in the room.</summary>
    private const float ThroughDoorDb = -1f;
    private const float ThroughDoorHz = 6500f;

    /// <summary>A line cut short goes quickly, without a click.</summary>
    private const double CutSeconds = 0.12;

    private readonly Dictionary<string, JawTrack> _mouths = new(StringComparer.Ordinal);
    private readonly HashSet<string> _refused = new(StringComparer.Ordinal);
    private readonly GodotLineText _text = new();
    private readonly Fade _fade = new(0, fadingIn: true);
    private AudioStreamPlayer _near = null!;
    private AudioStreamPlayer3D _far = null!;
    private VoiceManifest? _manifest;
    private Node? _scene;
    private SceneFader? _fader;
    private Func<float>? _audible;
    private float _levelDb;
    private bool _leaving;

    /// <summary>The line being said, or null.</summary>
    public string? Speaking { get; private set; }

    /// <summary>Raised as a clip starts: its line, and its length in seconds.</summary>
    public event Action<string, double>? Started;

    private VoiceManifest Manifest => _manifest ??= ReadManifest();

    public override void _Ready()
    {
        Name = "VoicePlayer";
        ProcessMode = ProcessModeEnum.Pausable;
        _near = new AudioStreamPlayer { Name = "Near", Bus = AudioMix.VoiceBus };
        _far = new AudioStreamPlayer3D
        {
            Name = "ThroughTheDoor",
            Bus = AudioMix.VoiceBus,

            // The caption says how well she hears (its own fade is followed), so distance only turns the head.
            AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.Disabled,
            AttenuationFilterCutoffHz = ThroughDoorHz,
            AttenuationFilterDb = -9f,
            PanningStrength = 0.6f,
        };
        AddChild(_near);
        AddChild(_far);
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
        if (_fader is null)
        {
            _fader = SceneFader.Instance;
            _fader.FadingOut += OnFadingOut;
        }

        FollowScene();
        if (Speaking is null)
        {
            return;
        }

        _fade.Step(delta);
        if ((!_near.Playing && !_far.Playing) || (_fade.Done && !_fade.FadingIn))
        {
            Stop();
            return;
        }

        Apply();
    }

    public double? SecondsFor(string lineId, string locale) => Clip(lineId, locale)?.Seconds;

    /// <summary>
    /// Says every line <paramref name="director"/> speaks that has a clip, from <paramref name="place"/>, as loud as
    /// <paramref name="audible"/> (0 to 1, by the line's group) says it is heard. Set the director's
    /// <see cref="PrologueDirector.Voices"/> too, so its lines last as long as their clips.
    /// </summary>
    public void Follow(PrologueDirector director, Vector3 place, Func<string?, float> audible)
    {
        ArgumentNullException.ThrowIfNull(director);
        ArgumentNullException.ThrowIfNull(audible);
        director.LineSpoken += line =>
        {
            if (line.LineId is { } id)
            {
                Say(id, line.Locale, place, () => audible(line.GroupId));
            }
        };
    }

    /// <summary>
    /// Says a line now, if it has a clip in <paramref name="locale"/>: from <paramref name="place"/>, through a door, or
    /// close by if none is given. Any line still being said gives way to it. Returns whether it is heard: false if there
    /// is no clip, or if the screen has gone dark on the scene, which goes on talking until the next one has loaded.
    /// </summary>
    public bool Say(string lineId, string locale, Vector3? place = null, Func<float>? audible = null)
    {
        FollowScene();
        if (_leaving || Clip(lineId, locale) is not { } clip || GD.Load<AudioStream>(Folder + clip.File) is not { } stream)
        {
            return false;
        }

        Stop();
        Speaking = lineId;
        _audible = audible;
        _fade.Restart(0, fadingIn: true);
        _levelDb = place is null ? LevelDb : LevelDb + ThroughDoorDb;
        Apply();
        if (place is { } at)
        {
            _far.GlobalPosition = at;
            _far.Stream = stream;
            _far.Play();
        }
        else
        {
            _near.Stream = stream;
            _near.Play();
        }

        GD.Print($"[voice] {lineId}: {clip.File} ({clip.Seconds:0.00} s)");
        Started?.Invoke(lineId, clip.Seconds);
        return true;
    }

    /// <summary>Cuts the line being said, over a moment.</summary>
    public void Hush() => _fade.Restart(CutSeconds, fadingIn: false);

    /// <summary>The mouth of a line that has a clip, from its loudness; null if it has none, for the caller to read it from the text.</summary>
    public JawTrack? MouthFor(string lineId, string locale)
    {
        if (Clip(lineId, locale) is not { } clip)
        {
            return null;
        }

        if (!_mouths.TryGetValue(clip.File, out var track) && GD.Load<AudioStream>(Folder + clip.File) is { } stream)
        {
            _mouths[clip.File] = track = JawTrack.FromPcm(Decode(stream, clip.Seconds), (int)AudioServer.GetMixRate());
        }

        return track;
    }

    /// <summary>The clip's sound as mono samples, at the mixer's rate.</summary>
    private static short[] Decode(AudioStream stream, double seconds)
    {
        var playback = stream.InstantiatePlayback();
        playback.Start();
        var frames = playback.MixAudio(1f, (int)(seconds * AudioServer.GetMixRate()));
        playback.Stop();
        var pcm = new short[frames.Length];
        for (var i = 0; i < pcm.Length; i++)
        {
            pcm[i] = (short)Math.Clamp((frames[i].X + frames[i].Y) * 0.5f * short.MaxValue, short.MinValue, short.MaxValue);
        }

        return pcm;
    }

    private static VoiceManifest ReadManifest()
    {
        if (!FileAccess.FileExists(ManifestPath))
        {
            return new VoiceManifest();
        }

        try
        {
            return VoiceManifest.Parse(FileAccess.GetFileAsString(ManifestPath));
        }
        catch (FormatException exception)
        {
            GD.PushError($"[voice] {exception.Message} No line is voiced.");
            return new VoiceManifest();
        }
    }

    /// <summary>The clip heard for a line, if it still says what the line says.</summary>
    private VoiceClip? Clip(string lineId, string locale)
    {
        if (Manifest.Heard(lineId, locale) is not { } clip)
        {
            return null;
        }

        if (string.Equals(TextHash.Of(_text.Resolve(lineId, clip.Locale)), clip.TextHash, StringComparison.Ordinal))
        {
            return clip;
        }

        if (_refused.Add(clip.File))
        {
            GD.PushWarning($"[voice] {lineId}: the text has changed since {clip.File} was recorded; the line is silent.");
        }

        return null;
    }

    /// <summary>Takes up the running scene when it changes: no line outlives its scene.</summary>
    private void FollowScene()
    {
        var scene = GetTree().CurrentScene;
        if (scene == _scene)
        {
            return;
        }

        _scene = scene;
        _leaving = _leaving && scene is null;
        Stop();
    }

    private void Apply()
    {
        var heard = AudioMath.GainToDb(Math.Clamp(_audible?.Invoke() ?? 1f, 0f, 1f));
        var db = Math.Max(AudioMath.ChainDb(_levelDb, heard, _fade.Db), AudioMath.SilenceDb);
        _near.VolumeDb = db;
        _far.VolumeDb = db;
    }

    private void Stop()
    {
        _near.Stop();
        _far.Stop();
        _audible = null;
        Speaking = null;
    }

    private void OnFadingOut(double seconds)
    {
        _leaving = true;
        _fade.Restart(seconds, fadingIn: false);
    }
}
