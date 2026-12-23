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

    [Theory]
    [InlineData("es", "Estuve en la biblioteca toda la noche y no oí nada.")]
    [InlineData("ru", "Я был в библиотеке всю ночь и ничего не слышал.")]
    [InlineData("zh_CN", "我整晚都在图书室，什么也没听见。")]
    public void The_same_line_takes_about_as_long_in_each_language(string locale, string text)
    {
        var en = SpeechTiming.EstimateSeconds("I was in the library all night, and I heard nothing.", "en_GB");

        Assert.InRange(SpeechTiming.EstimateSeconds(text, locale) / en, 0.7, 1.4);
    }

    [Fact]
    public void Digits_take_time_to_say()
    {
        var one = SpeechTiming.EstimateSeconds("In 1922 the house was built, and again in 1950 it was sold.", "en_GB");
        var two = SpeechTiming.EstimateSeconds("In 19221922 the house was built, and again in 19501950 it was sold.", "en_GB");

        Assert.True(two > one + 0.8, $"{one:0.00} s vs {two:0.00} s");
    }

    [Fact]
    public void Long_lines_keep_their_pace_and_are_cut()
    {
        var text = string.Concat(System.Linq.Enumerable.Repeat("Banana bread at the villa. ", 60));
        var natural = SpeechTiming.NaturalSeconds(text, "en_GB");
        var track = SpeechTiming.Track(text, "en_GB");
        var paced = VisemeTrack.FromText(text, "en_GB", natural);

        Assert.True(natural > SpeechTiming.MaxSeconds);
        Assert.Equal(SpeechTiming.MaxSeconds, track.Seconds, 3);
        for (var t = 0.0; t < SpeechTiming.MaxSeconds - 1; t += 0.25)
        {
            Assert.Equal(paced.At(t).Open, track.At(t).Open, 3);
        }

        Assert.Equal(0f, track.At(SpeechTiming.MaxSeconds - 0.001).Open, 2);
    }
}
