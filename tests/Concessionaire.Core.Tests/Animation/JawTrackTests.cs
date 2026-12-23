using System;
using Concessionaire.Core.Animation;
using Xunit;

namespace Concessionaire.Core.Tests.Animation;

public class JawTrackTests
{
    private const int Rate = 24000;

    private static short[] Tone(double seconds, double amplitude, double hz = 220)
    {
        var pcm = new short[(int)(seconds * Rate)];
        for (var i = 0; i < pcm.Length; i++)
        {
            pcm[i] = (short)(amplitude * short.MaxValue * Math.Sin(2 * Math.PI * hz * i / Rate));
        }

        return pcm;
    }

    private static short[] Concat(params short[][] parts)
    {
        var length = 0;
        foreach (var part in parts)
        {
            length += part.Length;
        }

        var result = new short[length];
        var offset = 0;
        foreach (var part in parts)
        {
            part.CopyTo(result, offset);
            offset += part.Length;
        }

        return result;
    }

    [Fact]
    public void Jaw_from_silence_is_closed()
    {
        var track = JawTrack.FromPcm(new short[Rate], Rate);

        Assert.Equal(1.0, track.Seconds, 6);
        for (var t = 0.0; t <= 1.0; t += 0.01)
        {
            Assert.Equal(0f, track.At(t));
        }
    }

    [Fact]
    public void Jaw_from_loud_tone_opens_past_half()
    {
        var track = JawTrack.FromPcm(Tone(1.0, 0.5), Rate);

        Assert.True(track.At(0.5) > 0.5f);
        Assert.InRange(track.At(0.5), 0f, 1f);
    }

    [Fact]
    public void Jaw_attack_faster_than_release()
    {
        var track = JawTrack.FromPcm(Concat(new short[Rate / 2], Tone(1.0, 0.5), new short[Rate]), Rate);

        double Crossing(double from, bool rising)
        {
            for (var t = from; t < track.Seconds; t += 1.0 / 240)
            {
                if (rising ? track.At(t) >= 0.5f : track.At(t) < 0.5f)
                {
                    return t - from;
                }
            }

            return double.PositiveInfinity;
        }

        var attack = Crossing(0.5, rising: true);
        var release = Crossing(1.5, rising: false);
        Assert.True(attack < release, $"attack {attack:0.000} s, release {release:0.000} s");
        Assert.True(release < 0.5);
        Assert.Equal(0f, track.At(2.4), 2);
    }

    [Fact]
    public void Jaw_at_22050_Hz_does_not_drift()
    {
        const int Rate22 = 22050;
        var tone = new short[Rate22];
        for (var i = 0; i < tone.Length; i++)
        {
            tone[i] = (short)(0.5 * short.MaxValue * Math.Sin(2 * Math.PI * 220 * i / Rate22));
        }

        var track = JawTrack.FromPcm(Concat(new short[60 * Rate22], tone), Rate22);
        var onset = double.PositiveInfinity;
        for (var t = 59.9; t < 61.0; t += 0.001)
        {
            if (track.At(t) >= 0.5f)
            {
                onset = t;
                break;
            }
        }

        Assert.Equal(61.0, track.Seconds, 6);
        Assert.InRange(onset, 59.99, 60.04);
    }

    [Fact]
    public void Jaw_from_text_closes_on_spaces_and_punctuation_in_every_script()
    {
        AssertClosesAtGaps("Hello, world. Again", "en_GB");
        AssertClosesAtGaps("كل حاجة، يا شيري؟ تاني", "ar_EG");
        AssertClosesAtGaps("Está aquí. ¿Quién, usted?", "es");
        AssertClosesAtGaps("Добрый вечер, доктор. Входите", "ru");
        AssertClosesAtGaps("晚上好，先生。请进来", "zh_CN");
    }

    [Theory]
    [InlineData("í", "t")]
    [InlineData("ы", "т")]
    [InlineData("好", "т")]
    public void Jaw_from_text_opens_wider_on_vowels_in_every_script(string vowel, string consonant)
    {
        Assert.True(JawTrack.FromText(vowel, "es", 0.5).At(0.25) > JawTrack.FromText(consonant, "es", 0.5).At(0.25));
    }

    private static void AssertClosesAtGaps(string text, string locale)
    {
        const double Seconds = 4.0;
        var track = JawTrack.FromText(text, locale, Seconds);
        var opened = 0f;
        for (var t = 0.0; t < Seconds; t += 0.01)
        {
            opened = Math.Max(opened, track.At(t));
        }

        Assert.True(opened > 0.4f, $"{locale}: the jaw never opened.");
        var gaps = 0;
        for (var i = 1; i < text.Length - 1; i++)
        {
            if (char.IsPunctuation(text[i]))
            {
                gaps++;
                var (start, end) = JawTrack.TextSpan(text, i, Seconds);
                var closest = 1f;
                for (var t = start; t <= end + 0.08; t += 0.005)
                {
                    closest = Math.Min(closest, track.At(t));
                }

                Assert.True(closest < 0.15f, $"{locale}: jaw stays at {closest:0.00} around '{text[i]}'.");
            }
        }

        Assert.True(gaps >= 2);
    }

    [Fact]
    public void Jaw_from_text_spans_seconds()
    {
        var track = JawTrack.FromText("Rain on New Year's Eve.", "en_GB", 2.5);

        Assert.Equal(2.5, track.Seconds, 6);
        Assert.Equal(0f, track.At(2.5));
        Assert.Equal(0f, track.At(3.0));
        Assert.Equal(0f, track.At(-1));
        Assert.True(track.At(0.3) > 0f || track.At(0.4) > 0f);
        Assert.Equal(0.0, JawTrack.FromText(string.Empty, "fr", 0).Seconds);
        Assert.Equal(0f, JawTrack.FromText("Bonsoir", "fr", 0).At(0));
    }
}
