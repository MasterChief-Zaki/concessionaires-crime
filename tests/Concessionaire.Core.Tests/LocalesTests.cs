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
    }

    [Theory]
    [InlineData("en_GB", 1, "ar_EG")]
    [InlineData("fr", 1, "en_GB")]
    [InlineData("en_GB", -1, "fr")]
    [InlineData("ar_EG", 3, "ar_EG")]
    public void CycleWrapsBothWays(string from, int step, string expected)
    {
        Assert.Equal(expected, Locales.Cycle(Locales.Resolve(from), step).Code);
    }
}
