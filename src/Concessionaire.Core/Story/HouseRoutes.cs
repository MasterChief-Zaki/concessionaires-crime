using System;
using System.Collections.Generic;
using System.Linq;

namespace Concessionaire.Core.Story;

/// <summary>Where the night's text puts people.</summary>
public enum Place
{
    Outside,
    Terrace,

    /// <summary>The grand hall, with the foot of the grand stair.</summary>
    Hall,
    Library,

    /// <summary>The foot of the servants' stair, by the kitchen.</summary>
    ServantsStair,

    /// <summary>The upper landing, outside the office.</summary>
    Landing,
    Office,
}

/// <summary>The two ways between the floors.</summary>
public enum Stair
{
    Grand,
    Servants,
}

/// <summary>A way between two places that touch, and how long an unhurried walk along it takes.</summary>
/// <param name="A">One end.</param>
/// <param name="B">The other end.</param>
/// <param name="Seconds">The walk, in seconds.</param>
/// <param name="By">The stair it climbs, or null on one floor.</param>
public sealed record Way(Place A, Place B, int Seconds, Stair? By = null);

/// <summary>
/// How long it takes to get about the house, for checking the night's times. The distances are measured on the layout
/// in <c>art/source/rooms/villa_layout.py</c>, at 1.3 m/s on the flat and about half that on a stair.
/// </summary>
public static class HouseRoutes
{
    /// <summary>
    /// Every way there is. Only the two stairs join the floors: the library's gallery belongs to the library and has no
    /// door to the bedroom floor.
    /// </summary>
    public static IReadOnlyList<Way> Ways { get; } =
    [
        new(Place.Outside, Place.Hall, 11),
        new(Place.Terrace, Place.Hall, 8),
        new(Place.Library, Place.Hall, 11),
        new(Place.ServantsStair, Place.Hall, 25),
        new(Place.Hall, Place.Landing, 25, Stair.Grand),
        new(Place.ServantsStair, Place.Landing, 50, Stair.Servants),
        new(Place.Landing, Place.Office, 5),
    ];

    /// <summary>Whether <paramref name="place"/> is on the upper floor.</summary>
    public static bool IsUpstairs(Place place) => place is Place.Landing or Place.Office;

    /// <summary>The quickest unhurried walk between two places.</summary>
    /// <param name="from">Where it starts.</param>
    /// <param name="to">Where it ends.</param>
    /// <param name="grandStair">False for a guest: the grand stair is roped off, with a footman at its foot.</param>
    public static TimeSpan Walk(Place from, Place to, bool grandStair = true) =>
        Quickest(from, to, Ways.Where(w => grandStair || w.By != Stair.Grand).ToList())!.Value;

    /// <summary>The quickest unhurried walk between two places by the ways in <paramref name="open"/>, or null if they do not lead there.</summary>
    internal static TimeSpan? Quickest(Place from, Place to, IReadOnlyCollection<Way> open)
    {
        var reached = new Dictionary<Place, int> { [from] = 0 };
        for (var step = 0; step < open.Count; step++)
        {
            foreach (var way in open)
            {
                Reach(way.A, way.B, way.Seconds);
                Reach(way.B, way.A, way.Seconds);
            }
        }

        return reached.TryGetValue(to, out var walk) ? TimeSpan.FromSeconds(walk) : null;

        void Reach(Place near, Place far, int seconds)
        {
            if (reached.TryGetValue(near, out var so) && (!reached.TryGetValue(far, out var known) || so + seconds < known))
            {
                reached[far] = so + seconds;
            }
        }
    }

    /// <summary>The same way at a run: half the time.</summary>
    /// <param name="from">Where it starts.</param>
    /// <param name="to">Where it ends.</param>
    /// <param name="grandStair">False for a guest, as in <see cref="Walk"/>.</param>
    public static TimeSpan Run(Place from, Place to, bool grandStair = true) => Walk(from, to, grandStair) / 2;
}
