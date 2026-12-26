using System;
using System.Collections.Generic;
using System.Globalization;
using Concessionaire.Core.Audio;
using Concessionaire.Core.Prologue;
using Concessionaire.Game.Audio;
using Concessionaire.Game.Core;
using Concessionaire.Game.Player;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Prologue;

/// <summary>
/// The opening film, before the reception: three round glasses in the office after midnight, two tall ones on a tray
/// earlier that night, and into the last drops of the third glass and out of a tall one at the party, up to Nadia's own
/// view. <see cref="FilmCut"/> says what is on when, <see cref="FilmSet"/> shows it and <see cref="FilmTitles"/> is
/// everything flat; this runs them, plays the sound, and lets the player out at once.
/// <para>
/// It has its own camera and never touches Nadia or hers. It asks nothing of the case: there may be none yet. It waits
/// under the fader, showing itself every picture once so none is late, and starts as the screen is free. However it
/// ends (played through, skipped, stopped, or broken), <see cref="Ended"/> is raised once, and the scene gives her the walk.
/// </para>
/// <para>
/// A press leaves it at once. Only the key a returning player can also hold to skip the whole prologue waits until it is
/// let go, and then a tap leaves it (<see cref="SkipLine"/>). When the prologue is skipped under it, it goes with the
/// screen: it says and plays nothing more, and nobody is given the walk.
/// </para>
/// </summary>
public sealed partial class OpeningFilm : Node
{
    /// <summary>A frame counts for at most this much of the film, so a slow one never jumps over a picture.</summary>
    public const double LongestStep = 0.1;

    /// <summary>A click this soon after the window has come back only brought it back, in milliseconds.</summary>
    private const ulong ClickReturns = 300;

    /// <summary>Leaving it dips to black for this long; then she has the walk, and the black lifts.</summary>
    private const double DipSeconds = 0.25;
    private const double LiftSeconds = 0.4;

    /// <summary>Frames each picture is shown for ahead of time, in the black.</summary>
    private const int FramesAhead = 2;

    private const float RainDb = 5f;
    private const float RainBehindDb = -14f;
    private const float PartyBelowDb = -29f;

    /// <summary>The oud comes in louder than it plays under the talk, and is in its place by the time she has the walk.</summary>
    private const float PartyLiftDb = 9f;
    private const double PartySettles = 3.4;

    private readonly NadiaController _nadia;
    private readonly RainAmbience _rain;
    private readonly HallMurmur _murmur;
    private readonly FilmSet _set;
    private readonly FilmTitles _titles;
    private readonly List<(double At, Action Do)> _cues = [];
    private AudioStreamPlayer _below = null!;
    private Tween? _belowFade;
    private SceneFader? _fader;
    private Stage _stage = Stage.Waiting;
    private double _at;
    private double _since;
    private double? _pinned;
    private int _ahead;
    private bool _partyRaised;
    private int _cue;
    private ulong _returned;

    public OpeningFilm(NadiaController nadia, RainAmbience rain, HallMurmur murmur)
    {
        _nadia = nadia;
        _rain = rain;
        _murmur = murmur;
        Cut = FilmCut.For(UiTheme.ReducedMotion);
        _set = new FilmSet(nadia);
        _titles = new FilmTitles(() => _at);
    }

    public OpeningFilm()
        : this(null!, null!, null!)
    {
    }

    private enum Stage
    {
        /// <summary>Under the fader, until the screen is free.</summary>
        Waiting,
        Playing,

        /// <summary>Skipped: dipping to black.</summary>
        Leaving,

        /// <summary>The whole prologue is left: the picture runs on in silence until the screen is dark.</summary>
        Abandoned,

        /// <summary>She has the walk; what is left of the film (its last words, the black) goes.</summary>
        Over,
    }

    /// <summary>Raised once, when the walk is the player's.</summary>
    public event Action? Ended;

    public FilmCut Cut { get; }

    /// <summary>Whether it still has the screen.</summary>
    public bool Running => _stage is not Stage.Over;

    /// <summary>Whether it has started: the screen is free, and it can be skipped.</summary>
    public bool Playing => _stage is Stage.Playing;

    /// <summary>Whether the way out of it is to be named now.</summary>
    public bool ShowsWayOut => Playing && _at >= Cut.HintFrom && _at < Cut.HintUntil;

    /// <summary>The seconds of it that have been shown.</summary>
    public double At => _at;

    /// <summary>Whether its last words are still up.</summary>
    public bool ShowsTitle => _stage is not Stage.Over || (_since <= 0 && _at < Cut.TitleUntil);

    public float SpeechPresence => _titles.SpeechPresence;

    public FilmTitles Titles => _titles;

    /// <summary>
    /// TEST TOOL (debug builds): <c>build</c> breaks the film as it is made, a number of seconds breaks it at that moment,
    /// and <c>stall</c> stops its time. However it breaks, she must have the walk.
    /// </summary>
    public static string? DebugFault { get; set; }

