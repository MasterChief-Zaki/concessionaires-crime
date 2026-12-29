using System;
using System.Collections.Generic;
using Concessionaire.Core.Audio;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Prologue;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Audio;

/// <summary>
/// The music of the game in play, a child of <see cref="AudioMix"/>. It follows the running scene and chooses the
/// cue (<see cref="MusicCues"/>), so no scene file knows about it. Each cue has one voice, and a change crosses from
/// one voice to the other, so no track is ever doubled. It plays on the Music bus: it follows the sliders, ducks
/// under speech, fades with the screen when a scene is left, and holds with the scene on pause.
/// <para>
/// The reception's music is the exception to the fade: it carries on while Nadia climbs the stair, and from the
/// landing it is heard through the floor (the Party bus's low-pass) until she stumbles.
/// </para>
/// <para>The menus keep their own <see cref="MenuMusic"/>.</para>
/// </summary>
public partial class SceneMusic : Node
{
    /// <summary>How long the reception takes to sink through the floor as she climbs.</summary>
    private const double StairSeconds = 2.2;

    /// <summary>The stumble cuts the music, quickly but not with a click.</summary>
    private const double StumbleSeconds = 0.18;

    private const double CueSeconds = 1.6;

    /// <summary>How long the voice in the dark takes, if it is not recorded.</summary>
    private const double VoiceSeconds = 5.0;

    private const float OpenHz = 20500f;
    private const float BelowHz = 420f;
    private const float BelowDb = -3f;
    private const float HushDb = -40f;
    private const double HushSeconds = 0.6;

    // Levels are before the sliders, the ducking and the lift on Master (AudioMix); each note gives the track as measured (EBU R128).
    private static readonly Dictionary<MusicCue, Track> Tracks = new()
    {
        // −11.8 LUFS, peak +0.2 dBFS: played near −24 LUFS. After the drone and the reed the oud and hand drum
        // repeat every 36 s; the loop turns there, just before the bar, and never reaches the track's ending.
        [MusicCue.Party] = new Track("res://audio/prologue/party_oud.mp3", -12.2f, 2, new MusicLoop(from: 19.3, to: 55.3, crossfade: 1), Bus: AudioMix.PartyBus),

        // −14.1 LUFS, peak −0.7 dBFS: played near −18 LUFS. A rumble, then a blast 3.5 s in. It plays once.
        [MusicCue.Dread] = new Track("res://audio/prologue/discovery_dread.mp3", -4f, 0.5),

        // −12.6 LUFS, peak 0 dBFS: played near −27 LUFS. It rises from a drone and sinks back, so it plays
        // whole, and then leaves the house to the rain for a while before it comes again.
        [MusicCue.Underscore] = new Track("res://audio/investigation/suspense_underscore.mp3", -14.4f, 2, Rest: 40),

        // −16.5 LUFS and even throughout: played near −23 LUFS, for little else sounds in the debrief or the chapter.
        [MusicCue.Closing] = new Track("res://audio/investigation/closing.ogg", -6.5f, 3, Rest: 6),
    };

    private readonly Dictionary<MusicCue, Voice> _voices = [];
    private MusicCue _cue = MusicCue.None;
    private Node? _scene;
    private SceneFader? _fader;
    private PrologueScene? _hall;
    private DiscoveryScene? _door;
    private bool _onTheStair;
    private bool _stumbled;
    private double? _foundIn;
    private bool _leaving;
    private bool _held;
    private double _raiseSeconds = CueSeconds;
    private double _startAt;
    private float _below;
    private float _liftDb;
    private double _liftSeconds;
    private double _lifted;
    private float _hush;

    /// <summary>Set while something in the room makes music of its own: the scene's music gives way, and comes back after.</summary>
    public bool Hushed { get; set; }

    /// <summary>The music playing, or on its way in.</summary>
    public MusicCue Cue => _cue;

