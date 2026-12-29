using System;
using System.Collections.Generic;
using System.Linq;

namespace Concessionaire.Core.Closing;

/// <summary>When one piece of a page is written.</summary>
public readonly record struct Writing(double From, double To)
{
    /// <summary>How much of it stands on the page at <paramref name="time"/>, 0 to 1.</summary>
    public double At(double time) => To <= From ? (time >= To ? 1 : 0) : Math.Clamp((time - From) / (To - From), 0, 1);
}

/// <summary>
/// The timetable of the chapter's film: the shut book, the opening, the leaves that pass, the empty double page, then the
/// first two pages as they are written. After it the book is the player's.
/// </summary>
public static class ChapterFilm
{
    public const double Opens = 3.5;
    public const double Open = 4.3;
    public const double LeavesPassed = 6.3;
    public const double TitleFrom = 8;
    public const double TitleTo = 9.6;
    public const double SecondPage = 17;

    /// <summary>The whole film.</summary>
    public const double Seconds = 25;

    /// <summary>How many leaves pass, and how long each one takes.</summary>
    public const int Leaves = 3;
    public const double LeafSeconds = 0.95;

    /// <summary>The hand rests this long between two pieces.</summary>
    private const double Rest = 0.35;

    /// <summary>A short line takes a little longer than its letters ask for.</summary>
    private const double Start = 14;

    /// <summary>When leaf <paramref name="index"/> starts to turn. They follow close on one another.</summary>
    public static double LeafFrom(int index) => Open + (index * (LeavesPassed - Open - LeafSeconds) / (Leaves - 1));

    /// <summary>
    /// When each piece of the first double page is written, from the number of letters in each: the title first, then the
    /// rest of the first page, then the second.
    /// </summary>
    public static (IReadOnlyList<Writing> First, IReadOnlyList<Writing> Second) Written(IReadOnlyList<int> first, IReadOnlyList<int> second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        return ([new(TitleFrom, TitleTo), .. Share([.. first.Skip(1)], TitleTo + Rest, SecondPage - Rest)], Share(second, SecondPage, Seconds - Rest));
    }

    private static List<Writing> Share(IReadOnlyList<int> letters, double from, double to)
    {
        var writings = new List<Writing>(letters.Count);
        if (letters.Count == 0)
        {
            return writings;
        }

        var rest = Math.Min(Rest, (to - from) / (letters.Count * 3));
        var second = (to - from - (rest * (letters.Count - 1))) / letters.Sum(n => n + Start);
        foreach (var n in letters)
        {
            var end = from + ((n + Start) * second);
            writings.Add(new(from, end));
            from = end + rest;
        }

        return writings;
    }
}
