using System;
using System.Collections.Generic;
using System.Linq;

namespace Concessionaire.Core.Prologue;

/// <summary>What the opening film shows, in order.</summary>
public enum FilmShot
{
    /// <summary>Nothing yet: black, and rain on a window.</summary>
    Black,

    /// <summary>The office after midnight: the first round glass, on the desk, a last mouthful in it.</summary>
    Desk,

    /// <summary>Earlier that night: a silver tray with two tall glasses.</summary>
    Tray,

    /// <summary>The office again, along the floor: the second round glass, then the third.</summary>
    Floor,

    /// <summary>Closer, until the last drops in the third glass fill the picture.</summary>
    Drops,

    /// <summary>The party: a tall glass, then all that Nadia sees.</summary>
    Party,
}

/// <summary>One shot and when it is on screen, in seconds from the start.</summary>
public sealed record FilmPart(FilmShot Shot, double From, double To)
{
    /// <summary>How far through the shot a moment is, 0 to 1.</summary>
    public double Progress(double at) => Math.Clamp((at - From) / (To - From), 0, 1);
}

/// <summary>A line heard over the film: who says it, when it starts, and when its caption goes.</summary>
public sealed record FilmLine(string SpeakerId, string LineId, double At, double Until);

/// <summary>
/// The opening film's cut: which shot is on when, what is said over it, and when Nadia has the walk. One cut moves;
/// the other, for reduced motion, holds still pictures and goes to the party through black. Everything about the film
/// that is a matter of time is here, so it can be checked without showing it.
/// </summary>
public sealed class FilmCut
{
    /// <summary>The words over the last shot.</summary>
    public const string TitleKey = "film.opening.earlier";

    public const string Nadia = "scripted:nadia";
    public const string Investigator = "scripted:investigator";

    /// <summary>The film with a moving camera.</summary>
    public static readonly FilmCut Moving = new(
        moves: true,
        restsAt: 14.0,
        title: (11.6, 14.0),
        lines: Lines(1.3, 3.6, 7.5),
        (FilmShot.Black, 0),
        (FilmShot.Desk, 0.9),
        (FilmShot.Tray, 3.4),
        (FilmShot.Floor, 5.8),
        (FilmShot.Drops, 9.9),
        (FilmShot.Party, 11.2),
        (null, 14.5));

    /// <summary>The film in still pictures.</summary>
    public static readonly FilmCut Still = new(
        moves: false,
        restsAt: 10.6,
        title: (10.5, 13.0),
        lines: Lines(1.3, 3.6, 7.5),
        (FilmShot.Black, 0),
        (FilmShot.Desk, 0.9),
        (FilmShot.Tray, 3.4),
        (FilmShot.Floor, 5.8),
        (FilmShot.Party, 9.9),
        (null, 11.5));

    private FilmCut(bool moves, double restsAt, (double From, double Until) title, IReadOnlyList<FilmLine> lines, params (FilmShot? Shot, double At)[] cuts)
    {
        Moves = moves;
        RestsAt = restsAt;
        TitleFrom = title.From;
        TitleUntil = title.Until;
        Spoken = lines;
        Parts = [.. cuts.Zip(cuts.Skip(1), (a, b) => new FilmPart(a.Shot!.Value, a.At, b.At))];
        Length = cuts[^1].At;
    }

    /// <summary>Whether the camera moves.</summary>
    public bool Moves { get; }

    /// <summary>The shots, one after the other with nothing between them.</summary>
    public IReadOnlyList<FilmPart> Parts { get; }

    /// <summary>The lines, in order. No two are ever said at once.</summary>
    public IReadOnlyList<FilmLine> Spoken { get; }

    /// <summary>When the picture is Nadia's own view, exactly, and stays so.</summary>
    public double RestsAt { get; }

    /// <summary>When the player has the walk.</summary>
    public double Length { get; }

    /// <summary>When the words of <see cref="TitleKey"/> come, and when they go. In still pictures they stay a little into the walk.</summary>
    public double TitleFrom { get; }

    public double TitleUntil { get; }

    /// <summary>When the way to skip is shown: with the first picture. Skipping itself works from the start.</summary>
    public double HintFrom => Parts[1].From;

    /// <summary>When it goes again: it has faded out as the film ends.</summary>
    public double HintUntil => Length - 0.6;

    /// <summary>When the party is first seen. In still pictures the third glass fades to black before it, and it comes out of the black.</summary>
    public double PartyShownFrom => Parts[^1].From + (Moves ? 0 : 0.7);

    /// <summary>When the rain gives way to the party.</summary>
    public double PartyHeardFrom => Parts[^1].From - (Moves ? 1.2 : 0);

    public static FilmCut For(bool reducedMotion) => reducedMotion ? Still : Moving;

    /// <summary>The shot on screen at a moment; the first before the start, the last after the end.</summary>
    public FilmPart PartAt(double at) => Parts.LastOrDefault(p => at >= p.From) ?? Parts[0];

    public FilmPart Part(FilmShot shot) => Parts.First(p => p.Shot == shot);

    private static FilmLine[] Lines(double ordered, double tray, double third) =>
    [
        new(Investigator, "film.opening.ordered", ordered, 3.3),
        new(Nadia, "prologue.nadia.two_glasses", tray, 5.75),
        new(Investigator, "film.opening.third", third, 9.8),
    ];
}
