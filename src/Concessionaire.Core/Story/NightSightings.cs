using System;
using System.Collections.Generic;

namespace Concessionaire.Core.Story;

/// <summary>
/// Who the shipped text puts where, and when. Only what a line says is here: a time told with no place (the money Samir
/// asks for at nine, the refusal at a quarter past ten) is left out, and so is a place told with no time.
/// </summary>
internal static class NightSightings
{
    private const string Strings = "strings.csv";
    private const string GameDevelopment = "tutorial/tutorial_text.json";
    private const string SimpleMachines = "simple-machines/text.json";
    private const string GamalsFile = "investigation/agents/gamal.json";
    private const string SamirsFile = "investigation/agents/samir.json";
    private const string GamalAtTheParty = "prologue/agents/gamal.json";

    /// <summary>
    /// When the tray falls. The text has the bell at "about twenty to midnight" and the crash "moments later"; the exact
    /// minute is our reading. What everyone does on hearing it is told from this one minute.
    /// </summary>
    private static readonly TimeOnly Crash = new(23, 41);

    /// <summary>
    /// How long the two men upstairs are surely still alive. After the crash Metwally talks to Nadia and pours for her,
    /// and the poison then "kills in minutes".
    /// </summary>
    private static readonly TimeOnly StillAlive = Crash.AddMinutes(3);

    /// <summary>
    /// When the three are found. The text gives no time, only that Gamal ran up "later" and came too late: some minutes
    /// after the poison had done its work is our reading.
    /// </summary>
    private static readonly TimeOnly Found = new(23, 50);

