using Concessionaire.Core.Localization;
using Xunit;

namespace Concessionaire.Core.Tests;

public class NumberFormatTests
{
    [Theory]
    [InlineData("en_GB", 80, "80%")]
    [InlineData("fr", 80, "80 %")]
    [InlineData("ar_EG", 80, "٨٠٪")]
    [InlineData("ar_EG", 0, "٠٪")]
    [InlineData("ar_EG", 100, "١٠٠٪")]
    public void PercentFollowsTheLocale(string code, int value, string expected)
    {
        Assert.Equal(expected, NumberFormat.Percent(value, Locales.Resolve(code)));
    }

    [Theory]
    [InlineData("en_GB", 1.0, 2, "1.00")]
    [InlineData("fr", 1.0, 2, "1,00")]
    [InlineData("ar_EG", 1.0, 2, "١٫٠٠")]
    [InlineData("ar_EG", 2.346, 2, "٢٫٣٥")]
    [InlineData("ar_EG", 7.4, 0, "٧")]
    public void FixedUsesTheLocaleDecimalSign(string code, double value, int decimals, string expected)
    {
        Assert.Equal(expected, NumberFormat.Fixed(value, decimals, Locales.Resolve(code)));
    }

    [Theory]
    [InlineData("en_GB", 12500, "12,500")]
    [InlineData("fr", 12500, "12 500")]
    [InlineData("ar_EG", 12500, "١٢٬٥٠٠")]
    [InlineData("ar_EG", 214, "٢١٤")]
    public void IntegerGroupsThousands(string code, long value, string expected)
    {
        Assert.Equal(expected, NumberFormat.Integer(value, Locales.Resolve(code)));
    }

    [Theory]
    [InlineData("es", "80\u202F%", "1,50", "-3000", "12\u202F500", "1\u202F234\u202F567")]
    [InlineData("ru", "80\u202F%", "1,50", "-3000", "12\u202F500", "1\u202F234\u202F567")]
    [InlineData("zh_CN", "80%", "1.50", "-3,000", "12,500", "1,234,567")]
    public void SpanishRussianAndChineseFollowTheirOwnRules(
        string code, string percent, string number, string four, string five, string seven)
    {
        var locale = Locales.Resolve(code, [Locales.EnglishGb, Locales.Spanish, Locales.Russian, Locales.ChineseSimplified]);

        Assert.Equal(percent, NumberFormat.Percent(80, locale));
        Assert.Equal(number, NumberFormat.Fixed(1.5, 2, locale));
        Assert.Equal(four, NumberFormat.Integer(-3000, locale));
        Assert.Equal(five, NumberFormat.Integer(12500, locale));
        Assert.Equal(seven, NumberFormat.Integer(1234567, locale));
        Assert.False(NumberFormat.UsesEasternArabicDigits(locale));
    }

    [Fact]
    public void EasternArabicMapsEveryDigitAndSeparator()
    {
        Assert.Equal("٠١٢٣٤٥٦٧٨٩", NumberFormat.ToEasternArabic("0123456789"));
        Assert.Equal("-١٬٢٣٤٫٥", NumberFormat.ToEasternArabic("-1,234.5"));
        Assert.Equal("رقم ٢١٤", NumberFormat.ToEasternArabic("رقم 214"));
    }

    [Fact]
    public void OnlyArabicUsesEasternDigits()
    {
        Assert.True(NumberFormat.UsesEasternArabicDigits(Locales.ArabicEg));
        Assert.False(NumberFormat.UsesEasternArabicDigits(Locales.EnglishGb));
        Assert.False(NumberFormat.UsesEasternArabicDigits(Locales.French));
    }

    [Theory]
    [InlineData("en_GB", 0, "0:00")]
    [InlineData("fr", 9.9, "0:09")]
    [InlineData("zh_CN", 84, "1:24")]
    [InlineData("ar_EG", 84, "١:٢٤")]
    [InlineData("ar_EG", 605, "١٠:٠٥")]
    public void MinutesSecondsCountsUpInTheLocalesDigits(string code, double seconds, string expected)
    {
        Assert.Equal(expected, NumberFormat.MinutesSeconds(seconds, Locales.Resolve(code)));
    }
}
