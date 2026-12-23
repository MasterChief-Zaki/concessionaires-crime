using Concessionaire.Core.Localization;
using Xunit;

namespace Concessionaire.Core.Tests;

public class LocalesTests
{
    [Fact]
    public void OnlyArabicIsRightToLeft()
    {
        Assert.True(Locales.ArabicEg.IsRightToLeft);
        Assert.False(Locales.EnglishGb.IsRightToLeft);
        Assert.False(Locales.French.IsRightToLeft);
        Assert.False(Locales.Spanish.IsRightToLeft);
        Assert.False(Locales.Russian.IsRightToLeft);
        Assert.False(Locales.ChineseSimplified.IsRightToLeft);
    }

    [Theory]
    [InlineData("es", "es")]
    [InlineData("es_ES", "es")]
    [InlineData("es-419", "es")]
    [InlineData("es_MX", "es")]
    [InlineData("ru", "ru")]
    [InlineData("ru_RU", "ru")]
    [InlineData("zh", "zh_CN")]
    [InlineData("zh_CN", "zh_CN")]
    [InlineData("zh-cn", "zh_CN")]
    [InlineData("zh_SG", "zh_CN")]
    [InlineData("zh_Hans", "zh_CN")]
    [InlineData("zh-Hans-CN", "zh_CN")]
    [InlineData("zh_TW", "zh_CN")]
    [InlineData("fr_CA", "fr")]
    [InlineData("de", "en_GB")]
    public void VariantsResolveToTheirLanguage(string code, string expected)
    {
        Locale[] shipped = [Locales.EnglishGb, Locales.ArabicEg, Locales.French, Locales.Spanish, Locales.Russian, Locales.ChineseSimplified];

        Assert.Equal(expected, Locales.Resolve(code, shipped).Code);
    }

    [Theory]
    [InlineData("en_GB", 1, "ar_EG")]
    [InlineData("fr", 1, "es")]
    [InlineData("zh_CN", 1, "en_GB")]
    [InlineData("en_GB", -1, "zh_CN")]
    [InlineData("ar_EG", 3, "ru")]
    [InlineData("ar_EG", 6, "ar_EG")]
    public void CycleWrapsBothWays(string from, int step, string expected)
    {
        Assert.Equal(expected, Locales.Cycle(Locales.Resolve(from), step).Code);
    }
}