    public override void _Ready()
    {
        Name = "OpeningFilm";

        // After Nadia and her camera, so the last pictures are hers of the same frame.
        ProcessPriority = 10;
        if (DebugFault == "build")
        {
            throw new InvalidOperationException("The film was broken on purpose, as it was made.");
        }

        AddChild(_set);
        AddChild(_titles);
        _below = new AudioStreamPlayer
        {
            Name = "PartyBelow",
            Stream = GD.Load<AudioStream>("res://audio/prologue/party_crowd.ogg"),
            Bus = AudioMix.AmbienceBus,
            VolumeDb = AudioMath.SilenceDb,
        };
        AddChild(_below);
        _murmur.Hold();
        AudioMix.Instance?.Music.HoldParty();
        Score();
        _titles.Show(Cut, 0);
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

        _set.LetGo();
    }

    public override void _Process(double delta)
    {
        try
        {
            Step(delta);
        }
        catch (Exception exception)
        {
            GD.PushError($"[film] it broke at {_at:0.00} s and is over: {exception}");
            Stop();
            QueueFree();
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusIn || what == NotificationWMWindowFocusIn)
        {
            _returned = Time.GetTicksMsec();
        }
    }

    /// <summary>
    /// Esc, Enter, Space, the interact key, a click, or any main button of a pad leaves the film at once; but a key that
    /// can also be held here to skip the prologue says which it was only as it comes up. Until the black has lifted the
    /// film keeps such presses, so the second of two in a hurry does not put the pause card up.
    /// </summary>
    public override void _Input(InputEvent @event)
    {
        if (GameFlow.CanSkip && @event.IsAction(SkipLine.Action))
        {
            return;
        }

        var onlyReturns = @event is InputEventMouseButton && _returned > 0 && Time.GetTicksMsec() - _returned < ClickReturns;
        var lifting = _stage is Stage.Over && _since > 0;
        if ((lifting || _stage is Stage.Playing or Stage.Leaving) && !onlyReturns && IsSkip(@event))
        {
            GetViewport().SetInputAsHandled();
            Skip();
        }
    }

    public static bool IsSkip(InputEvent @event) => @event switch
    {
        InputEventKey { Pressed: true, Echo: false } key => key.IsActionPressed("interact")
            || key.Keycode is Key.Escape or Key.Enter or Key.KpEnter or Key.Space or Key.E,
        InputEventMouseButton { Pressed: true } click => click.ButtonIndex is MouseButton.Left or MouseButton.Right or MouseButton.Middle,
        InputEventJoypadButton { Pressed: true } pad => pad.ButtonIndex is JoyButton.A or JoyButton.B or JoyButton.X or JoyButton.Y or JoyButton.Start,
        _ => false,
    };

    /// <summary>Leaves the film: a dip to black, and Nadia's view with the walk.</summary>
    public void Skip()
    {
        if (_stage is not Stage.Playing)
        {
            return;
        }

        GD.Print($"[film] skipped at {_at:0.00} s");
        _stage = Stage.Leaving;
        _since = 0;
        AudioMix.Instance?.Voices.Hush();
        RaiseParty(DipSeconds + LiftSeconds);
        _titles.Clear();
    }

    /// <summary>Ends it now, whatever it was doing.</summary>
    public void Stop()
    {
        if (_stage is Stage.Over)
        {
            return;
        }

        AudioMix.Instance?.Voices.Hush();
        End();
        QueueFree();
    }

    /// <summary>TEST TOOL: holds it at a moment, so the picture can be looked at.</summary>
    public void Pin(double at) => _pinned = at;

    private void Step(double delta)
    {
        switch (_stage)
        {
            case Stage.Waiting:
                LookAhead();
                if (!SceneFader.Instance.IsBusy)
                {
                    _stage = Stage.Playing;
                    GD.Print($"[film] starts: {(Cut.Moves ? "moving" : "still")} pictures, {Cut.Length:0.0} s");
                }

                break;
            case Stage.Playing:
                Play(delta);
                break;
            case Stage.Leaving:
                _since += delta;
                _titles.Cover((float)Math.Min(1, _since / (DipSeconds * 0.6)));
                if (_since >= DipSeconds)
                {
                    _since = 0.0001;
                    End();
                }

                break;
            case Stage.Abandoned:
                RunOn(delta);
                break;
            case Stage.Over when _since > 0:
                _since += delta;
                _titles.Cover((float)Math.Max(0, 1 - (_since / LiftSeconds)));
                if (_since >= LiftSeconds)
                {
                    QueueFree();
                }

                break;
            default:
                _at += delta;
                _titles.Show(Cut, _at);
                if (_at >= Cut.TitleUntil + 0.1)
                {
                    QueueFree();
                }

                break;
        }
    }