    /// <summary>
    /// Keeps the reception silent while something else has the scene (the opening film), until
    /// <see cref="RaiseParty"/>. Leaving the reception lets go by itself.
    /// </summary>
    public void HoldParty()
    {
        _held = true;
        if (MusicCues.SameMusic(_cue, MusicCue.Party))
        {
            Change(MusicCue.None, StumbleSeconds);
        }
    }

    /// <summary>
    /// Lets the reception's music in over <paramref name="seconds"/>, at the oud's groove rather than the slow opening.
    /// With <paramref name="liftDb"/> it comes in that much louder than it plays under the talk, and settles to its place
    /// over the <paramref name="liftSeconds"/> after that.
    /// </summary>
    public void RaiseParty(double seconds, float liftDb = 0, double liftSeconds = 0)
    {
        _held = false;
        _raiseSeconds = Math.Max(seconds, 0);
        _liftDb = liftDb;
        _liftSeconds = Math.Max(liftSeconds, 0.01);
        _lifted = -_raiseSeconds;
        _startAt = Tracks[MusicCue.Party].Loop!.From;
    }

    public override void _Ready()
    {
        Name = "SceneMusic";
        ProcessMode = ProcessModeEnum.Pausable;
    }

    public override void _ExitTree()
    {
        Leave();
        if (_fader is not null)
        {
            _fader.FadingOut -= OnFadingOut;
            _fader = null;
        }
    }

    public override void _Process(double delta)
    {
        // The fader is an autoload after this one: it is there by the first frame.
        if (_fader is null)
        {
            _fader = SceneFader.Instance;
            _fader.FadingOut += OnFadingOut;
        }

        Follow();
        if (_foundIn is { } wait)
        {
            _foundIn = Math.Max(wait - delta, 0);
        }

        // While the screen goes dark the scene is still there: its music must not come back.
        if (!_leaving)
        {
            Change(MusicCues.For(Moment()), _onTheStair ? StairSeconds : _raiseSeconds);
        }

        SinkThroughTheFloor(delta);
        _lifted += delta;
        _hush = Mathf.MoveToward(_hush, Hushed ? 1f : 0f, (float)(delta / HushSeconds));
        var party = (BelowDb * _below) + (_liftDb * (1f - Mathf.SmoothStep(0f, 1f, (float)(_lifted / Math.Max(_liftSeconds, 0.01)))));
        foreach (var voice in _voices.Values)
        {
            voice.Process(delta, MusicCues.SameMusic(voice.Cue, MusicCue.Party) ? party : HushDb * _hush);
        }
    }

    /// <summary>Takes up the running scene when it changes.</summary>
    private void Follow()
    {
        var scene = GetTree().CurrentScene;
        if (scene == _scene || scene is null)
        {
            return;
        }

        Leave();
        _scene = scene;
        _leaving = false;
        _onTheStair = false;
        _stumbled = false;
        _foundIn = null;
        _raiseSeconds = CueSeconds;
        _startAt = 0;
        _hall = PrologueScene.Current;
        if (_hall is not null)
        {
            _hall.Finished += OnHallFinished;
        }

        _door = DiscoveryScene.Current;
        if (_door is not null)
        {
            _held = false;
            _door.Beat += OnDoorBeat;
            Load(MusicCue.Dread);
        }

        if (_hall is null && _door is null)
        {
            _held = false;
        }
    }

    private void Leave()
    {
        if (_hall is not null && IsInstanceValid(_hall))
        {
            _hall.Finished -= OnHallFinished;
        }

        if (_door is not null && IsInstanceValid(_door))
        {
            _door.Beat -= OnDoorBeat;
        }

        _hall = null;
        _door = null;
    }