    /// <summary>True whoever the killer is.</summary>
    public static IReadOnlyList<Sighting> EitherRun { get; } =
    [
        new(Person.Alexandrian, Place.Hall, new(20, 30))
        {
            IsAbout = true,
            With = [Person.Metwally],
            Told =
            [
                new(Strings, "a.nawal.t1", "At half past eight a man arrived"),
                new(Strings, "case.inspect.blotter.notes", "arrives at 8.30"),
                new(GamalsFile, "knows", "arrived at about half past eight"),
                new(SamirsFile, "knows", "arrived at about half past eight"),
            ],
        },
        new(Person.Metwally, Place.Hall, new(20, 30))
        {
            IsAbout = true,
            With = [Person.Alexandrian],
            Told = [new(Strings, "a.nawal.t1", "Metwally fawned on him")],
        },
        new(Person.Nawal, Place.Hall, new(20, 30)) { IsAbout = true, Told = [new(Strings, "a.nawal.t1", "At half past eight a man arrived")] },
        new(Person.Driver, Place.Hall, new(20, 45)) { Told = [new(Strings, "a.yassin.t2", "At a quarter to nine, the driver")] },
        new(Person.Yassin, Place.Hall, new(20, 45)) { Told = [new(Strings, "a.yassin.t2", "through the front door")] },
        new(Person.Nadia, Place.Hall, new(20, 50))
        {
            IsAbout = true,
            Told =
            [
                new(Strings, "a.yassin.t1", "At about ten to nine I saw her stoop at the foot of the stair"),
                .. Offline("a.yassin.stair", "At about ten to nine: the little maid"),
            ],
        },
        new(Person.Yassin, Place.Hall, new(20, 50))
        {
            IsAbout = true,
            Told = [new(Strings, "a.yassin.t1", "At about ten to nine I saw her stoop at the foot of the stair")],
        },
        new(Person.Gamal, Place.Office, new(21, 0))
        {
            IsAbout = true,
            Told =
            [
                new(Strings, "prologue.g1.beat2", "At nine, only the nail"),
                new(GamalsFile, "knows", "At about nine you took the evening's telegrams up to the office"),
                new(GamalAtTheParty, "knows", "At about nine you took the evening's telegrams up to the office"),
            ],
        },
        new(Person.Gamal, Place.Hall, new(22, 0))
        {
            IsAbout = true,
            With = [Person.Metwally],
            Told =
            [
                new(Strings, "a.nawal.t1", "At ten the secretary, Gamal, hissed at Metwally by the stair"),
                new(GamalsFile, "knows", "At about ten you spoke to Metwally at the foot of the stair"),
            ],
        },
        new(Person.Metwally, Place.Hall, new(22, 0))
        {
            IsAbout = true,
            With = [Person.Gamal],
            Told = [new(Strings, "a.nawal.t1", "At ten the secretary, Gamal, hissed at Metwally by the stair")],
        },
        new(Person.Nawal, Place.Hall, new(22, 0)) { IsAbout = true, Told = [new(Strings, "a.nawal.t1", "At ten the secretary, Gamal, hissed")] },
        new(Person.Samir, Place.Hall, new(22, 0))
        {
            IsAbout = true,
            Told = [new(SamirsFile, "knows", "At about ten you saw Gamal speak to Metwally at the foot of the stair")],
        },
        new(Person.Housekeeper, Place.Office, NightTimetable.GlassesSetOut) { Told = Window("10:40, when the housekeeper set them out") },
        // No line says that the ice went to the office; the footman's slate in the hall does, in chalk.
        new(Person.IceCarrier, Place.Office, NightTimetable.IceCameUp) { Told = Window("11:00, when the ice came up") },
        new(Person.Housekeeper, Place.Landing, NightTimetable.IceCameUp, new(23, 15))
        {
            DidNotPass = Enum.GetValues<Person>(),
            Told = Window("she was on the landing outside, and nobody went in"),
        },
        new(Person.Metwally, Place.Office, new(23, 15), StillAlive)
        {
            With = [Person.Alexandrian, Person.Nadia],
            Told =
            [
                new(GamalsFile, "knows", "went up to the office with Metwally at a quarter past eleven"),
                new(Strings, "prologue.door.after1", "Come, drink with us for luck."),
                new(Strings, "a.fouad.t2", "It kills in minutes"),
            ],
        },
        new(Person.Alexandrian, Place.Office, new(23, 15), StillAlive)
        {
            With = [Person.Metwally, Person.Nadia],
            Told = [new(SamirsFile, "knows", "He went up to the office with Metwally at a quarter past eleven")],
        },
        new(Person.Nadia, Place.Landing, new(23, 40)) { Told = [new(Strings, "prologue.nadia.two_glasses", "Twenty to twelve.")] },
        new(Person.Gamal, Place.Terrace, Crash.AddMinutes(-1)) { Told = Offline("a.gamal.night", "then on the terrace") },
        new(Person.Nadia, Place.Landing, Crash)
        {
            Told =
            [
                new(GamalsFile, "knows", "At about twenty to midnight Metwally rang for two glasses of champagne. The waitress, Nadia, took them up, and moments later there was a crash upstairs"),
                new(SamirsFile, "knows", "At about twenty to midnight Metwally rang for two glasses of champagne. Nadia took them up, and moments later there was a crash upstairs"),
            ],
        },
        new(Person.Gamal, Place.Hall, Crash)
        {
            Told =
            [
                .. Offline("a.gamal.night", "When the glass broke upstairs I was coming in."),
                .. Offline("a.nawal.crash", "Gamal came in from the terrace just as it fell."),
                new(GamalsFile, "knows", "When the crash came you were downstairs."),
            ],
        },
        new(Person.Nawal, Place.Hall, Crash) { Told = Offline("a.nawal.crash", "The rest of us simply stood there") },
        new(Person.Samir, Place.Hall, Crash)
        {
            Told = [.. Offline("a.samir.night", "in the middle of the hall"), new(SamirsFile, "knows", "When the crash came you were in the hall.")],
        },
        new(Person.Nadia, Place.Office, Crash.AddMinutes(1), StillAlive)
        {
            With = [Person.Metwally, Person.Alexandrian],
            Told = [new(Strings, "prologue.door.after1", "Come, drink with us for luck.")],
        },
        new(Person.Gamal, Place.Office, Found)
        {
            IsAbout = true,
            Told =
            [
                .. Offline("a.nawal.crash", "He only ran for the stairs later, when they were found."),
                .. Offline("a.gamal.night", "When they were found, I ran. I was not quick enough."),
                new(GamalsFile, "knows", "You ran up only later, when the three were found, and you came too late."),
                new(SamirsFile, "knows", "Gamal ran up only later, when the three were found."),
            ],
        },
    ];

    /// <summary>True only when Gamal is the killer.</summary>
    public static IReadOnlyList<Sighting> GamalsRun { get; } =
    [
        new(Person.Gamal, Place.Library, new(22, 40))
        {
            Told =
            [
                new(Strings, "case.secret.gamal", "At twenty to eleven I took cyanide from the library tin"),
                .. Offline("a.gamal.tin.cracked", "I took it at twenty to eleven"),
            ],
        },
        new(Person.Gamal, Place.Hall, new(22, 50))
        {
            With = [Person.Footman],
            Told =
            [
                new(Strings, "case.secret.gamal", "At ten to eleven I went up, telling the footman"),
                .. EveryCase("case.evidence.gamal-6", "10:50, Ustaz Gamal up"),
                .. Offline("q.gamal.slate", "going up at ten to eleven"),
                new(Strings, "chapter.proof.gamal-6", "At ten to eleven Gamal went up"),
            ],
        },
        new(Person.Footman, Place.Hall, NightTimetable.GlassesSetOut, NightTimetable.IceCameUp)
        {
            DidNotPass = [Person.Samir],
            Told = SamirsAlibi("from 10:40 to 11:00 the footman was at the grand stair"),
        },
        new(Person.KitchenBoy, Place.ServantsStair, NightTimetable.GlassesSetOut, NightTimetable.IceCameUp)
        {
            DidNotPass = [Person.Samir],
            Told = SamirsAlibi("the kitchen boy at the servants' stair, and neither saw Samir go up"),
        },
        new(Person.Footman, Place.Hall, new(22, 50)) { With = [Person.Gamal], Told = EveryCase("case.evidence.gamal-6", "10:50, Ustaz Gamal up") },
        new(Person.Gamal, Place.Hall, new(23, 0)) { With = [Person.Footman], Told = EveryCase("case.evidence.gamal-6", "11:00, down") },
        new(Person.Footman, Place.Hall, new(23, 0)) { With = [Person.Gamal], Told = EveryCase("case.evidence.gamal-6", "11:00, down") },
        // He says only "downstairs"; the hall is where the offline cases have him.
        new(Person.Gamal, Place.Hall, Crash) { Told = [new(Strings, "case.secret.gamal", "I was downstairs when the tray fell.")] },
    ];

