using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Concessionaire.Core.Content;
using Concessionaire.Core.Dialogue;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Voice;
using Concessionaire.Core.World;
using Xunit;

namespace Concessionaire.Core.Tests.Voice;

public class StaticVoiceLinesTests
{
    private static readonly string[] AllLocales = [.. Locales.All.Select(l => l.Code)];

    private static PrologueContent ShippedPrologue =>
        PrologueContentParser.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", "prologue", "prologue.json"), Encoding.UTF8));

    private static IEnumerable<StaticNpcDef> ShippedNpcs =>
        Directory.GetFiles(Path.Combine(RepoPaths.Root, "game", "content", "investigation", "npcs"), "*.json")
            .Order(StringComparer.Ordinal)
            .Select(path => StaticDialogueLoader.Parse(File.ReadAllText(path, Encoding.UTF8)));

    private static IReadOnlyList<IReadOnlyList<string>> ShippedStrings =>
        CsvTable.Parse(File.ReadAllText(RepoPaths.StringsCsv, Encoding.UTF8));

    private static PrologueContent EmptyPrologue(params LineSpec[] ambient) =>
        new(true, PrologueTiming.Default, new Dictionary<string, string>(), [], new Dictionary<string, IReadOnlyList<string>>(), ambient);

    private static IReadOnlyList<IReadOnlyList<string>> Table(params string[][] rows) =>
        [["keys", .. AllLocales], .. rows];

    private static readonly Dictionary<string, string> FillerMap = new() { ["filler:*"] = "filler_m" };

    [Fact]
    public void Collect_reads_answers_and_prologue_lines_in_each_locale()
    {
        var map = VoiceCastJson.ParseSpeakerMap(VoiceCastTests.ShippedCastJson);

        var lines = StaticVoiceLines.Collect(ShippedPrologue, map, ShippedNpcs, ShippedStrings, AllLocales);

        string[] expected =
        [
            "prologue.g1.beat1", "prologue.g1.beat2", "prologue.g1.chatter1",
            "prologue.g2.beat1", "prologue.g2.beat2", "prologue.g2.chatter1",
            "prologue.g3.beat1", "prologue.g3.chatter1",
            "prologue.agent_a.chatter1", "prologue.agent_b.chatter1", "prologue.ambient1",
            "a.fouad.t1", "a.fouad.t2", "a.nawal.t1", "a.nawal.t2", "a.yassin.t1", "a.yassin.t2",
        ];
        var ids = lines.Select(l => l.LineId).Distinct().ToList();
        Assert.Subset(ids.ToHashSet(), expected.ToHashSet());
        Assert.Equal(ids.Count * AllLocales.Length, lines.Count);
        foreach (var locale in AllLocales)
        {
            Assert.Equal(ids.Order(StringComparer.Ordinal), lines.Where(l => l.Locale == locale).Select(l => l.LineId).Order(StringComparer.Ordinal));
        }

        Assert.Equal("gamal", lines.First(l => l.LineId == "prologue.g1.beat1").SpeakerId);
        Assert.Equal("nawal", lines.First(l => l.LineId == "prologue.g3.beat1").SpeakerId);
        Assert.Equal("nawal", lines.First(l => l.LineId == "a.nawal.t1").SpeakerId);
        Assert.StartsWith("كل حاجة", lines.Single(l => l.LineId == "a.nawal.t1" && l.Locale == "ar_EG").Text, StringComparison.Ordinal);
        Assert.Equal(lines.Count, lines.Select(l => (l.LineId, l.Locale)).Distinct().Count());
    }

    [Fact]
    public void Placeholder_lines_are_not_collected()
    {
        var strings = Table(
            ["prologue.x1", .. AllLocales.Select(_ => "[PLACEHOLDER prologue.x1]")],
            ["prologue.x2", "Rain.", "مطر.", "Pluie.", "Lluvia.", "Дождь.", "下雨了。"]);
        var prologue = EmptyPrologue(new LineSpec("prologue.x1", "filler:hall"), new LineSpec("prologue.x2", "filler:hall"));

        var lines = StaticVoiceLines.Collect(prologue, FillerMap, [], strings, AllLocales);

        Assert.DoesNotContain(lines, l => l.LineId == "prologue.x1");
        Assert.Equal(AllLocales.Length, lines.Count(l => l.LineId == "prologue.x2"));
        Assert.All(lines, l => Assert.Equal("filler_m", l.SpeakerId));
    }

    [Fact]
    public void Player_questions_are_not_collected()
    {
        var map = VoiceCastJson.ParseSpeakerMap(VoiceCastTests.ShippedCastJson);
        var npc = new StaticNpcDef(new ActorId("nawal"), [new QuestionDef("q.nawal.t1", null, [new AnswerRule("q.nawal.t1"), new AnswerRule("a.nawal.t1")])]);

        var shipped = StaticVoiceLines.Collect(ShippedPrologue, map, ShippedNpcs, ShippedStrings, AllLocales);
        var odd = StaticVoiceLines.Collect(EmptyPrologue(), map, [npc], ShippedStrings, AllLocales);

        Assert.DoesNotContain(shipped, l => l.LineId.StartsWith("q.", StringComparison.Ordinal));
        Assert.DoesNotContain(odd, l => l.LineId.StartsWith("q.", StringComparison.Ordinal));
        Assert.Equal(AllLocales.Length, odd.Count);
    }

    [Fact]
    public void Missing_or_empty_translations_are_skipped()
    {
        var strings = Table(["prologue.x2", "Rain.", "", "Pluie.", "Lluvia.", "", "下雨了。"]);
        var prologue = EmptyPrologue(new LineSpec("prologue.x2", "filler:hall"), new LineSpec("prologue.none", "filler:hall"));

        var lines = StaticVoiceLines.Collect(prologue, FillerMap, [], strings, AllLocales);

        Assert.Equal(["en_GB", "fr", "es", "zh_CN"], lines.Select(l => l.Locale));
    }

    [Fact]
    public void Unmapped_prologue_speaker_is_an_error()
    {
        var strings = Table(["prologue.x2", "Rain.", "مطر.", "Pluie.", "Lluvia.", "Дождь.", "下雨了。"]);
        var prologue = EmptyPrologue(new LineSpec("prologue.x2", "static:S9"));

        var error = Assert.Throws<InvalidOperationException>(() => StaticVoiceLines.Collect(prologue, FillerMap, [], strings, AllLocales));
        Assert.Contains("static:S9", error.Message, StringComparison.Ordinal);
    }
}