    private MusicMoment Moment()
    {
        var stage = _held ? MusicStage.Elsewhere
            : PrologueScene.Current is not null ? MusicStage.Hall
            : DiscoveryScene.Current is not null ? MusicStage.Upstairs
            : InvestigationScene.Current is not null ? MusicStage.House
            : _scene?.SceneFilePath is DebriefScreen.ScenePath or GameFlow.ChapterScene ? MusicStage.Debrief

            // Between the reception and the landing no scene is up: the music carries over the gap.
            : _onTheStair ? MusicStage.Hall
            : MusicStage.Elsewhere;

        // The cards mean the room is seen, even if the voice in the dark was lost to a fault.
        return new MusicMoment(stage, _onTheStair, _stumbled, _foundIn is <= 0 || (_door is not null && IsInstanceValid(_door) && _door.Card is not null));
    }

    private void OnHallFinished() => _onTheStair = true;

    private void OnDoorBeat(string beat)
    {
        switch (beat)
        {
            case "stumble":
                _stumbled = true;
                _raiseSeconds = StumbleSeconds;
                break;
            case "voice":
                // The track's blast comes a few seconds in: it starts as his line ends, and lands as the black lifts.
                _foundIn = AudioMix.Instance?.Voices.SecondsFor(DiscoveryScene.AfterLine, SettingsService.Instance.CurrentLocale.Code) ?? VoiceSeconds;
                break;
        }
    }

    /// <summary>Everything goes out with the screen, except the reception as she takes the stair: that is carried up.</summary>
    private void OnFadingOut(double seconds)
    {
        if (_onTheStair && _hall is not null)
        {
            return;
        }

        _leaving = true;
        Change(MusicCue.None, seconds);
    }

    private void Change(MusicCue cue, double seconds)
    {
        if (cue == _cue)
        {
            return;
        }

        var same = MusicCues.SameMusic(_cue, cue);
        var from = _cue;
        _cue = cue;
        if (same)
        {
            return;
        }

        if (Find(from) is { } outgoing)
        {
            outgoing.FadeOut(seconds);
        }

        if (cue == MusicCue.None)
        {
            return;
        }

        var track = Tracks[Key(cue)];
        Load(Key(cue)).FadeIn(_startAt > 0 ? seconds : track.FadeIn, _startAt);
        _startAt = 0;
        if (MusicCues.SameMusic(cue, MusicCue.Party))
        {
            _below = cue == MusicCue.PartyBelow ? 1f : 0f;
        }
    }

    /// <summary>Moves the reception between the room and the floor below, along the climb.</summary>
    private void SinkThroughTheFloor(double delta)
    {
        var target = _cue == MusicCue.Party ? 0f : _cue == MusicCue.PartyBelow ? 1f : _below;
        _below = Mathf.MoveToward(_below, target, (float)(delta / StairSeconds));
        var bus = AudioServer.GetBusIndex(AudioMix.PartyBus);
        if (bus < 0 || AudioServer.GetBusEffect(bus, 0) is not AudioEffectLowPassFilter filter)
        {
            return;
        }

        // Even steps in pitch, not in hertz, so the change is heard all the way down. The filter is always on, wide open
        // in the room: switched on under the music it would start from nothing, which is a click.
        filter.CutoffHz = OpenHz * Mathf.Pow(BelowHz / OpenHz, _below);
    }

    /// <summary>The voices are kept by track: the reception has one, wherever it is heard from.</summary>
    private static MusicCue Key(MusicCue cue) => cue == MusicCue.PartyBelow ? MusicCue.Party : cue;

    private Voice? Find(MusicCue cue) => _voices.GetValueOrDefault(Key(cue));

    private Voice Load(MusicCue cue)
    {
        if (!_voices.TryGetValue(cue, out var voice))
        {
            voice = new Voice(this, cue, Tracks[cue]);
            _voices.Add(cue, voice);
        }

        return voice;
    }

    /// <param name="Path">The file.</param>
    /// <param name="LevelDb">Its level in the mix.</param>
    /// <param name="FadeIn">How long it takes to come in when it starts from the top.</param>
    /// <param name="Loop">Where it turns round, or null if it plays to its end.</param>
    /// <param name="Rest">With no loop, how long the house is quiet before it plays again; null plays it once.</param>
    /// <param name="Bus">Where it plays; the Music bus if not given.</param>
    private sealed record Track(string Path, float LevelDb, double FadeIn, MusicLoop? Loop = null, double? Rest = null, string? Bus = null);

