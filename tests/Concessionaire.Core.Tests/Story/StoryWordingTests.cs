using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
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
        AssertSays("case.evidence.gamal-3", locale, setOut, ice);
        AssertSays("case.evidence.samir-3", locale, setOut, ice);
    }

    /// <summary>The poison went in before the ice came up, because the housekeeper was at the door from then on.</summary>
    [Theory]
    [InlineData("en_GB", "she was on the landing outside", "nobody went in")]
    [InlineData("ar_EG", "المدبّرة كانت واقفة على البسطة قدّام المكتب", "ماحدّش دخل")]
    [InlineData("fr", "la gouvernante est restée sur le palier, devant le bureau", "personne n'est entré")]
    [InlineData("es", "el ama de llaves estuvo en el rellano, ante el despacho", "no entró nadie")]
    [InlineData("ru", "экономка была на площадке перед кабинетом", "внутрь никто не входил")]
    [InlineData("zh_CN", "女管家一直在办公室外的二楼平台上", "没有人进去过")]
    public void The_glasses_were_watched_after_the_ice_came_up(string locale, string housekeeper, string nobody)
    {
        AssertSays("case.evidence.gamal-3", locale, housekeeper, nobody);
        AssertSays("case.evidence.samir-3", locale, housekeeper, nobody);
    }

    /// <summary>
    /// The card that clears Samir says who kept each of the two stairs while the glasses could be poisoned. In Game
    /// Development nobody says that he left the hall, so its card has nothing to answer.
    /// </summary>
    [Theory]
    [InlineData("en_GB", "the footman was at the grand stair", "the kitchen boy at the servants' stair")]
    [InlineData("ar_EG", "السفرجي كان واقف عند السلم الكبير", "المطبخ عند سلم الخدّامين")]
    [InlineData("fr", "le valet était au grand escalier", "le garçon de cuisine à l'escalier de service")]
    [InlineData("es", "el lacayo estaba en la escalera principal", "el pinche de cocina en la de servicio")]
    [InlineData("ru", "лакей был у парадной лестницы", "поварёнок — у чёрной")]
    [InlineData("zh_CN", "男仆在大楼梯旁", "厨房小厮在仆人楼梯旁")]
    public void Samirs_alibi_names_both_stairs(string locale, string footman, string kitchenBoy)
    {
        AssertSays([ShippedText.Strings, ShippedText.SimpleMachines], "case.evidence.gamal-4", locale, footman, kitchenBoy);
        Assert.DoesNotContain(footman, Straight(ShippedText.Line(ShippedText.GameDevelopment, "case.evidence.gamal-4", locale)), System.StringComparison.Ordinal);
    }

    /// <summary>The call does not cover every minute of the poisoning, so the card that clears Gamal looks at the slate too.</summary>
    [Theory]
    [InlineData("en_GB", "the stair footman's slate does not show him going up")]
    [InlineData("ar_EG", "على السلم مش مكتوب في")]
    [InlineData("fr", "l'ardoise du valet de l'escalier n'indique pas qu'il soit monté")]
    [InlineData("es", "en la pizarra del lacayo de la escalera no consta que subiera")]
    [InlineData("ru", "на грифельной доске лакея у лестницы не отмечено")]
    [InlineData("zh_CN", "守楼梯的男仆的石板上")]
    public void Gamals_alibi_rests_on_the_slate_too(string locale, string slate)
    {
        AssertSays("case.evidence.samir-4", locale, slate);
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

    /// <summary>
    /// A suspect who confesses too soon is caught by the sentence about Nadia, so it must stand in his confession word
    /// for word.
    /// </summary>
    [Theory]
    [InlineData("gamal")]
    [InlineData("samir")]
    public void The_confession_says_the_sentence_about_Nadia_that_gives_it_away(string killer)
    {
        using var template = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", "investigation", "case_template.json")));
        foreach (var phrases in template.RootElement.GetProperty("killerSecretPhrases").GetProperty(killer).EnumerateObject())
        {
            var confession = Straight(ShippedText.Line(ShippedText.Strings, $"case.secret.{killer}", phrases.Name));
            var nadia = ShippedText.Line(ShippedText.Strings, "npc.nadia.name", phrases.Name);

            Assert.True(
                phrases.Value.EnumerateArray().Select(p => Straight(p.GetString()!)).Any(p =>
                    p.Contains(nadia, System.StringComparison.Ordinal) && confession.Contains(p, System.StringComparison.Ordinal)),
                $"{phrases.Name}: no caught sentence about Nadia in: {confession}");
        }
    }

    /// <summary>The ending is told to a player who may have accused the wrong man, so it gives neither name away.</summary>
    [Fact]
    public void The_ending_names_neither_suspect()
    {
        var problems =
            from closing in ShippedText.Lines(ShippedText.Strings).Where(l => l.Key.StartsWith("case.closing.", System.StringComparison.Ordinal))
            from line in closing.Value
            from suspect in new[] { "npc.agent_a.name", "npc.agent_b.name" }
            from name in ShippedText.Line(ShippedText.Strings, suspect, line.Key).Split(' ', '·')
            where line.Value.Contains(name, System.StringComparison.Ordinal)
            select $"{closing.Key} {line.Key} names {name}";

        Assert.Empty(problems);
    }

    [Fact]
    public void The_Arabic_does_not_count_two_dead()
    {
        // Arabic has a dual, so "the bodies" says how many: three died.
        Assert.All(
            ShippedText.Files.SelectMany(f => ShippedText.Lines(f)),
            line => Assert.DoesNotContain("جثتين", AnswerText.Normalise(line.Value["ar_EG"])));
    }

    /// <summary>Each case's own telling of one card has all of <paramref name="words"/>.</summary>
    private static void AssertSays(string id, string locale, params string[] words) =>
        AssertSays(ShippedText.Files, id, locale, words);

    private static void AssertSays(string[] files, string id, string locale, params string[] words)
    {
        foreach (var file in files)
        {
            var line = Straight(ShippedText.Line(file, id, locale));
            Assert.All(words, w => Assert.True(line.Contains(w, System.StringComparison.Ordinal), $"{file} {id}: no '{w}' in: {line}"));
        }
    }

    private static string Straight(string text) => text.Replace('’', '\'');
}
