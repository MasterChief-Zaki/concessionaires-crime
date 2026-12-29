using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Closing;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Tests.Flow;
using Concessionaire.Core.Tests.Save;
using Concessionaire.Core.Tests.Story;
using Xunit;

namespace Concessionaire.Core.Tests.Closing;

public class ChapterPagesTests
{
    public static TheoryData<string, string> Languages()
    {
        var data = new TheoryData<string, string>();
        foreach (var locale in Locales.All)
        {
            data.Add(locale.Code, "gamal");
            data.Add(locale.Code, "samir");
        }

        return data;
    }

    [Fact]
    public void The_first_page_begins_the_story_and_names_what_was_learnt_in_the_order_found()
    {
        var closed = ClosedCaseTests.Tutorial();
        var page = ChapterPages.Of(closed)[0].First;

        Assert.Equal(["chapter.title", "chapter.arrived", "chapter.learned"], page.Take(3).Select(p => p.Key));
        Assert.Equal((closed.InvestigatorName, false), (page[1].Name, page[1].NameIsKey));
        Assert.Equal((ChapterRole.Topic, closed.Topic, closed.CaseLocale), (page[3].Role, page[3].Text, page[3].Locale));
        Assert.Equal(closed.Debrief.IdeasInFoundOrder.Select(i => i.Title), page.Skip(4).Select(p => p.Text));
        Assert.All(page.Skip(4), p => Assert.Equal((ChapterRole.Idea, closed.CaseLocale), (p.Role, p.Locale)));
    }

    [Fact]
    public void The_facing_page_names_the_killer_and_proves_it()
    {
        var closed = Sound();
        var page = ChapterPages.Of(closed)[0].Second;

        Assert.Equal((ChapterRole.Name, "chapter.killer", closed.Names["samir"], true), (page[0].Role, page[0].Key, page[0].Name, page[0].NameIsKey));
        Assert.Equal(
            closed.Debrief.KillerChain.Select(p => "chapter.proof." + p.EvidenceId),
            page.Where(p => p.Role == ChapterRole.Proof).Select(p => p.Key));
        Assert.Equal("chapter.third", page[^1].Key);
        Assert.DoesNotContain(page, p => p.Key == "chapter.weak");
    }

    [Fact]
    public void A_piece_nobody_found_is_in_pencil_with_a_remark_after_it()
    {
        var full = ClosedCaseTests.Tutorial();
        var closed = full with { FoundFacts = [.. full.Debrief.KillerChain.Skip(1).Select(p => p.FactId)] };
        var page = ChapterPages.Of(closed)[0].Second;

        var proofs = page.Where(p => p.Role == ChapterRole.Proof).ToList();
        Assert.Equal([ChapterHand.Pencil, ChapterHand.Ink, ChapterHand.Ink, ChapterHand.Ink], proofs.Select(p => p.Hand));
        var remark = Assert.Single(page, p => p.Role == ChapterRole.Remark);
        Assert.Equal(("chapter.missed", ChapterHand.Pencil), (remark.Key, remark.Hand));
        Assert.Equal(page.ToList().IndexOf(proofs[0]) + 1, page.ToList().IndexOf(remark));
    }

    [Fact]
    public void A_piece_is_found_through_anything_that_shows_the_same_fact()
    {
        var full = ClosedCaseTests.Tutorial();
        var chain = full.Debrief.KillerChain.Select(p => p.EvidenceId == "samir-3" ? p with { FactId = "velvet" } : p).ToList();
        var closed = full with { Debrief = full.Debrief with { KillerChain = chain }, FoundFacts = ["velvet"] };

        var inked = ChapterPages.Of(closed)[0].Second.Where(p => p is { Role: ChapterRole.Proof, Hand: ChapterHand.Ink });

        Assert.Equal("chapter.proof.samir-3", Assert.Single(inked).Key);
    }

    [Fact]
    public void After_thin_reasons_one_line_more_stands_under_the_name_and_nothing_else_changes()
    {
        var sound = Sound();
        var weak = sound with { Debrief = sound.Debrief with { Solved = false } };
        var pages = ChapterPages.Of(weak);

        Assert.True(weak.NameIsRight);
        Assert.Equal("chapter.weak", pages[0].Second[1].Key);
        Assert.Equal(ChapterPages.Of(sound)[0].Second, pages[0].Second.Where((_, i) => i != 1));
        Assert.Equal(ChapterPages.Of(sound)[0].First, pages[0].First);
        Assert.Equal(ChapterPages.Of(sound)[1].First, pages[1].First);
        Assert.Equal(ChapterPages.Of(sound)[1].Second, pages[1].Second);
    }

    [Fact]
    public void The_account_stands_in_the_book_also_when_the_case_has_no_confession()
    {
        var closed = ClosedCaseTests.Tutorial();
        Assert.Null(closed.Debrief.Confession);

        var spread = ChapterPages.Of(closed)[1];

        Assert.Equal("case.secret.samir", Assert.Single(spread.First).Key);
        Assert.Equal(["case.closing.treasure", "case.closing.fouad", "case.closing.quarrymen", "chapter.voices"], spread.Second.Select(p => p.Key));
        Assert.Equal(ChapterRole.Foot, spread.Second[^1].Role);
    }

