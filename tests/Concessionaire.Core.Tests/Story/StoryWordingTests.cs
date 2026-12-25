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
}
