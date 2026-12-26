using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Concessionaire.Core.Story;
using Xunit;

namespace Concessionaire.Core.Tests.Story;

/// <summary>The night as the shipped text tells it: can it all be true, for each killer?</summary>
public sealed class NightTimetableTests
{
    private static readonly string[] Killers = ["gamal", "samir"];

    /// <summary>Times the timetable leaves out on purpose: the file, the text ID, some of its words, and why.</summary>
    private static readonly (string File, string Id, string Words, string Why)[] LeftOut =
    [
        (ShippedText.Strings, "a.nawal.t2", "before nine", "no minute of its own: Nadia picks the earring up at ten to nine"),
        (ShippedText.SimpleMachines, "sm.q.nawal.samir", "before eleven", "a question"),
        ("investigation/agents/samir.json", "knows", "At about nine you asked Metwally, quietly, for money", "no place told"),
        ("prologue/agents/samir.json", "knows", "At about nine you asked Metwally, quietly, for money", "no place told"),
        ("investigation/agents/samir.json", "s.samir.silence", "At about nine tonight you asked him", "no place told"),
        ("investigation/agents/gamal.json", "s.gamal.window", "you were away from the hall", "says where he was not"),
        ("investigation/agents/samir.json", "s.samir.window", "you were away from the hall", "says where he was not"),
    ];

    private static readonly Regex Clock = new(
        @"\b\d{1,2}[:.]\d\d\b|\b(half|quarter|five|ten|twenty) (past|to) (eight|nine|ten|eleven|twelve|midnight)\b"
        + @"|\b(at|about|until|before|by|after|since|from|between) (eight|nine|ten|eleven|twelve)\b"
        + @"|\b(eight|nine|ten|eleven|twelve) o['’]clock\b",
        RegexOptions.IgnoreCase);

    [Theory]
    [InlineData("gamal")]
    [InlineData("samir")]
    public void The_night_holds_together(string killer)
    {
        Assert.Empty(NightTimetable.For(killer).Contradictions());
    }

    [Theory]
    [InlineData("gamal")]
    [InlineData("samir")]
    public void Gamal_goes_up_only_when_the_three_are_past_help(string killer)
    {
        var night = NightTimetable.For(killer);
        var lastAlive = night.Sightings.Where(s => s is { Who: Person.Nadia, Where: Place.Office }).Max(s => s.To);

        var after = night.Sightings.Where(s => s is { Who: Person.Gamal, Where: Place.Office } && s.From > new TimeOnly(23, 0)).ToList();

        Assert.All(after, s => Assert.True(s.From > lastAlive, $"Gamal is in the office at {s.From}, with Nadia alive until {lastAlive}."));
        Assert.Single(after);
    }

    [Theory]
    [InlineData("gamal", 9 * 60)]
    [InlineData("samir", 3 * 60)]
    public void The_killers_visit_leaves_time_alone_with_the_glasses(string killer, int seconds)
    {
        var night = NightTimetable.For(killer);

        // Seen on the stair when the visit starts and when it ends.
        Assert.All(
            new[] { night.WentUp, night.CameDown },
            at => Assert.Contains(night.Sightings, s => s.Who == night.Killer && s.From == at && s.Where is Place.Hall or Place.ServantsStair));
        Assert.InRange(night.TimeWithTheGlasses, TimeSpan.FromSeconds(seconds), night.CameDown - night.WentUp);
    }

    [Fact]
    public void The_library_call_leaves_Gamal_no_time_to_poison_the_glasses()
    {
        var alone = NightTimetable.For("samir").LongestTimeAlone(
            Person.Gamal, Place.Office, NightTimetable.GlassesSetOut, NightTimetable.IceCameUp);

        Assert.True(alone < NightTimetable.TimeToPoison, $"Gamal has {alone} alone in the office.");
    }