    private void Play(double delta)
    {
        if (DebugFault != "stall")
        {
            _at = _pinned ?? (_at + Math.Min(delta, LongestStep));
        }

        if (double.TryParse(DebugFault, NumberStyles.Float, CultureInfo.InvariantCulture, out var breaks) && _at >= breaks)
        {
            throw new InvalidOperationException("The film was broken on purpose.");
        }

        while (_pinned is null && _cue < _cues.Count && _at >= _cues[_cue].At)
        {
            _cues[_cue++].Do();
        }

        if (_at < Cut.HintFrom && LookAhead())
        {
            return;
        }

        _set.Show(Cut, _at);
        _titles.Show(Cut, _at);
        if (_at >= Cut.Length)
        {
            GD.Print($"[film] played through, {_at:0.00} s");
            End();
        }
    }

    /// <summary>The screen goes dark over it, for another scene: its sound goes too, and no more of it is cued.</summary>
    private void OnFadingOut(double seconds)
    {
        if (_stage is Stage.Over or Stage.Abandoned)
        {
            return;
        }

        GD.Print($"[film] gone with the prologue at {_at:0.00} s");
        _pinned ??= _stage is Stage.Playing ? null : _at;
        _stage = Stage.Abandoned;
        FadeBelow(AudioMath.SilenceDb, seconds);
    }

    /// <summary>The picture does not freeze under the fade.</summary>
    private void RunOn(double delta)
    {
        if (_pinned is null && _at < Cut.Length)
        {
            _at = Math.Min(_at + Math.Min(delta, LongestStep), Cut.Length);
            _set.Show(Cut, _at);
            _titles.Show(Cut, _at);
        }
    }

    /// <summary>
    /// Shows itself every picture for a moment while the screen is black, so that nothing is made ready in sight; then
    /// waits at the first. Returns whether there was still one to show.
    /// </summary>
    private bool LookAhead()
    {
        var party = Cut.Part(FilmShot.Party).From;
        double[] moments = Cut.Moves ? [Cut.Length, party + 0.4, party - 0.1, 9, 6.5, 4.6] : [Cut.Length, 7, 4.6];
        var next = _ahead++ / FramesAhead;
        _set.Show(Cut, next < moments.Length ? moments[next] : 0);
        _titles.Prepare();
        return next < moments.Length;
    }

    /// <summary>The film gives up the screen, once: its pictures go, and the party is heard.</summary>
    private void End()
    {
        if (_stage is Stage.Over)
        {
            return;
        }

        if (_stage is Stage.Abandoned)
        {
            // Nobody is there any more to have the walk, or to hear the party.
            _stage = Stage.Over;
            return;
        }

        _stage = Stage.Over;
        try
        {
            RaiseParty(1);
            _rain.Swell(0, 3);
            _below.Stop();
            _set.LetGo();
        }
        catch (Exception exception)
        {
            GD.PushError($"[film] it did not end cleanly: {exception}");
        }

        // Whatever else went wrong, she has the walk.
        Ended?.Invoke();
        _set.QueueFree();
    }

    /// <summary>What is heard, and when.</summary>
    private void Score()
    {
        var number = 0L;
        foreach (var line in Cut.Spoken)
        {
            var id = ++number;
            Cue(line.At, () => Say(line, id));
        }

        var tray = Cut.Part(FilmShot.Tray);
        Cue(0, () => _rain.ComeIn(0.6));
        Cue(0, () => _rain.Swell(RainDb, 0.4));

        // Up the stair the rain is behind her and the party under her.
        Cue(tray.From, () => _rain.Swell(RainBehindDb, 0.3));
        Cue(tray.From, HearPartyBelow);
        Cue(tray.To - 0.2, () => _rain.Swell(RainDb, 0.3));
        Cue(tray.To - 0.2, () => FadeBelow(AudioMath.SilenceDb, 0.4));

        Cue(Cut.PartyHeardFrom, () => _rain.Swell(RainBehindDb, 1.8));
        Cue(Cut.PartyHeardFrom, () => RaiseParty(1.4, PartyLiftDb));
        _cues.Sort((a, b) => a.At.CompareTo(b.At));
    }

    private void Cue(double at, Action act) => _cues.Add((at, act));

    private void Say(FilmLine line, long number)
    {
        _titles.Say(line, number);
        AudioMix.Instance?.Voices.Say(line.LineId, SettingsService.Instance.CurrentLocale.Code);
    }

    private void HearPartyBelow()
    {
        _below.Play(7f);
        _below.VolumeDb = PartyBelowDb - 24f;
        FadeBelow(PartyBelowDb, 0.3);
    }

    private void FadeBelow(float db, double seconds)
    {
        _belowFade?.Kill();
        _belowFade = _below.CreateTween();
        _belowFade.TweenProperty(_below, "volume_db", db, seconds);
    }

    private void RaiseParty(double seconds, float liftDb = 0)
    {
        if (_partyRaised)
        {
            return;
        }

        _partyRaised = true;
        AudioMix.Instance?.Music.RaiseParty(seconds, liftDb, PartySettles);
        _murmur.Raise(seconds * 1.4);
    }
}
