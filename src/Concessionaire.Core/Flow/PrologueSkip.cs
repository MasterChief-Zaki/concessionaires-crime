using System;

namespace Concessionaire.Core.Flow;

/// <summary>What is on the screen, as far as the skip is concerned.</summary>
public enum SkipMoment
{
    /// <summary>There is nothing to skip, or no right to: a first prologue, an end card, any other scene.</summary>
    None,

    /// <summary>The prologue is loading and the screen is alive.</summary>
    Loading,

    /// <summary>The scene is being put on the screen: frames are long and the line cannot move.</summary>
    Frozen,

    /// <summary>The film the prologue opens with is running.</summary>
    Film,

    /// <summary>The prologue is being played.</summary>
    Playing,

    /// <summary>The prologue is there, but a card lies over it or the window is not in front.</summary>
    Covered,
}

/// <summary>How the line that names the key is shown.</summary>
public enum SkipLight
{
    Hidden,
    Dimmed,
    Lit,
}

/// <summary>
/// Skipping the prologue without stopping it: a key held for <see cref="HoldSeconds"/>, and a line at the edge of the
/// screen that names it. The line shows while the prologue loads, through its film and in the first
/// <see cref="ShowSeconds"/> of play, then goes by itself; a short press later on answers with a dab of paint and brings
/// it back for <see cref="ReturnSeconds"/>. The hold works whether the line shows or not, until the last moment of the
/// prologue.
/// <para>
/// Over the film the same key also leaves the film alone, by a tap: a press made and let go there within
/// <see cref="TapSeconds"/> (<see cref="Tapped"/>). One held longer was meant for the prologue, and let go it changes
/// nothing.
/// </para>
/// <para>
/// Only a press that began while the skip was there counts, so the key that chose New case does nothing. Letting go
/// takes the paint off. No frame counts for more than <see cref="LongestFrame"/>, so one that stands still cannot
/// finish a hold; while the scene is being put up none counts, and a hold goes on once it moves.
/// </para>
/// <para>
/// The scenes of the closing steps are left by the same hold. One that wants no words on its first picture has the line
/// unnamed (<see cref="Reset"/>): it then shows only after a press.
/// </para>
/// </summary>
public sealed class PrologueSkip
{
    public const double HoldSeconds = 1.0;
    public const double ShowSeconds = 6.0;
    public const double ReturnSeconds = 3.0;
    public const double LongestFrame = 0.15;

    /// <summary>Let go before this, a press was a tap; after it, a hold that was given up.</summary>
    public const double TapSeconds = 0.5;

    /// <summary>The paint a press lays at once, so that a tap is seen to have been felt.</summary>
    public const double Dab = 0.1;

    private double _held;
    private double _played;
    private double _returned;
    private bool _pressed;
    private bool _ready;
    private bool _overFilm;

    /// <summary>How the line is shown now.</summary>
    public SkipLight Light { get; private set; }

    /// <summary>How much of the stroke is painted, 0 to 1: 0 with the key up, 1 once the hold is complete.</summary>
    public double Paint { get; private set; }

    /// <summary>A press that counts is being held: a scene change under way waits for it to end.</summary>
    public bool Holding => _pressed && !Done;

    /// <summary>The hold is long enough to be meant, and no longer a tap: the paint may be heard.</summary>
    public bool Meant => _pressed && _held >= Dab * HoldSeconds;

    /// <summary>In this frame a tap over the film ended: the film is to go, and nothing else.</summary>
    public bool Tapped { get; private set; }

    /// <summary>The hold was completed. Nothing more happens until <see cref="Reset"/>.</summary>
    public bool Done { get; private set; }

    /// <summary>A new run: the line shows again from the start, or only after a press if it is not to be <paramref name="named"/>.</summary>
    public void Reset(bool named = true)
    {
        _held = _returned = 0;
        _played = named ? 0 : ShowSeconds;
        _pressed = _ready = false;
        Paint = 0;
        Light = SkipLight.Hidden;
        Tapped = false;
        Done = false;
    }

    /// <summary>The window is left: a key that was down is no press any more, and counts again once it was let go.</summary>
    public void Forget() => _pressed = _ready = false;

    /// <summary>One frame. True once: in the frame that completes the hold.</summary>
    public bool Tick(double seconds, SkipMoment moment, bool keyDown)
    {
        Tapped = false;
        if (Done)
        {
            return false;
        }

        var step = moment == SkipMoment.Frozen ? 0 : Math.Clamp(seconds, 0, LongestFrame);
        var listening = moment is SkipMoment.Loading or SkipMoment.Frozen or SkipMoment.Film or SkipMoment.Playing;
        if (moment == SkipMoment.Playing)
        {
            _played += step;
            _returned = Math.Max(0, _returned - step);
        }

        if (!listening)
        {
            // The key must be let go and pressed again once the prologue is back.
            _pressed = _ready = false;
        }
        else if (!keyDown)
        {
            if (_pressed)
            {
                Tapped = _overFilm && moment == SkipMoment.Film && _held < TapSeconds;
                _returned = ReturnSeconds;
            }

            _pressed = false;
            _ready = true;
        }
        else if (_pressed)
        {
            _held += step;
        }
        else if (_ready)
        {
            _pressed = true;
            _overFilm = moment == SkipMoment.Film;
            _held = 0;
        }

        if (_pressed && _held >= HoldSeconds - 1e-9)
        {
            Done = true;
            Paint = 1;
            return true;
        }

        Paint = _pressed ? Math.Max(Dab, _held / HoldSeconds) : 0;
        Light = LightFor(moment);
        return false;
    }

    /// <summary>The stroke with reduced motion: four whole steps, the last only when the hold is complete.</summary>
    public static double InSteps(double paint) => paint switch
    {
        <= 0 => 0,
        >= 1 => 1,
        _ => (Math.Floor(paint * 3) + 1) / 4,
    };

    private SkipLight LightFor(SkipMoment moment)
    {
        var due = _pressed || _played < ShowSeconds || _returned > 0;
        return moment switch
        {
            SkipMoment.Film => SkipLight.Lit,
            SkipMoment.Loading or SkipMoment.Playing when due => SkipLight.Lit,
            SkipMoment.Frozen when due => SkipLight.Dimmed,
            _ => SkipLight.Hidden,
        };
    }
}
