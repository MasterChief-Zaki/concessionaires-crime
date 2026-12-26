using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Audio;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Audio;

/// <summary>
/// The party heard, all synthesised, and rendered ahead to loops so the scene does not wait for it: a soft
/// crowd bed under the whole hall, and at each conversation table a wordless murmur of its voices,
/// positioned in 3D. The murmur rolls off with distance on the scale of the table's hearing ring and
/// stays dull from afar; it opens up as she steps into the ring (<see cref="MurmurMix"/>), which is
/// how she finds the tables by ear.
/// Murmurs play on the Murmur bus (under the Voice slider, and never mistaken for speech by the
/// ducking); the crowd plays on Ambience, ducked with the rain under subtitles.
/// </summary>
public partial class HallMurmur : Node3D
{
    // The loops were rendered with Synth.Crowd(61, 14 s) and Synth.Murmur(71 + i, 11 + i s), at −20 dBFS RMS.
    private const int MurmurLoops = 4;

    // The crowd sits under the rain bed: present, never busy. Measured as a −20 dBFS RMS render, −14 dB places it
    // near −34 LUFS.
    private const float CrowdDb = -14f;

    // At the edge of a hearing ring a table reads about 6 dB under its level at 1 m.
    private const float MurmurDb = -6f;
    private const float RingEdgeLevelDb = -6f;
    private const float HeightAboveFloor = 1.15f;
    private const double FadeInSeconds = 3;

    private readonly IReadOnlyList<Table> _tables;
    private readonly Func<Vector3> _listener;
    private readonly Func<string?> _focused;
    private readonly Func<string, bool> _told;
    private readonly Func<float> _speech;
    private readonly List<AudioStreamPlayer3D> _murmurs = [];
    private readonly Fade _fade = new(FadeInSeconds, fadingIn: true);
    private AudioStreamPlayer? _crowd;
    private SceneFader? _fader;

    /// <param name="tables">Each conversation table: its group, centre and hearing radius.</param>
    /// <param name="listener">Where she stands.</param>
    /// <param name="focused">The group she is listening to, if any.</param>
    /// <param name="told">Whether a group has told her all its beats.</param>
    /// <param name="speech">How present a subtitled line is now, 0 to 1.</param>
    public HallMurmur(IEnumerable<Table> tables, Func<Vector3> listener, Func<string?> focused, Func<string, bool> told, Func<float> speech)
    {
        _tables = tables.ToList();
        _listener = listener;
        _focused = focused;
        _told = told;
        _speech = speech;
    }

    public HallMurmur()
        : this([], () => Vector3.Zero, () => null, _ => false, () => 0f)
    {
    }

    /// <summary>A conversation table to murmur at.</summary>
    public sealed record Table(string GroupId, Vector3 Centre, float Radius);

    public override void _Ready()
    {
        Name = "HallMurmur";
        _crowd = new AudioStreamPlayer { Name = "CrowdBed", Stream = Loop("party_crowd"), Bus = AudioMix.AmbienceBus };
        AddChild(_crowd);
        _crowd.VolumeDb = CrowdDb + _fade.Db;
        _crowd.Play();

        var random = new Random(67);
        for (var i = 0; i < _tables.Count; i++)
        {
            var table = _tables[i];
            var player = new AudioStreamPlayer3D
            {
                Name = $"Murmur_{table.GroupId}",
                Stream = Loop($"party_murmur_{(i % MurmurLoops) + 1}"),
                Bus = AudioMix.MurmurBus,
                AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseSquareDistance,
                UnitSize = AudioMath.UnitSizeFor(table.Radius, RingEdgeLevelDb),
                MaxDb = 0f,
                MaxDistance = table.Radius * 6f,
                AttenuationFilterDb = -24f,
                PanningStrength = 0.9f,
            };
            AddChild(player);
            player.GlobalPosition = table.Centre + new Vector3(0, HeightAboveFloor, 0);
            _murmurs.Add(player);
            Update(i, 0);
            player.Play((float)(random.NextDouble() * player.Stream.GetLength()));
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
        var fadeDb = _fade.Step(delta);
        if (_crowd is not null)
        {
            _crowd.VolumeDb = Math.Max(CrowdDb + fadeDb, AudioMath.SilenceDb);
        }

        for (var i = 0; i < _murmurs.Count; i++)
        {
            Update(i, fadeDb);
        }
    }

    private void Update(int index, float fadeDb)
    {
        var table = _tables[index];
        var player = _murmurs[index];
        var offset = _listener() - table.Centre;
        var distance = new Vector2(offset.X, offset.Z).Length();
        player.AttenuationFilterCutoffHz = MurmurMix.CutoffHz(distance, table.Radius);
        var level = MurmurMix.LevelDb(_focused() == table.GroupId, _told(table.GroupId), _speech());
        player.VolumeDb = Math.Max(MurmurDb + level + fadeDb, AudioMath.SilenceDb);
    }

    /// <summary>Keeps the party unheard while something else has the scene (the opening film), until <see cref="Raise"/>.</summary>
    public void Hold() => _fade.Restart(0, fadingIn: false);

    /// <summary>Brings the voices up over <paramref name="seconds"/>.</summary>
    public void Raise(double seconds) => _fade.Restart(seconds, fadingIn: true);

    private static AudioStream Loop(string name)
    {
        var stream = GD.Load<AudioStream>($"res://audio/prologue/{name}.ogg");
        if (stream is AudioStreamOggVorbis ogg)
        {
            ogg.Loop = true;
        }

        return stream;
    }

    private void OnFadingOut(double seconds) => _fade.Restart(seconds, fadingIn: false);
}