    [Fact]
    public void A_case_a_model_wrote_keeps_its_language_for_what_the_model_wrote()
    {
        var closed = ClosedCaseTests.Campaign() with { CaseLocale = "ar_EG" };
        var pages = ChapterPages.Of(closed);

        Assert.All(pages.SelectMany(s => s.First.Concat(s.Second)), p => Assert.Equal(p.Text is null ? null : "ar_EG", p.Locale));
        Assert.Equal("case.secret.gamal", pages[1].First[0].Key);
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_piece_can_be_read_in_every_language_with_a_long_name_and_long_titles(string locale, string killer)
    {
        const string name = "Abdel-Rahman Fakhr el-Din Shawarbi-Montgomery";
        var title = new string('w', 120);
        var closed = Case(killer) with
        {
            InvestigatorName = name,
            Topic = title,
            FoundFacts = [],
        };
        closed = closed with { Debrief = closed.Debrief with { Solved = false, IdeasInFoundOrder = [.. closed.Debrief.IdeasInFoundOrder.Select(i => i with { Title = title })] } };

        foreach (var piece in ChapterPages.Of(closed).SelectMany(s => s.First.Concat(s.Second)))
        {
            var text = Words(piece, locale);
            Assert.False(string.IsNullOrWhiteSpace(text), $"{locale} {piece.Key}");
            Assert.DoesNotContain("{", text, StringComparison.Ordinal);
        }

        Assert.Contains(name, Words(ChapterPages.Of(closed)[0].First[1], locale), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void The_first_double_page_is_written_piece_by_piece_within_the_film(string locale, string killer)
    {
        var closed = Case(killer) with { FoundFacts = [] };
        var spread = ChapterPages.Of(closed)[0];
        var (first, second) = ChapterFilm.Written(Letters(spread.First), Letters(spread.Second));

        Assert.Equal((spread.First.Count, spread.Second.Count), (first.Count, second.Count));
        Assert.Equal((ChapterFilm.TitleFrom, ChapterFilm.TitleTo), (first[0].From, first[0].To));
        AssertInTurn(first, ChapterFilm.TitleFrom, ChapterFilm.SecondPage);
        AssertInTurn(second, ChapterFilm.SecondPage, ChapterFilm.Seconds);

        List<int> Letters(IReadOnlyList<ChapterPiece> page) => [.. page.Select(p => Words(p, locale).Length)];
    }

    [Fact]
    public void A_page_with_very_many_pieces_is_still_written_in_time()
    {
        var (first, second) = ChapterFilm.Written([.. Enumerable.Repeat(40, 60)], [.. Enumerable.Repeat(1, 90)]);

        AssertInTurn(first, ChapterFilm.TitleFrom, ChapterFilm.SecondPage);
        AssertInTurn(second, ChapterFilm.SecondPage, ChapterFilm.Seconds);
    }

    [Fact]
    public void The_leaves_pass_one_after_another_between_the_opening_and_the_empty_page()
    {
        var starts = Enumerable.Range(0, ChapterFilm.Leaves).Select(ChapterFilm.LeafFrom).ToList();

        Assert.Equal(ChapterFilm.Open, starts[0]);
        Assert.Equal(ChapterFilm.LeavesPassed, starts[^1] + ChapterFilm.LeafSeconds, 6);
        Assert.Equal(starts.Order(), starts);
    }

    private static void AssertInTurn(IReadOnlyList<Writing> page, double from, double to)
    {
        var last = from;
        foreach (var writing in page)
        {
            Assert.True(writing.From >= last - 1e-9 && writing.To > writing.From, $"{writing} after {last}");
            Assert.Equal((0, 1), (writing.At(writing.From), writing.At(writing.To)));
            last = writing.To;
        }

        Assert.True(last <= to + 1e-9, $"{last} is past {to}");
    }

    private static ClosedCase Sound()
    {
        var closed = ClosedCaseTests.Tutorial();
        return closed with { Debrief = closed.Debrief with { Solved = true } };
    }

    private static ClosedCase Case(string killer)
    {
        var closed = ClosedCaseTests.Tutorial(accused: killer);
        var chain = SaveSamples.Template.Evidence[killer].Where(p => p.Implicates == killer)
            .Select(p => new EvidenceEntry(p.Id, p.Id, killer, null, "slot1"));
        return closed with { Debrief = closed.Debrief with { KillerId = killer, KillerChain = [.. chain] } };
    }

    private static string Words(ChapterPiece piece, string locale)
    {
        if (piece.Text is { } text)
        {
            return text;
        }

        var line = Line(piece.Key!);
        return piece.Name is not { } name ? line
            : string.Format(System.Globalization.CultureInfo.InvariantCulture, line, piece.NameIsKey ? Line(name) : name);

        string Line(string key) => ShippedText.Line(ShippedText.Strings, key, locale);
    }
}
