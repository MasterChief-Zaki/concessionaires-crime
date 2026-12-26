using System;
using System.Collections.Generic;
using System.Linq;

namespace Concessionaire.Core.Story;

/// <summary>What is wrong between two sightings, or with the killer's visit.</summary>
public enum ContradictionKind
{
    /// <summary>One person in two places at one time.</summary>
    TwoPlaces,

    /// <summary>One person in two places too close in time to go from one to the other, even at a run.</summary>
    TooFar,

    /// <summary>Two people alone in one room at one time, and at least one of them never says so.</summary>
    UntoldMeeting,

    /// <summary>The killer's visit upstairs leaves no time alone with the glasses while they can have been poisoned.</summary>
    NoTimeToPoison,
}

/// <summary>A place where the night's text cannot be true as it stands.</summary>
/// <param name="Kind">What is wrong.</param>
/// <param name="Who">Whose movements they are.</param>
/// <param name="Other">The other person of a meeting; otherwise null.</param>
/// <param name="Where">The later place, or the room of the meeting.</param>
/// <param name="At">When the later sighting begins.</param>
public sealed record Contradiction(ContradictionKind Kind, Person Who, Person? Other, Place Where, TimeOnly At);

/// <summary>
/// Where everyone was on the night, for one killer, and whether it can all be true: nobody in two places, time enough to
/// walk between them, a meeting known to both who met, and a killer who could reach the glasses. It checks the story's
/// text; the game does not read it.
/// </summary>
public sealed class NightTimetable
{
    /// <summary>When the housekeeper set the coupes out in the office: the earliest they can have been poisoned.</summary>
    public static readonly TimeOnly GlassesSetOut = new(22, 40);

    /// <summary>When the ice came up: the latest they can have been poisoned, as the evidence tells it.</summary>
    public static readonly TimeOnly IceCameUp = new(23, 0);

    /// <summary>The least time it takes to wipe six glasses. This is our reading: the text gives no length.</summary>
    public static readonly TimeSpan TimeToPoison = TimeSpan.FromMinutes(1);

    /// <param name="killer">The run's killer.</param>
    /// <param name="wentUp">When the killer is told to have started up a stair.</param>
    /// <param name="cameDown">When the killer is told to have been down again.</param>
    /// <param name="sightings">Who was where, in any order.</param>
    public NightTimetable(Person killer, TimeOnly wentUp, TimeOnly cameDown, IEnumerable<Sighting> sightings)
    {
        ArgumentNullException.ThrowIfNull(sightings);
        Killer = killer;
        WentUp = wentUp;
        CameDown = cameDown;
        Sightings = sightings.OrderBy(s => s.From).ThenBy(s => s.To).ToList().AsReadOnly();
    }

    public Person Killer { get; }

    /// <summary>When the killer started up.</summary>
    public TimeOnly WentUp { get; }

    /// <summary>When the killer was down again.</summary>
    public TimeOnly CameDown { get; }

    /// <summary>
    /// The longest the killer can have been alone with the glasses on the visit the text tells, inside the window. Another
    /// visit, which nobody tells of, does not count.
    /// </summary>
    public TimeSpan TimeWithTheGlasses => LongestTimeAlone(
        Killer,
        Place.Office,
        WentUp > GlassesSetOut ? WentUp : GlassesSetOut,
        CameDown < IceCameUp ? CameDown : IceCameUp);

    /// <summary>Who was where, by time.</summary>
    public IReadOnlyList<Sighting> Sightings { get; }

    /// <summary>The night as the shipped text tells it.</summary>
    /// <param name="killerId">A suspect's ID: <c>gamal</c> or <c>samir</c>.</param>
    /// <exception cref="ArgumentException">Not a suspect.</exception>
    public static NightTimetable For(string killerId) => killerId switch
    {
        "gamal" => new(Person.Gamal, new(22, 50), new(23, 0), [.. NightSightings.EitherRun, .. NightSightings.GamalsRun]),
        "samir" => new(Person.Samir, new(22, 40), new(22, 45), [.. NightSightings.EitherRun, .. NightSightings.SamirsRun]),
        _ => throw new ArgumentException($"'{killerId}' is not a suspect.", nameof(killerId)),
    };

