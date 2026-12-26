using System;
using System.Collections.Generic;

namespace Concessionaire.Core.Prologue;

/// <summary>
/// Nadia's own evening in the hall: the lines she says to herself and when, and Madame Nawal's earring at the foot of
/// the stair.
/// <list type="bullet">
/// <item>She speaks as she sets off with her tray, and after three of the tables. At Gamal's she says nothing.</item>
/// <item>The player may pick the earring up from the start, and only until Nawal has said that hers is gone or Gamal that
/// it is past nine: those two are the only clocks in the hall, and by then it was in her pocket. What counts is that the
/// player has heard them out: the earring lies beside Nawal's table, and to walk up to it is to set her talking.</item>
/// <item>If the player leaves it lying, she took it without them. It stops glinting, leaves the floor once nobody
/// is looking (<see cref="LoseSight"/>), and what she says after Nawal's table tells the player she has it. Nothing
/// that follows depends on whose hand it was.</item>
/// </list>
/// </summary>
public sealed class NadiaEvening
{
    public const string StartLine = "prologue.nadia.start";
    public const string LadyLine = "prologue.nadia.lady";
    public const string EarringLine = "prologue.nadia.earring";
    public const string NawalLine = "prologue.nadia.nawal1";
    public const string KeepLine = "prologue.nadia.nawal2";
    public const string SamirLine = "prologue.nadia.samir";

    /// <summary>Upstairs, as she sets off for the office with the tray.</summary>
    public const string TwoGlassesLine = "prologue.nadia.two_glasses";

    /// <summary>At the office door, aloud, before she trips.</summary>
    public const string OrderLine = "prologue.nadia.order";

    /// <summary>Nawal misses her earring.</summary>
    public const string EarringGoneLine = "prologue.g3.beat1";

    /// <summary>Gamal says that it is past nine.</summary>
    public const string PastNineLine = "prologue.g1.beat2";

    /// <summary>The tables she has something to say after.</summary>
    public const string SamirsTable = "g2", NawalsTable = "g3", LadysTable = "g4";

    /// <summary>From when the player has the walk to her first line.</summary>
    public const double StartAfter = 0.8;

    /// <summary>A remark on something is not worth making this much later.</summary>
    private const double Stale = 10;

    /// <summary>The earring lies within earshot of the lady's table, so she may have to hear that out before she says a word of it.</summary>
    private const double EarringStale = 25;

    /// <summary>From the moment it is in her hand to the word.</summary>
    private const double EarringAfter = 0.4;

    private readonly PrologueDirector _director;
    private bool _started;
    private bool _nawalHeard;
    private bool _saidWhose;

    public NadiaEvening(PrologueDirector director, NadiaAsides asides)
    {
        ArgumentNullException.ThrowIfNull(director);
        ArgumentNullException.ThrowIfNull(asides);
        _director = director;
        Asides = asides;
        director.BeatHeard += OnBeatHeard;
        director.GroupComplete += OnGroupComplete;
    }

    /// <summary>What she says to herself.</summary>
    public NadiaAsides Asides { get; }

    /// <summary>Whether the earring still lies on the floor.</summary>
    public bool EarringOnFloor { get; private set; } = true;

    /// <summary>Whether the player may still pick it up (and it still glints).</summary>
    public bool CanPickUpEarring => EarringOnFloor && !IsTooLate;

    /// <summary>Whether Nawal or Gamal has been heard to say it, so that the earring must have gone by now.</summary>
    public bool IsTooLate { get; private set; }

    /// <summary>Raised when the earring leaves the floor: true if the player picked it up.</summary>
    public event Action<bool>? EarringGone;

    /// <summary>Call every frame; <paramref name="hasTheWalk"/> while the player can walk her about.</summary>
    public void Update(bool hasTheWalk)
    {
        if (hasTheWalk && !_started)
        {
            _started = true;
            Asides.Think([StartLine], after: StartAfter, staleAfter: Stale);
        }

        Asides.Update(_director.FocusedGroupId, _director.FocusedGroupId is { } group && _director.HasUnheard(group), !_director.IsAllComplete);
        _director.AmbientHeldUntil = Asides.HoldsUntil;
    }

    /// <summary>The player picks the earring up. False, and nothing happens, when it is too late or it has gone.</summary>
    public bool PickUpEarring()
    {
        if (!CanPickUpEarring)
        {
            return false;
        }

        Asides.Think([EarringLine], after: EarringAfter, staleAfter: EarringStale, atOnce: true);
        LeaveFloor(byPlayer: true);
        return true;
    }

    /// <summary>The earring is out of the player's sight. If it is too late to pick it up, she has it now.</summary>
    public void LoseSight()
    {
        if (EarringOnFloor && IsTooLate)
        {
            LeaveFloor(byPlayer: false);
        }
    }

    /// <summary>
    /// She goes up the stair, and nobody in the hall sees her again. Returns what she has not had the time to say about the
    /// earring: a player who hurries up from Nawal's table is upstairs before she has done. She says it there.
    /// </summary>
    public IReadOnlyList<string> LeaveHall()
    {
        LoseSight();
        return Asides.StillToSay;
    }

    private void LeaveFloor(bool byPlayer)
    {
        EarringOnFloor = false;
        EarringGone?.Invoke(byPlayer);
        SayWhoseItIs();
    }

    private void OnBeatHeard(BeatHeardEvent heard) => IsTooLate |= heard.Beat.LineId is EarringGoneLine or PastNineLine;

    private void OnGroupComplete(string group)
    {
        switch (group)
        {
            case LadysTable:
                Asides.Think([LadyLine], staleAfter: Stale);
                break;
            case SamirsTable:
                Asides.Think([SamirLine], staleAfter: Stale);
                break;
            case NawalsTable:
                _nawalHeard = true;
                SayWhoseItIs();
                break;
        }
    }

    /// <summary>Once Nawal has said whose it is and it is in her pocket. She insists, for a player who left it learns it here.</summary>
    private void SayWhoseItIs()
    {
        if (_nawalHeard && !EarringOnFloor && !_saidWhose)
        {
            _saidWhose = true;
            Asides.Think([NawalLine, KeepLine], insists: true);
        }
    }
}