    // The call misses three of the twenty minutes. The slate shuts the grand stair to him in them, and the way round by
    // the servants' stair is too long, even if the call began late in its minute and he was back late in his.
    [Fact]
    public void Gamals_alibi_does_not_hang_on_the_exact_minutes()
    {
        var told = NightTimetable.For("samir");
        var night = new NightTimetable(told.Killer, told.WentUp, told.CameDown, told.Sightings.Select(s => s switch
        {
            { Who: Person.Gamal, Where: Place.Library } => s with { From = s.From.AddMinutes(1) },
            { Who: Person.Gamal, Where: Place.Hall } when s.From == NightTimetable.IceCameUp => s with { From = s.From.AddMinutes(1), To = s.To.AddMinutes(1) },
            _ => s,
        }));

        var alone = night.LongestTimeAlone(Person.Gamal, Place.Office, NightTimetable.GlassesSetOut, NightTimetable.IceCameUp.AddMinutes(1));

        Assert.True(alone < NightTimetable.TimeToPoison, $"Gamal has {alone} alone in the office.");
    }

    [Fact]
    public void Samir_cannot_have_gone_up_to_the_glasses_when_Gamal_is_the_killer()
    {
        var alone = NightTimetable.For("gamal").LongestTimeAlone(
            Person.Samir, Place.Office, NightTimetable.GlassesSetOut, NightTimetable.IceCameUp);

        Assert.Equal(TimeSpan.Zero, alone);
    }

    [Theory]
    [InlineData("gamal")]
    [InlineData("samir")]
    public void Neither_suspect_can_reach_the_glasses_between_the_ice_and_the_toast(string killer)
    {
        var night = NightTimetable.For(killer);

        var next = night.Sightings.First(s => s.Where == Place.Office && s.From > NightTimetable.IceCameUp);

        Assert.Equal(new TimeOnly(23, 15), next.From);
        Assert.All(
            new[] { Person.Gamal, Person.Samir },
            who => Assert.Equal(TimeSpan.Zero, night.LongestTimeAlone(who, Place.Office, NightTimetable.IceCameUp, next.From)));
    }

    [Fact]
    public void Only_the_two_stairs_lead_up()
    {
        var up = HouseRoutes.Ways.Where(w => HouseRoutes.IsUpstairs(w.A) != HouseRoutes.IsUpstairs(w.B)).ToList();

        Assert.Equal([Stair.Grand, Stair.Servants], up.Select(w => w.By!.Value).Order());
        Assert.All(HouseRoutes.Ways.Except(up), w => Assert.Null(w.By));
    }

    [Fact]
    public void Every_way_takes_time_and_a_guest_goes_round_by_the_servants_stair()
    {
        var places = Enum.GetValues<Place>();
        foreach (var from in places)
        {
            foreach (var to in places.Where(p => p != from))
            {
                Assert.True(HouseRoutes.Run(from, to) > TimeSpan.Zero, $"{from} to {to}");
                Assert.Equal(HouseRoutes.Walk(from, to), HouseRoutes.Walk(to, from));
            }
        }

        Assert.Equal(TimeSpan.FromSeconds(30), HouseRoutes.Walk(Place.Hall, Place.Office));
        Assert.Equal(TimeSpan.FromSeconds(80), HouseRoutes.Walk(Place.Hall, Place.Office, grandStair: false));
    }

    [Fact]
    public void Every_sighting_is_in_the_shipped_text()
    {
        var lines = Lines().ToLookup(l => (l.File, l.Id), l => l.Text);
        var problems = new List<string>();
        foreach (var sighting in Killers.SelectMany(k => NightTimetable.For(k).Sightings))
        {
            if (sighting.Told.Count == 0)
            {
                problems.Add($"{sighting.Who} in the {sighting.Where} at {sighting.From}: nothing says so");
            }

            problems.AddRange(sighting.Told
                .Where(t => !lines[(t.File, t.Id)].Any(l => l.Contains(t.Words, StringComparison.Ordinal)))
                .Select(t => $"{t.File} {t.Id} does not say '{t.Words}'"));
        }

        Assert.True(problems.Count == 0, string.Join("\n", problems.Distinct()));
    }

