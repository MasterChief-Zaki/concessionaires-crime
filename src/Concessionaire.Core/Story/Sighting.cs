using System;
using System.Collections.Generic;

namespace Concessionaire.Core.Story;

/// <summary>Everyone the night's text puts in a place at a time.</summary>
public enum Person
{
    Gamal,
    Samir,
    Metwally,

    /// <summary>The guest from Alexandria.</summary>
    Alexandrian,
    Nadia,
    Nawal,
    Yassin,

    /// <summary>The Alexandrian's driver.</summary>
    Driver,

    /// <summary>The footman at the foot of the grand stair, who keeps the slate.</summary>
    Footman,
    Housekeeper,
    KitchenBoy,

    /// <summary>Whoever brought the ice up; the text does not say.</summary>
    IceCarrier,

    /// <summary>Whoever took the telephone message on the landing; the text does not say.</summary>
    MessageTaker,
}

/// <summary>The shipped words a sighting rests on, in British English.</summary>
/// <param name="File">The file, under <c>game/content</c>.</param>
/// <param name="Id">The line's text ID; in a suspect's file, <c>knows</c> or a secret's ID.</param>
/// <param name="Words">The words, exactly as they stand in the line.</param>
public sealed record StoryWords(string File, string Id, string Words);

/// <summary>
/// Someone in a place, at a minute or through a stretch of them (<see cref="From"/> to <see cref="To"/>). A time told to
/// the minute may lie anywhere within that minute, and an "about" (<see cref="IsAbout"/>) five minutes either side.
/// </summary>
public sealed record Sighting(Person Who, Place Where, TimeOnly From, TimeOnly To)
{
    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    /// <summary>Someone in a place at one minute.</summary>
    public Sighting(Person who, Place where, TimeOnly at)
        : this(who, where, at, at)
    {
    }

    /// <summary>Whether the text says "about".</summary>
    public bool IsAbout { get; init; }

    /// <summary>Whom this person is said to have been with, or to have seen there.</summary>
    public IReadOnlyList<Person> With { get; init; } = [];

    /// <summary>
    /// Who is told not to have gone in or up past this person in all that time: by the stair they stood at, or from the
    /// landing into the office.
    /// </summary>
    public IReadOnlyList<Person> DidNotPass { get; init; } = [];

    /// <summary>Where the shipped text says so.</summary>
    public IReadOnlyList<StoryWords> Told { get; init; } = [];

    /// <summary>The latest this person can have come.</summary>
    internal TimeSpan LatestStart => From.ToTimeSpan() + Minute + Give;

    /// <summary>The earliest this person can have left.</summary>
    internal TimeSpan EarliestEnd => To.ToTimeSpan() - Give;

    private TimeSpan Give => IsAbout ? 5 * Minute : TimeSpan.Zero;

    /// <summary>Whether the two are in the same place together however their times are read.</summary>
    internal bool MustMeet(Sighting other) =>
        Where == other.Where && Who != other.Who
        && (From == To, other.From == other.To) switch
        {
            (true, true) => false,
            (true, false) => other.Covers(this),
            (false, true) => Covers(other),
            _ => Max(LatestStart, other.LatestStart) < Min(EarliestEnd, other.EarliestEnd),
        };

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;

    /// <summary>Whether this person is surely there through all the time <paramref name="moment"/> may mean.</summary>
    private bool Covers(Sighting moment) => LatestStart <= moment.EarliestEnd && moment.LatestStart <= EarliestEnd;
}
