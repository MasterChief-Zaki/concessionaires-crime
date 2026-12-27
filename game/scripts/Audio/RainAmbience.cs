using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Audio;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Audio;

/// <summary>
/// The rainy night outside the house, all synthesised: a muffled rain bed and the room's own
/// low tone everywhere, plus rain on the glass at each window, positioned in 3D so it swells
/// as she walks up to it and dulls with distance. Levels drift slowly so the rain gusts and
/// settles rather than holding one flat level. Everything plays on the Ambience bus, which
/// the mix ducks under speech, and fades in when the scene starts and out with the screen when it ends.
/// Walking from room to room it eases to what each lets in (<see cref="RoomSoundscape"/>).
/// </summary>
public partial class RainAmbience : Node3D
{
    // Every buffer is rendered to −20 dBFS RMS; these place them in the mix. Measured (EBU R128):
    // the bed renders at about −18.6 LUFS, so −8 dB puts it near −27 LUFS; the room tone at
    // −29.4 LUFS, so −10 dB puts it near −40 LUFS, felt more than heard.
    private const float RenderRmsDb = -20f;
    private const float BedDb = -8f;
    private const float RoomToneDb = -10f;

    // Rain on glass, as a mono point source, renders at about −17.7 LUFS. It should read near
    // −24 LUFS from 4 m away (standing under the window) and sink below the bed across the hall.
    private const float GlassDb = -3f;
    private const float GlassReferenceDistance = 4f;
    private const float GlassLevelAtReference = -3.3f;
    private const float GlassMaxDistance = 30f;

    private const double FadeInSeconds = 4;

    /// <summary>How fast the rain follows the walk from one room to the next, in dB a second.</summary>
    private const float RoomDbPerSecond = 5f;
    private const float TonePitchPerSecond = 0.12f;

    /// <summary>Rain in the open is brighter than through walls, and sounds louder for the same level.</summary>
    private const float OpenBedDb = -13f;

    private readonly IReadOnlyList<Node3D> _windows;
    private readonly List<(Node Player, Part Part, double Period, float DepthDb, int Seed)> _voices = [];
    private readonly Fade _fade = new(FadeInSeconds, fadingIn: true);
    private double _time;
    private SceneFader? _fader;
    private float _swellDb;
    private float _swellFrom;
    private float _swellTo;
    private double _swellSeconds;
    private double _swellElapsed;
    private AudioStreamPlayer _tone = null!;
    private RoomSound? _room;
    private float _bedRoomDb;
    private float _glassRoomDb;
    private float _toneRoomDb;

    /// <param name="windows">Where rain is heard on the glass; may be empty.</param>
    public RainAmbience(IEnumerable<Node3D> windows)
    {
        _windows = windows.ToList();
    }

    public RainAmbience()
        : this([])
    {
    }

    /// <summary>Heard standing in it, rather than from inside a house.</summary>
    public bool Outdoors { get; init; }

    private enum Part
    {
        Bed,
        Glass,
        Tone,
    }

    /// <summary>Nodes in <paramref name="level"/> that mark a window to hear rain on: any named <c>Window_*</c> or <c>RainEmitter_*</c>.</summary>
    public static IEnumerable<Node3D> FindWindows(Node level)
    {
        ArgumentNullException.ThrowIfNull(level);
        return level.FindChildren("Window_*", "Node3D", recursive: true, owned: false)
            .Concat(level.FindChildren("RainEmitter_*", "Node3D", recursive: true, owned: false))
            .OfType<Node3D>();
    }