    /// <summary>One track playing: its fade, its loop or its rests. A looped track hands over between two players.</summary>
    private sealed class Voice
    {
        private readonly Track _track;
        private readonly AudioStreamPlayer[] _players;
        private readonly Fade _fade = new(1, fadingIn: true);
        private int _current;
        private double? _handOverAt;
        private double _rested;
        private bool _on;

        public Voice(Node owner, MusicCue cue, Track track)
        {
            Cue = cue;
            _track = track;
            var stream = GD.Load<AudioStream>(track.Path);
            _players = new AudioStreamPlayer[track.Loop is null ? 1 : 2];
            for (var i = 0; i < _players.Length; i++)
            {
                _players[i] = new AudioStreamPlayer { Name = $"{cue}_{i}", Stream = stream, Bus = track.Bus ?? AudioMix.MusicBus };
                owner.AddChild(_players[i]);
            }
        }

        public MusicCue Cue { get; }

        /// <summary>Brings the track in: from the top (or <paramref name="at"/>), or back up if it was still on its way out.</summary>
        public void FadeIn(double seconds, double at)
        {
            _fade.Restart(seconds, fadingIn: true);
            if (_on)
            {
                return;
            }

            _fade.Restart(0, fadingIn: false);
            _fade.Restart(seconds, fadingIn: true);
            _on = true;
            _current = 0;
            _handOverAt = null;
            _rested = 0;
            Apply(_players[0], 0f, 0f);
            _players[0].Play((float)at);
        }

        public void FadeOut(double seconds) => _fade.Restart(seconds, fadingIn: false);

        public void Process(double delta, float offsetDb)
        {
            if (!_on)
            {
                return;
            }

            _fade.Step(delta);
            if (_fade.Done && !_fade.FadingIn)
            {
                foreach (var player in _players)
                {
                    player.Stop();
                }

                _on = false;
                return;
            }

            if (_track.Loop is { } loop)
            {
                Turn(loop, offsetDb);
                return;
            }

            Apply(_players[0], 1f, offsetDb);
            Rest(delta);
        }

        /// <summary>Hands the loop from one player to the other, on the track's own clock rather than the game's.</summary>
        private void Turn(MusicLoop loop, float offsetDb)
        {
            // A frame long enough to swallow the end of the track leaves the player stopped at 0.
            var position = _players[_current].Playing ? _players[_current].GetPlaybackPosition() : loop.To;
            if (loop.IsDue(position))
            {
                _current = 1 - _current;
                position = loop.NextStart(position);
                _handOverAt = position;
                Apply(_players[_current], 0f, offsetDb);
                _players[_current].Play((float)position);
            }

            if (_handOverAt is not { } from)
            {
                Apply(_players[_current], 1f, offsetDb);
                return;
            }

            var (outgoing, incoming) = loop.Gains(position - from);
            Apply(_players[_current], incoming, offsetDb);
            Apply(_players[1 - _current], outgoing, offsetDb);
            if (incoming >= 1f)
            {
                _players[1 - _current].Stop();
                _handOverAt = null;
            }
        }

        /// <summary>Once the track has ended, waits out its rest and plays it again; without a rest it is over.</summary>
        private void Rest(double delta)
        {
            if (_track.Rest is not { } rest || _players[0].Playing)
            {
                return;
            }

            _rested += delta;
            if (_rested >= rest)
            {
                _rested = 0;
                _players[0].Play();
            }
        }

        private void Apply(AudioStreamPlayer player, float gain, float offsetDb) =>
            player.VolumeDb = Math.Max(AudioMath.ChainDb(_track.LevelDb, offsetDb, _fade.Db, AudioMath.GainToDb(gain)), AudioMath.SilenceDb);
    }
}