    /// <summary>True only when Samir is the killer.</summary>
    public static IReadOnlyList<Sighting> SamirsRun { get; } =
    [
        new(Person.Samir, Place.ServantsStair, new(22, 40))
        {
            Told = [new(Strings, "case.secret.samir", "At twenty to eleven I went up the servants' stair")],
        },
        new(Person.Gamal, Place.Library, new(22, 41), new(22, 58))
        {
            Told =
            [
                .. EveryCase("case.evidence.samir-4", "Your call of 10:41 to 10:58"),
                new(Strings, "case.evidence.phone_message", "from 10.41 to 10.58"),
                new(Strings, "case.inspect.phone_message.message", "Your call of 10:41 to 10:58"),
                .. Offline("a.gamal.quarrel.cleared", "From 10:41 to 10:58 I was on the library telephone"),
            ],
        },
        new(Person.Footman, Place.Hall, NightTimetable.GlassesSetOut, NightTimetable.IceCameUp)
        {
            DidNotPass = [Person.Gamal],
            Told =
            [
                new(Strings, "case.evidence.samir-4", "the stair footman's slate does not show him going up between 10:40 and 11:00"),
                new(GameDevelopment, "case.evidence.samir-4", "the stair footman's slate does not show him going up in the minutes that are left"),
                new(SimpleMachines, "case.evidence.samir-4", "the stair footman's slate does not show him going up in the minutes that are left"),
            ],
        },
        new(Person.Samir, Place.ServantsStair, new(22, 45))
        {
            With = [Person.KitchenBoy],
            Told = [.. EveryCase("case.evidence.samir-6", "servants' stair at 10:45"), .. Offline("a.samir.night.cracked", "You have found the kitchen boy")],
        },
        new(Person.KitchenBoy, Place.ServantsStair, new(22, 45))
        {
            With = [Person.Samir],
            Told =
            [
                .. EveryCase("case.evidence.samir-6", "servants' stair at 10:45"),
                .. Offline("q.samir.stair", "a quarter to eleven"),
                new(Strings, "chapter.proof.samir-6", "At a quarter to eleven the kitchen boy saw a man in green velvet"),
            ],
        },
        new(Person.Gamal, Place.Hall, new(23, 0)) { Told = EveryCase("case.evidence.samir-1", "until eleven") },
        // No line says who took the message; the housekeeper is the one who is there.
        new(Person.Housekeeper, Place.Landing, new(23, 5))
        {
            Told =
            [
                .. EveryCase("case.evidence.samir-4", "taken at the landing extension at 11:05"),
                new(Strings, "case.evidence.phone_message", "The message taken at 11.05"),
                new(Strings, "case.inspect.phone_message.message", "Taken at 11:05"),
            ],
        },
        new(Person.Samir, Place.Hall, Crash) { Told = [new(Strings, "case.secret.samir", "I was in the hall when the tray came down.")] },
    ];

    /// <summary>The same words in the Campaign and in both offline cases.</summary>
    private static StoryWords[] EveryCase(string id, string words) =>
        [new(Strings, id, words), new(GameDevelopment, id, words), new(SimpleMachines, id, words)];

    /// <summary>Who kept the stairs. Game Development does not say it: nobody there says that Samir left the hall.</summary>
    private static StoryWords[] SamirsAlibi(string words) =>
        [new(Strings, "case.evidence.gamal-4", words), new(SimpleMachines, "case.evidence.gamal-4", words)];

    /// <summary>The same words in both offline cases, whose own lines start with <c>tut.</c> and <c>sm.</c></summary>
    private static StoryWords[] Offline(string id, string words) =>
        [new(GameDevelopment, "tut." + id, words), new(SimpleMachines, "sm." + id, words)];

    /// <summary>One end of the poisoning window, in either killer's evidence.</summary>
    private static StoryWords[] Window(string words) =>
        [.. EveryCase("case.evidence.gamal-3", words), .. EveryCase("case.evidence.samir-3", words)];
}