    [Fact]
    public void Every_time_in_the_shipped_text_is_in_the_timetable()
    {
        var told = Killers.SelectMany(k => NightTimetable.For(k).Sightings).SelectMany(s => s.Told).Distinct().ToList();
        var timed = Lines().Where(l => Clock.IsMatch(l.Text)).ToList();

        var missing = timed
            .Where(l => !told.Any(t => t.File == l.File && t.Id == l.Id && l.Text.Contains(t.Words, StringComparison.Ordinal)))
            .Where(l => !LeftOut.Any(o => o.File == l.File && o.Id == l.Id && l.Text.Contains(o.Words, StringComparison.Ordinal)))
            .Select(l => $"{l.File} {l.Id}: {l.Text}");

        Assert.NotEmpty(timed);
        Assert.Empty(missing);
        Assert.All(LeftOut, o => Assert.Contains(timed, l => l.File == o.File && l.Id == o.Id && l.Text.Contains(o.Words, StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("The slate says 10:50.")]
    [InlineData("The message was taken at 11.05.")]
    [InlineData("I came down at five to eleven.")]
    [InlineData("She was gone between ten and eleven.")]
    [InlineData("After eleven I saw no one.")]
    [InlineData("It was eleven o’clock.")]
    public void A_time_is_known_however_it_is_told(string line)
    {
        Assert.Matches(Clock, line);
    }

    [Fact]
    public void One_person_cannot_be_in_two_places()
    {
        var night = Night(
            new Sighting(Person.Gamal, Place.Library, new(22, 41), new(22, 58)),
            new Sighting(Person.Gamal, Place.Office, new(22, 50)));

        Assert.Contains(new Contradiction(ContradictionKind.TwoPlaces, Person.Gamal, null, Place.Office, new(22, 50)), night.Contradictions());
    }

    [Fact]
    public void An_about_may_put_someone_there_before_a_stay_elsewhere_began()
    {
        // "At about one minute past ten" can be four minutes to: he was in the hall first and in the library after.
        var night = Night(
            new Sighting(Person.Gamal, Place.Library, new(22, 0), new(22, 30)),
            new Sighting(Person.Gamal, Place.Hall, new(22, 1)) { IsAbout = true });

        Assert.Empty(night.Contradictions());
    }

    [Fact]
    public void A_walk_takes_its_time()
    {
        // A guest runs from the hall to the office in 40 seconds, round by the servants' stair, and back in 40 more.
        var quick = Night(
            new Sighting(Person.Samir, Place.Hall, new(22, 0), new(22, 40)),
            new Sighting(Person.Samir, Place.Office, new(22, 40), new(22, 41)));
        var tooQuick = Night(
            new Sighting(Person.Samir, Place.Terrace, new(22, 0), new(22, 41)),
            new Sighting(Person.Samir, Place.Office, new(22, 40), new(22, 45)));

        Assert.DoesNotContain(quick.Contradictions(), c => c.Kind == ContradictionKind.TooFar);
        Assert.Contains(new Contradiction(ContradictionKind.TooFar, Person.Samir, null, Place.Office, new(22, 40)), tooQuick.Contradictions());
    }

    [Theory]
    [InlineData(Place.Office, false, false, true)]
    [InlineData(Place.Office, true, false, true)]
    [InlineData(Place.Office, true, true, false)]
    [InlineData(Place.Hall, false, false, false)]
    public void Two_people_in_one_room_both_say_so(Place where, bool firstSays, bool secondSays, bool contradiction)
    {
        var night = Night(
            new Sighting(Person.Metwally, where, new(23, 15), new(23, 45)) { With = firstSays ? [Person.Nadia] : [] },
            new Sighting(Person.Nadia, where, new(23, 30)) { With = secondSays ? [Person.Metwally] : [] });

        Assert.Equal(contradiction, night.Contradictions().Any(c => c.Kind == ContradictionKind.UntoldMeeting));
    }

    [Fact]
    public void Two_people_told_to_the_same_minute_may_have_missed_each_other()
    {
        var night = Night(
            new Sighting(Person.Housekeeper, Place.Office, new(22, 40)),
            new Sighting(Person.Samir, Place.Office, new(22, 40)));

        Assert.DoesNotContain(night.Contradictions(), c => c.Kind == ContradictionKind.UntoldMeeting);
    }

    [Fact]
    public void A_killer_who_is_elsewhere_or_never_alone_or_too_soon_back_cannot_have_done_it()
    {
        var elsewhere = Night(new Sighting(Person.Samir, Place.ServantsStair, new(22, 39), new(23, 1)));
        var watched = Night(new Sighting(Person.Housekeeper, Place.Office, new(22, 30), new(23, 10)));
        var tooSoonBack = new NightTimetable(
            Person.Samir,
            new(22, 40),
            new(22, 42),
            [new(Person.Samir, Place.ServantsStair, new(22, 40)), new(Person.Samir, Place.ServantsStair, new(22, 42))]);

        Assert.Contains(elsewhere.Contradictions(), c => c.Kind == ContradictionKind.NoTimeToPoison);
        Assert.Contains(watched.Contradictions(), c => c.Kind == ContradictionKind.NoTimeToPoison);
        Assert.Contains(tooSoonBack.Contradictions(), c => c.Kind == ContradictionKind.NoTimeToPoison);
        Assert.Empty(Night().Contradictions());
    }

    [Theory]
    [InlineData(Place.ServantsStair, "22:40", "23:00", 0)]
    [InlineData(Place.Landing, "22:40", "23:00", 0)]
    [InlineData(Place.Landing, "22:30", "23:10", 0)]
    // The rope already keeps a guest off the grand stair, so a watch on it alone changes nothing; nor does half a watch.
    [InlineData(Place.Hall, "22:40", "23:00", 20)]
    [InlineData(Place.ServantsStair, "22:40", "22:50", 20)]
    public void Someone_watched_for_all_the_time_cannot_have_gone_up(Place where, string from, string to, int minutesAlone)
    {
        var night = Night(new Sighting(Person.Housekeeper, where, TimeOnly.Parse(from, CultureInfo.InvariantCulture), TimeOnly.Parse(to, CultureInfo.InvariantCulture))
        {
            DidNotPass = [Person.Samir],
        });

        Assert.Equal(TimeSpan.FromMinutes(minutesAlone), Alone(Person.Samir));
        Assert.Equal(TimeSpan.FromMinutes(20), Alone(Person.Gamal));

        TimeSpan Alone(Person who) => night.LongestTimeAlone(who, Place.Office, NightTimetable.GlassesSetOut, NightTimetable.IceCameUp);
    }

    [Fact]
    public void A_watched_stair_sends_him_round_by_the_other()
    {
        Sighting[] seen = [new(Person.Gamal, Place.Hall, new(22, 40)), new(Person.Gamal, Place.Hall, new(22, 50))];
        var open = Night(seen);
        var watched = Night([.. seen, new Sighting(Person.Footman, Place.Hall, new(22, 40), new(23, 0)) { DidNotPass = [Person.Gamal] }]);

        Assert.Equal(TimeSpan.FromMinutes(9), Alone(open));
        Assert.Equal(TimeSpan.FromMinutes(10) - TimeSpan.FromSeconds(2 * 80), Alone(watched));

        static TimeSpan Alone(NightTimetable night) => night.LongestTimeAlone(Person.Gamal, Place.Office, new(22, 40), new(22, 50));
    }

    [Fact]
    public void Only_a_suspect_has_a_night()
    {
        Assert.Throws<ArgumentException>(() => NightTimetable.For("nawal"));
    }

    /// <summary>A made-up night whose killer, Samir, has the whole window for his visit.</summary>
    private static NightTimetable Night(params Sighting[] sightings) => new(Person.Samir, NightTimetable.GlassesSetOut, NightTimetable.IceCameUp, sightings);

    /// <summary>Every line that tells the night in British English: the strings, the offline cases' lines and what each suspect knows.</summary>
    private static IEnumerable<(string File, string Id, string Text)> Lines()
    {
        foreach (var file in ShippedText.Files)
        {
            foreach (var (id, line) in ShippedText.Lines(file))
            {
                yield return (file, id, line["en_GB"]);
            }
        }

        foreach (var file in new[] { "investigation/agents/gamal.json", "investigation/agents/samir.json", "prologue/agents/gamal.json", "prologue/agents/samir.json" })
        {
            using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", file)));
            var agent = json.RootElement;
            foreach (var fact in agent.GetProperty("knows").EnumerateArray())
            {
                yield return (file, "knows", fact.GetString()!);
            }

            foreach (var secret in agent.GetProperty("secrets").EnumerateArray())
            {
                yield return (file, secret.GetProperty("id").GetString()!, secret.GetProperty("text").GetString()!);
            }
        }
    }
}
