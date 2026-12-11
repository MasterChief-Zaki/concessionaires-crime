using Concessionaire.Core.Animation;
using Xunit;

namespace Concessionaire.Core.Tests.Animation;

public class SpeechTimingTests
{
    [Fact]
    public void Longer_text_takes_longer()
    {
        var short1 = SpeechTiming.EstimateSeconds("Good evening.", "en_GB");
        var long1 = SpeechTiming.EstimateSeconds("Good evening. I was in the library all night, and I heard nothing at all until the shout.", "en_GB");

        Assert.True(long1 > short1 * 2, $"{short1:0.00} s vs {long1:0.00} s");
        Assert.InRange(long1, 4.0, 9.0);
    }

    [Fact]
    public void Estimate_is_clamped()
    {
        Assert.Equal(SpeechTiming.MinSeconds, SpeechTiming.EstimateSeconds("Oh.", "en_GB"));
        Assert.Equal(SpeechTiming.MinSeconds, SpeechTiming.EstimateSeconds(string.Empty, "fr"));
        Assert.Equal(SpeechTiming.MaxSeconds, SpeechTiming.EstimateSeconds(string.Concat(System.Linq.Enumerable.Repeat("banana ", 400)), "en_GB"));
    }

    [Fact]
    public void Arabic_and_English_of_similar_length_are_close()
    {
        var en = SpeechTiming.EstimateSeconds("I was in the library all night, and I heard nothing.", "en_GB");
        var ar = SpeechTiming.EstimateSeconds("كنت في المكتبة طول الليل، وما سمعتش حاجة.", "ar_EG");

        Assert.InRange(ar / en, 0.6, 1.6);
    }
}
