using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Concessionaire.Core.Content;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Voice;
using Xunit;

namespace Concessionaire.Core.Tests.Prologue;

public class FilmCutTests
{
    private static readonly VoiceManifest Voices =
        VoiceManifest.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "audio", "voice", "manifest.json"), Encoding.UTF8));

    private static readonly IReadOnlyList<IReadOnlyList<string>> Strings = CsvTable.Parse(File.ReadAllText(RepoPaths.StringsCsv, Encoding.UTF8));

    public static TheoryData<bool> Cuts => [true, false];

    private static FilmCut Cut(bool still) => FilmCut.For(still);

    [Fact]
    public void The_moving_film_is_six_shots_in_fourteen_and_a_half_seconds()
    {
        Assert.Equal(
            [FilmShot.Black, FilmShot.Desk, FilmShot.Tray, FilmShot.Floor, FilmShot.Drops, FilmShot.Party],
            FilmCut.Moving.Parts.Select(p => p.Shot));
        Assert.Equal(14.5, FilmCut.Moving.Length);
        Assert.True(FilmCut.Moving.Moves);
    }

    [Fact]
    public void The_still_film_leaves_out_the_move_into_the_glass()
    {
        Assert.DoesNotContain(FilmCut.Still.Parts, p => p.Shot == FilmShot.Drops);
        Assert.Equal(11.5, FilmCut.Still.Length);
        Assert.False(FilmCut.Still.Moves);
    }

    [Theory]
    [MemberData(nameof(Cuts))]
    public void The_shots_follow_each_other_without_a_gap_from_black_to_her_view(bool still)
    {
        var parts = Cut(still).Parts;
        Assert.Equal(0, parts[0].From);
        Assert.Equal(FilmShot.Black, parts[0].Shot);
        Assert.Equal(FilmShot.Party, parts[^1].Shot);
        Assert.Equal(Cut(still).Length, parts[^1].To);
        Assert.All(parts, p => Assert.True(p.To > p.From));
        Assert.All(parts.Zip(parts.Skip(1)), pair => Assert.Equal(pair.First.To, pair.Second.From));
    }

    [Theory]
    [MemberData(nameof(Cuts))]
    public void The_view_is_hers_and_at_rest_before_she_has_the_walk(bool still) =>
        Assert.True(Cut(still).RestsAt <= Cut(still).Length - 0.5);

    [Theory]
    [MemberData(nameof(Cuts))]
    public void The_party_is_never_seen_before_its_shot_and_never_seen_to_settle(bool still)
    {
        var party = Cut(still).Part(FilmShot.Party);
        Assert.InRange(Cut(still).PartyShownFrom, party.From, party.To - 0.7);
        Assert.Equal(still, Cut(still).RestsAt <= Cut(still).PartyShownFrom);
    }

    [Theory]
    [MemberData(nameof(Cuts))]
    public void Every_moment_has_its_shot(bool still)
    {
        var cut = Cut(still);
        Assert.Equal(FilmShot.Black, cut.PartAt(-1).Shot);
        Assert.Equal(FilmShot.Black, cut.PartAt(0.89).Shot);
        Assert.Equal(FilmShot.Desk, cut.PartAt(0.9).Shot);
        Assert.Equal(FilmShot.Tray, cut.PartAt(3.4).Shot);
        Assert.Equal(FilmShot.Floor, cut.PartAt(9.8).Shot);
        Assert.Equal(FilmShot.Party, cut.PartAt(100).Shot);
        Assert.Equal(0.5, cut.Part(FilmShot.Tray).Progress(4.6), 6);
        Assert.Equal(1, cut.Part(FilmShot.Tray).Progress(100));
    }

    /// <summary>Each line is heard over its own picture, whole, and its caption can be read at least as long as it is said.</summary>
    [Theory]
    [MemberData(nameof(Cuts))]
    public void Every_line_is_said_whole_within_its_shot(bool still)
    {
        var cut = Cut(still);
        Assert.Equal([FilmShot.Desk, FilmShot.Tray, FilmShot.Floor], cut.Spoken.Select(l => cut.PartAt(l.At).Shot));
        Assert.All(cut.Spoken, line =>
        {
            var part = cut.PartAt(line.At);
            Assert.InRange(line.Until, line.At + 1.9, part.To);
            Assert.All(Locales.All, locale =>
            {
                var clip = Voices.Heard(line.LineId, locale.Code);
                Assert.NotNull(clip);
                Assert.InRange(line.At + clip.Seconds, line.At, part.To);
            });
        });
        Assert.All(cut.Spoken.Zip(cut.Spoken.Skip(1)), pair => Assert.True(pair.First.Until < pair.Second.At));
    }

    [Fact]
    public void Every_word_of_it_is_written_in_every_language()
    {
        var keys = FilmCut.Moving.Spoken.Concat(FilmCut.Still.Spoken).Select(l => l.LineId).Append(FilmCut.TitleKey).Append("ui.hint.skip").Distinct();
        Assert.All(keys, key =>
        {
            var row = Strings.Single(r => r[0] == key);
            Assert.All(row, cell => Assert.False(string.IsNullOrWhiteSpace(cell)));
        });
    }

    [Theory]
    [MemberData(nameof(Cuts))]
    public void The_title_is_read_over_the_party_with_nothing_said(bool still)
    {
        var cut = Cut(still);
        Assert.Equal(FilmShot.Party, cut.PartAt(cut.TitleFrom).Shot);
        Assert.True(cut.TitleUntil - cut.TitleFrom >= 2.4);
        Assert.All(cut.Spoken, line => Assert.True(line.Until < cut.TitleFrom));
    }

    [Theory]
    [MemberData(nameof(Cuts))]
    public void The_way_out_is_shown_from_the_first_picture_almost_to_the_end(bool still)
    {
        Assert.Equal(0.9, Cut(still).HintFrom);
        Assert.InRange(Cut(still).HintUntil, Cut(still).PartyShownFrom, Cut(still).Length - 0.5);
    }
}
