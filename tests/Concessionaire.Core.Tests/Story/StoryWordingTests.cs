using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Concessionaire.Core.Case;
using Xunit;

namespace Concessionaire.Core.Tests.Story;

/// <summary>Facts and words that every telling of the night must share.</summary>
public sealed class StoryWordingTests
{
    [Theory]
    [InlineData("en_GB", "the housekeeper set them out", "the ice came up")]
    [InlineData("ar_EG", "مدبّرة البيت رصّتهم", "التلج طلع")]
    [InlineData("fr", "la gouvernante les a sortis", "la glace est montée")]
    [InlineData("es", "el ama de llaves las dejó preparadas", "subieron el hielo")]
    [InlineData("ru", "их расставила экономка", "принесли лёд")]
    [InlineData("zh_CN", "女管家摆好杯子", "冰块送上楼")]
    public void The_poisoning_window_says_how_both_its_ends_are_known(string locale, string setOut, string ice)
    {
        foreach (var file in ShippedText.Files)
        {
            foreach (var id in new[] { "case.evidence.gamal-3", "case.evidence.samir-3" })
            {
                var line = ShippedText.Line(file, id, locale);
                Assert.True(line.Contains(setOut, System.StringComparison.Ordinal), $"{file} {id}: who set the glasses out? {line}");
                Assert.True(line.Contains(ice, System.StringComparison.Ordinal), $"{file} {id}: when did the ice come up? {line}");
            }
        }
    }

    /// <summary>The Campaign greets the investigator by the title the witnesses of the offline cases use.</summary>
    [Theory]
    [InlineData("en_GB", "Inspector")]
    [InlineData("ar_EG", "يا حضرة المفتش")]
    [InlineData("fr", "Inspecteur")]
    [InlineData("es", "inspector")]
    [InlineData("ru", "инспектор")]
    [InlineData("zh_CN", "探长")]
    public void The_investigator_has_one_title(string locale, string title)
    {
        Assert.Contains(title, ShippedText.Line(ShippedText.Strings, "ui.topic.name", locale), System.StringComparison.Ordinal);
        Assert.Contains(title, ShippedText.Line(ShippedText.GameDevelopment, "tut.a.nawal.earring", locale), System.StringComparison.Ordinal);
        Assert.Contains(title, ShippedText.Line(ShippedText.SimpleMachines, "sm.a.nawal.earring", locale), System.StringComparison.Ordinal);
    }

    /// <summary>The Arabic says one word for one thing: Samir's club, and the footman who keeps the slate at the stair.</summary>
    [Theory]
    [InlineData(@"\bclub\b", "نادي", "كلوب", "كلوبه")]
    [InlineData(@"\bfootman", "سفرجي", "فراش", "خدام")]
    public void The_Arabic_has_one_word_for_the_club_and_one_for_the_footman(string english, string word, params string[] others)
    {
        var problems = new List<string>();
        foreach (var file in ShippedText.Files)
        {
            foreach (var (id, line) in ShippedText.Lines(file))
            {
                // Whole words, with whatever is joined to their front: "ناديه", Nadia as it is often typed, is not a club.
                var words = AnswerText.Normalise(line["ar_EG"]).Split(' ').Select(w => Regex.Replace(w, "^و?(ال|لل)?", "")).ToHashSet();
                if (Regex.IsMatch(line["en_GB"], english) && !words.Contains(word))
                {
                    problems.Add($"{file} {id}: no {word}");
                }

                problems.AddRange(others.Where(words.Contains).Select(o => $"{file} {id}: {o}"));
            }
        }

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void The_Arabic_does_not_count_two_dead()
    {
        // Arabic has a dual, so "the bodies" says how many: three died.
        Assert.All(
            ShippedText.Files.SelectMany(f => ShippedText.Lines(f)),
            line => Assert.DoesNotContain("جثتين", AnswerText.Normalise(line.Value["ar_EG"])));
    }
}