    public override void _Ready()
    {
        Name = "RainAmbience";
        var (bed, glass, room) = Render(Outdoors);

        // Gusts: the bed breathes ±2.5 dB over about ten seconds; the room tone barely moves.
        Add(new AudioStreamPlayer { Name = "RainBed", Stream = bed, Bus = AudioMix.AmbienceBus }, Part.Bed, 9.7, 2.5f, 31);
        _tone = new AudioStreamPlayer { Name = "RoomTone", Stream = room, Bus = AudioMix.AmbienceBus };
        Add(_tone, Part.Tone, 13.1, 1f, 37);

        var unitSize = AudioMath.UnitSizeFor(GlassReferenceDistance, GlassLevelAtReference);
        var index = 0;
        foreach (var window in _windows)
        {
            var player = new AudioStreamPlayer3D
            {
                Name = $"RainOnGlass_{index}",
                Stream = glass,
                Bus = AudioMix.AmbienceBus,
                AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
                UnitSize = unitSize,
                MaxDb = 0f,
                MaxDistance = GlassMaxDistance,

                // Godot low-passes with distance towards this cutoff: far windows sound duller.
                AttenuationFilterCutoffHz = 3500f,
                AttenuationFilterDb = -18f,
                PanningStrength = 0.8f,
            };
            AddChild(player);
            player.GlobalPosition = window.GlobalPosition;
            _voices.Add((player, Part.Glass, 6.3 + index, 2f, 41 + index));
            index++;
        }

        // Different start points so several windows never play the same drops in step.
        var random = new Random(53);
        foreach (var (player, part, _, _, _) in _voices)
        {
            Apply(player, LevelDb(part) + _fade.Db);
            var length = ((AudioStream)player.Get(AudioStreamPlayer.PropertyName.Stream)).GetLength();
            player.Call(AudioStreamPlayer.MethodName.Play, (float)(random.NextDouble() * length));
        }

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
        _time += delta;
        FollowRoom(delta);
        var fadeDb = _fade.Step(delta);
        if (_swellElapsed < _swellSeconds)
        {
            _swellElapsed = Math.Min(_swellElapsed + delta, _swellSeconds);
            var t = (float)(_swellElapsed / _swellSeconds);
            _swellDb = Mathf.Lerp(_swellFrom, _swellTo, t * t * (3 - (2 * t)));
        }

        fadeDb += _swellDb;
        foreach (var (player, part, period, depthDb, seed) in _voices)
        {
            var drift = AudioMath.Drift(_time, period, seed) * depthDb;
            Apply(player, LevelDb(part) + drift + fadeDb);
        }
    }

    /// <summary>
    /// Brings the rain forward (or back) by <paramref name="db"/> over <paramref name="seconds"/>,
    /// on top of its drift: for a held moment where the storm outside should be felt.
    /// </summary>
    public void Swell(float db, double seconds)
    {
        _swellFrom = _swellDb;
        _swellTo = db;
        _swellSeconds = Math.Max(seconds, 0.01);
        _swellElapsed = 0;
    }

    /// <summary>Lets the rain in over <paramref name="seconds"/> from where its fade-in is, for a scene that opens on it.</summary>
    public void ComeIn(double seconds) => _fade.Restart(seconds, fadingIn: true);

    private void OnFadingOut(double seconds) => _fade.Restart(seconds, fadingIn: false);

    private void Add(AudioStreamPlayer player, Part part, double period, float depthDb, int seed)
    {
        AddChild(player);
        _voices.Add((player, part, period, depthDb, seed));
    }

    private float LevelDb(Part part) => part switch
    {
        Part.Bed => (Outdoors ? OpenBedDb : BedDb) + _bedRoomDb,
        Part.Glass => GlassDb + _glassRoomDb,
        _ => RoomToneDb + _toneRoomDb,
    };

    /// <summary>Eases to the room she is in; the first room is there at once, under the fade-in.</summary>
    private void FollowRoom(double delta)
    {
        if (AudioMix.Instance is not { } mix)
        {
            return;
        }

        var room = mix.Room.Room;
        var step = _room is null ? float.MaxValue : RoomDbPerSecond * (float)delta;
        var pitch = _room is null ? float.MaxValue : TonePitchPerSecond * (float)delta;
        _room = room;
        _bedRoomDb = Mathf.MoveToward(_bedRoomDb, room.RainDb, step);
        _glassRoomDb = Mathf.MoveToward(_glassRoomDb, room.GlassDb, step);
        _toneRoomDb = Mathf.MoveToward(_toneRoomDb, room.ToneDb, step);
        _tone.PitchScale = Mathf.MoveToward(_tone.PitchScale, room.TonePitch, pitch);
    }

    private static void Apply(Node player, float db) =>
        player.Set(AudioStreamPlayer.PropertyName.VolumeDb, Math.Max(db, AudioMath.SilenceDb));

    private static (AudioStreamWav, AudioStreamWav, AudioStreamWav) Render(bool outdoors)
    {
        var bed = Synth.Rain(seed: 21, seconds: 12f, muffled: !outdoors);
        Synth.Normalise(bed, RenderRmsDb);

        // A point source on glass is mono; Godot pans it by position.
        var glassStereo = Synth.Rain(seed: 22, seconds: 8f, muffled: false);
        var glass = new float[glassStereo.Length / 2];
        for (var i = 0; i < glass.Length; i++)
        {
            glass[i] = glassStereo[i * 2];
        }

        Synth.Normalise(glass, RenderRmsDb);
        var room = Synth.RoomTone(seed: 23, seconds: 10f);
        Synth.Normalise(room, RenderRmsDb);
        return (Wav.From(bed, stereo: true, loop: true), Wav.From(glass, loop: true), Wav.From(room, loop: true));
    }
}
