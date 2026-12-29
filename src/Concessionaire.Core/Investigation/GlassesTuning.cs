namespace Concessionaire.Core.Investigation;

/// <summary>
/// Every number of the glasses' visits (<see cref="GlassesVisits"/>, <see cref="GlassesSpot"/>), in metres and seconds,
/// so that they can be tuned in one place after a playtest.
/// </summary>
public static class GlassesTuning
{
    // How near.

    /// <summary>They may come when the player is this near a thing, across the floor.</summary>
    public const double NearMetres = 3.0;

    /// <summary>They go when he is farther from it than this.</summary>
    public const double LeftBehindMetres = 3.6;

    /// <summary>They go when he comes closer to them than this.</summary>
    public const double TooCloseMetres = 0.45;

    /// <summary>Closer than this they would be drawn through the eye: they are gone at once.</summary>
    public const double AtTheEyeMetres = 0.22;

    /// <summary>Half the width of the front of his view, in degrees: a thing farther aside does not count as seen.</summary>
    public const double FrontDegrees = 45;

    /// <summary>A thing this far above or below his feet is on another floor.</summary>
    public const double SameFloorMetres = 2.3;

    // Where.

    /// <summary>How far to one side of the line from his eye to the thing.</summary>
    public const float SideMetres = 0.55f;

    public const float LowestMetres = 1.35f;
    public const float HighestMetres = 1.62f;

    /// <summary>How far from his eye, at the least and at the most, once they have taken shape. Farther off they are too small to be noticed.</summary>
    public const float NearestToEye = 0.7f;
    public const float FarthestFromEye = 1.7f;

    /// <summary>Each further try is this much nearer to him.</summary>
    public const float StepNearer = 0.5f;

    /// <summary>They stay on this side of the thing, never over it or past it.</summary>
    public const float ShortOfThing = 0.3f;

    /// <summary>The ball that must be free round them.</summary>
    public const float RoomRadius = 0.18f;

    /// <summary>And this much from the middle of any lamp.</summary>
    public const float LampRadius = 0.35f;

    /// <summary>With no thing to stand beside: this far ahead of him, and this far aside.</summary>
    public const float AheadMetres = 1.4f;
    public const float AheadSideMetres = 0.5f;

    /// <summary>He walks on while they take shape: this many seconds of his pace are added, so that they are not behind him by then.</summary>
    public const float LeadSeconds = 0.9f;

    /// <summary>From a person's shoulder, after a talk; and how far apart the shoulders are from the middle.</summary>
    public const float ShoulderMetres = 0.5f;
    public const float ShoulderHalfWidth = 0.22f;

    // How long and how often.

    /// <summary>A visit without a word, or with its word long said, is over after this.</summary>
    public const double StaySeconds = 9;

    /// <summary>Their word begins this long after the first light: the frame can be made out by then.</summary>
    public const double WordAfterSeconds = 1.0;

    /// <summary>After their word they stay this much longer.</summary>
    public const double AfterLineSeconds = 1.2;

    /// <summary>Between the end of one visit and a silent one.</summary>
    public const double BetweenVisits = 25;

    /// <summary>From one spoken line to the next.</summary>
    public const double BetweenLines = 25;

    public const int VisitsToPuzzle = 2;
    public const int VisitsToObject = 1;

    // The moments.

    /// <summary>The first meeting waits this long after the house is seen, for the coach's first card.</summary>
    public const double HelloAfterSeconds = 2;
    public const double FirstStepsMetres = 0.5;

    /// <summary>Walking on counts for this long after the first line.</summary>
    public const double WalkOnSeconds = 8;

    public const double RememberAfterSeconds = 3;

    /// <summary>After a panel is put away, before they come to say something about it.</summary>
    public const double AfterPanelSeconds = 1.2;

    /// <summary>A moment that finds no place, or no silence, is dropped after this.</summary>
    public const double DueSeconds = 6;

    /// <summary>And after this much even if the coach has been talking all the while.</summary>
    public const double DueAtMostSeconds = 30;

    public const int MissesToReturn = 2;
    public const int ClosesToReturn = 2;

    public const double IdleSeconds = 75;
    public const double StandingSeconds = 12;

    /// <summary>The visit after a talk is to this witness, counted by the different ones spoken to.</summary>
    public const int WitnessToVisit = 2;

    /// <summary>How much of the picture's edge does not count as seen, as a part of its width and height.</summary>
    public const float EdgeOfView = 0.06f;

    /// <summary>They come with their eyes on him, and turn to the thing after this.</summary>
    public const double TurnAfterSeconds = 2.2;

    /// <summary>And look at it for this long at least before they look at him again, once, when he has it in reach.</summary>
    public const double GlanceAfterSeconds = 4;
    public const double GlanceSeconds = 1.3;
}