    /// <summary>Everything that cannot be true, in the order of the night. Times are read as kindly as they can be.</summary>
    public IReadOnlyList<Contradiction> Contradictions()
    {
        var found = new List<Contradiction>();
        for (var i = 0; i < Sightings.Count; i++)
        {
            var first = Sightings[i];
            foreach (var second in Sightings.Skip(i + 1))
            {
                if (first.Who == second.Who && first.Where != second.Where)
                {
                    // An "about" can turn the two round, so take whichever order leaves more time.
                    var between = Later(second.LatestStart - first.EarliestEnd, first.LatestStart - second.EarliestEnd);
                    if (between < HouseRoutes.Run(first.Where, second.Where, MayUseGrandStair(first.Who)))
                    {
                        var kind = between < TimeSpan.Zero ? ContradictionKind.TwoPlaces : ContradictionKind.TooFar;
                        found.Add(new Contradiction(kind, first.Who, null, second.Where, second.From));
                    }
                }

                // The hall is full all evening: being there together is no meeting.
                if (first.Where != Place.Hall && first.MustMeet(second)
                    && !(first.With.Contains(second.Who) && second.With.Contains(first.Who)))
                {
                    found.Add(new Contradiction(ContradictionKind.UntoldMeeting, first.Who, second.Who, second.Where, second.From));
                }
            }
        }

        if (TimeWithTheGlasses < TimeToPoison)
        {
            found.Add(new Contradiction(ContradictionKind.NoTimeToPoison, Killer, null, Place.Office, WentUp));
        }

        return found.AsReadOnly();
    }

    /// <summary>
    /// The longest <paramref name="who"/> can have been alone in <paramref name="where"/> between two times, walking
    /// there from where they were last seen and back to where they are seen next, by the minutes as told. A stair or a
    /// door is shut to them while someone stands at it whom they are told not to have passed
    /// (<see cref="Sighting.DidNotPass"/>). Someone last seen downstairs is taken to be there still, not waiting upstairs.
    /// </summary>
    public TimeSpan LongestTimeAlone(Person who, Place where, TimeOnly from, TimeOnly to)
    {
        var seen = Sightings.Where(s => s.Who == who).ToList();
        var others = Sightings.Where(s => s.Who != who && s.Where == where).ToList();
        var longest = TimeSpan.Zero;
        for (var i = 0; i <= seen.Count; i++)
        {
            var before = i > 0 ? seen[i - 1] : null;
            var after = i < seen.Count ? seen[i] : null;
            var start = Later(from.ToTimeSpan(), before?.To.ToTimeSpan() ?? TimeSpan.Zero);
            var end = Earlier(to.ToTimeSpan(), after?.From.ToTimeSpan() ?? TimeSpan.MaxValue);
            var open = WaysOpenTo(who, start, end);
            if (HouseRoutes.Quickest(before?.Where ?? Place.Hall, where, open) is not { } there
                || HouseRoutes.Quickest(where, after?.Where ?? Place.Hall, open) is not { } back)
            {
                continue;
            }

            if (before is not null)
            {
                start = Later(start, before.To.ToTimeSpan() + there);
            }

            if (after is not null)
            {
                end = Earlier(end, after.From.ToTimeSpan() - back);
            }

            foreach (var other in others)
            {
                // Company takes up its whole minute; what is left is before it or after it.
                var comes = other.From.ToTimeSpan();
                var goes = other.To.ToTimeSpan() + TimeSpan.FromMinutes(1);
                if (comes < end && goes > start)
                {
                    longest = Later(longest, Earlier(comes, end) - start);
                    start = goes;
                }
            }

            longest = Later(longest, end - start);
        }

        return longest;
    }

    /// <summary>The ways <paramref name="who"/> can have taken at some moment from <paramref name="start"/> to <paramref name="end"/>.</summary>
    private IReadOnlyCollection<Way> WaysOpenTo(Person who, TimeSpan start, TimeSpan end)
    {
        var shut = Sightings
            .Where(s => s.DidNotPass.Contains(who) && s.From.ToTimeSpan() <= start && end <= s.To.ToTimeSpan() + TimeSpan.FromMinutes(1))
            .Select(s => s.Where)
            .ToHashSet();
        return HouseRoutes.Ways
            .Where(w => (MayUseGrandStair(who) || w.By != Stair.Grand) && !(HouseRoutes.IsUpstairs(w.B) && shut.Contains(w.A)))
            .ToList();
    }

    private static TimeSpan Later(TimeSpan a, TimeSpan b) => a > b ? a : b;

    private static TimeSpan Earlier(TimeSpan a, TimeSpan b) => a < b ? a : b;

    /// <summary>
    /// The household, Gamal and whoever Metwally sends for go up the grand stair; the other guests are kept off it by the
    /// rope and the footman.
    /// </summary>
    private static bool MayUseGrandStair(Person who) => who is not (Person.Samir or Person.Nawal or Person.Yassin);
}
