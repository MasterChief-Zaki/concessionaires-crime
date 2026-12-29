using System;
using System.IO;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Localization;
using Xunit;

namespace Concessionaire.Core.Tests.Story;

/// <summary>The texts of the closing steps: there for every killer, with their gaps, and short enough for a page.</summary>
public class ClosingTextsTests
{
    private static readonly CaseTemplate Template = CaseJson.DeserializeTemplate(
        File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", "investigation", "case_template.json")));

    [Theory]
    [InlineData("chapter.arrived")]
    [InlineData("chapter.killer")]
    [InlineData("case.closing.other")]
    public void A_name_has_its_one_gap_in_every_language(string key) =>
        Assert.All(Locales.All, locale => Assert.Equal(2, Line(key, locale.Code).Split("{0}").Length));

    [Fact]
    public void Every_piece_of_proof_has_a_short_line_that_fits_beside_three_others()
    {
        var proof = Template.Evidence.SelectMany(run => run.Value.Where(p => p.Implicates == run.Key)).Select(p => p.Id).ToList();

        Assert.Equal(8, proof.Count);
        Assert.All(proof, id => Assert.All(Locales.All, locale => Assert.InRange(Line("chapter.proof." + id, locale.Code).Length, 1, 170)));
        Assert.Equal(
            proof.Order(StringComparer.Ordinal),
            ShippedText.Lines(ShippedText.Strings).Keys.Where(k => k.StartsWith("chapter.proof.", StringComparison.Ordinal))
                .Select(k => k["chapter.proof.".Length..]).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Samir_calls_the_Pasha_a_fool_and_no_more_in_French()
    {
        var said = Line("case.secret.samir", "fr");

        Assert.Contains("Le vieil imbécile a dû", said, StringComparison.Ordinal);
        Assert.DoesNotContain("vieux fou", said, StringComparison.Ordinal);
    }

    private static string Line(string key, string locale) => ShippedText.Line(ShippedText.Strings, key, locale);
}
