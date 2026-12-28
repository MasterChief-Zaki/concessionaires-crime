namespace Concessionaire.Core.Audio;

/// <summary>Which music plays.</summary>
public enum MusicCue
{
    None,

    /// <summary>The reception's oud and hand drum, in the room.</summary>
    Party,

    /// <summary>The same music, still going downstairs: dull and low through the floor.</summary>
    PartyBelow,

    /// <summary>The dead are found.</summary>
    Dread,

    /// <summary>The investigation's underscore.</summary>
    Underscore,

    /// <summary>The case is over: the debrief, or the chapter.</summary>
    Closing,
}

/// <summary>Where the game is, as far as music goes.</summary>
public enum MusicStage
{
    /// <summary>Anywhere that brings its own music or none: the menus, the opening film while it holds the music.</summary>
    Elsewhere,

    /// <summary>The prologue's reception.</summary>
    Hall,

    /// <summary>The landing and the office door.</summary>
    Upstairs,

    /// <summary>The investigation.</summary>
    House,

    /// <summary>The debrief, or the chapter that takes its place.</summary>
    Debrief,
}

/// <summary>What has happened at the stage that changes the music.</summary>
/// <param name="Stage">Where the game is.</param>
/// <param name="OnTheStair">Nadia has left the reception for the stair: the way up is the reception's last moment.</param>
/// <param name="Stumbled">Her foot has caught: the moment everything stops.</param>
/// <param name="Found">The voice in the dark has finished: the room is about to be seen.</param>
public readonly record struct MusicMoment(MusicStage Stage, bool OnTheStair = false, bool Stumbled = false, bool Found = false);

/// <summary>Chooses the music for a moment of the game.</summary>
public static class MusicCues
{
    public static MusicCue For(MusicMoment moment) => moment.Stage switch
    {
        MusicStage.Hall => moment.OnTheStair ? MusicCue.PartyBelow : MusicCue.Party,
        MusicStage.Upstairs when moment.Found => MusicCue.Dread,
        MusicStage.Upstairs => moment.Stumbled ? MusicCue.None : MusicCue.PartyBelow,
        MusicStage.House => MusicCue.Underscore,
        MusicStage.Debrief => MusicCue.Closing,
        _ => MusicCue.None,
    };

    /// <summary>
    /// Whether going from one cue to the other keeps the same music playing, so it is moved rather than
    /// restarted: the reception heard from the room, and then from upstairs.
    /// </summary>
    public static bool SameMusic(MusicCue from, MusicCue to) =>
        from == to || (IsParty(from) && IsParty(to));

    private static bool IsParty(MusicCue cue) => cue is MusicCue.Party or MusicCue.PartyBelow;
}
