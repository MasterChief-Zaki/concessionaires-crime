using System;
using Concessionaire.Core.Audio;
using Xunit;

namespace Concessionaire.Core.Tests.Audio;

public class AudioMathTests
{
    [Fact]
    public void Slider_and_duck_chain()
    {
        Assert.Equal(-21.04f, AudioMath.ChainDb(AudioMath.SliderToDb(0.5f), -9f), 0.05f);
        Assert.Equal(AudioMath.SilenceDb, AudioMath.ChainDb(AudioMath.SliderToDb(0f), -9f));
    }

    [Theory]
    [InlineData(1f, 0f)]
    [InlineData(0.5f, -12.04f)]
    [InlineData(0.1f, -40f)]
    public void SliderFollowsTheSquareLaw(float slider, float expectedDb)
    {
        Assert.Equal(expectedDb, AudioMath.SliderToDb(slider), 0.01f);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-0.5f)]
    [InlineData(float.NaN)]
    public void SliderAtZeroIsTrueSilence(float slider)
    {
        Assert.Equal(AudioMath.SilenceDb, AudioMath.SliderToDb(slider));
        Assert.True(AudioMath.IsSilent(slider));
        Assert.Equal(0f, AudioMath.DbToGain(AudioMath.SliderToDb(slider)));
    }

    [Fact]
    public void SliderIsMonotonicAndReachesSilenceSmoothly()
    {
        var previous = AudioMath.SliderToDb(0.01f);
        for (var i = 2; i <= 100; i++)
        {
            var db = AudioMath.SliderToDb(i / 100f);
            Assert.True(db > previous, $"{i}% should be louder than {i - 1}%");
            previous = db;
        }

        // The first step above silence is already near the floor, so there is no jump to mute.
        Assert.True(AudioMath.SliderToDb(0.01f) <= -79f);
    }

    [Fact]
    public void SliderSpreadsLoudnessAcrossItsTravel()
    {
        // Half way should be roughly half as loud (−10 dB), not barely quieter (−6 dB, linear gain).
        Assert.InRange(AudioMath.SliderToDb(0.5f), -13f, -9f);
    }

    [Fact]
    public void ChainingBusesMultipliesGains()
    {
        var chained = AudioMath.ChainDb(-6f, -3f, AudioMath.SliderToDb(0.8f));
        var multiplied = AudioMath.DbToGain(-6f) * AudioMath.DbToGain(-3f) * AudioMath.LoudnessToGain(0.8f);
        Assert.Equal(multiplied, AudioMath.DbToGain(chained), 0.0001f);
    }

    [Fact]
    public void AMutedStageSilencesTheChain()
    {
        Assert.Equal(AudioMath.SilenceDb, AudioMath.ChainDb(0f, AudioMath.SilenceDb, 6f));
    }

    [Theory]
    [InlineData(0.5f)]
    [InlineData(0.001f)]
    [InlineData(2f)]
    public void GainAndDbRoundTrip(float gain)
    {
        Assert.Equal(gain, AudioMath.DbToGain(AudioMath.GainToDb(gain)), gain * 0.0001f);
    }

    [Fact]
    public void InverseDistanceLosesSixDecibelsPerDoubling()
    {
        Assert.Equal(0f, AudioMath.InverseDistanceDb(3f, 3f), 0.01f);
        Assert.Equal(-6.02f, AudioMath.InverseDistanceDb(6f, 3f), 0.01f);
        Assert.Equal(-12.04f, AudioMath.InverseDistanceDb(12f, 3f), 0.01f);
    }

    [Fact]
    public void InverseDistanceIsCappedUpClose()
    {
        Assert.Equal(3f, AudioMath.InverseDistanceDb(0f, 3f));
        Assert.Equal(1f, AudioMath.InverseDistanceDb(0.1f, 3f, maxDb: 1f));
    }

    [Fact]
    public void UnitSizeHitsTheIntendedLevel()
    {
        var unit = AudioMath.UnitSizeFor(8f, -12f);
        Assert.Equal(-12f, AudioMath.InverseDistanceDb(8f, unit), 0.01f);
    }

    [Fact]
    public void FadesAreEasedAndEndExactly()
    {
        Assert.Equal(AudioMath.SilenceDb, AudioMath.FadeDb(0f, fadingIn: true));
        Assert.Equal(0f, AudioMath.FadeDb(1f, fadingIn: true));
        Assert.Equal(0f, AudioMath.FadeDb(0f, fadingIn: false));
        Assert.Equal(AudioMath.SilenceDb, AudioMath.FadeDb(1f, fadingIn: false));

        var previous = AudioMath.SilenceDb;
        for (var i = 1; i <= 50; i++)
        {
            var db = AudioMath.FadeDb(i / 50f, fadingIn: true);
            Assert.True(db >= previous);
            previous = db;
        }

        // Half way through, the fade is half way along the loudness axis.
        Assert.Equal(AudioMath.SliderToDb(0.5f), AudioMath.FadeDb(0.5f, fadingIn: true), 0.01f);
    }

    [Fact]
    public void FollowerAttacksFasterThanItReleases()
    {
        var down = AudioMath.FollowDb(0f, -10f, 0.1, attackSeconds: 0.1, releaseSeconds: 1);
        var up = AudioMath.FollowDb(-10f, 0f, 0.1, attackSeconds: 0.1, releaseSeconds: 1);

        Assert.Equal(-10f * (1f - MathF.Exp(-1f)), down, 0.001f);
        Assert.True(-10f - down < 0f - up, "Ducking in should cover more ground than recovering in the same time.");
    }

    [Fact]
    public void FollowerIsFrameRateIndependent()
    {
        var once = AudioMath.FollowDb(0f, -12f, 0.2, 0.15, 0.6);
        var stepped = 0f;
        for (var i = 0; i < 20; i++)
        {
            stepped = AudioMath.FollowDb(stepped, -12f, 0.01, 0.15, 0.6);
        }

        Assert.Equal(once, stepped, 0.001f);
    }

    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(0.5f, -4f)]
    [InlineData(1f, -8f)]
    [InlineData(3f, -8f)]
    public void DuckScalesWithSpeechPresence(float presence, float expected)
    {
        Assert.Equal(expected, AudioMath.DuckDb(presence, -8f), 0.001f);
    }

    [Fact]
    public void DriftIsBoundedSmoothAndRepeatable()
    {
        var previous = AudioMath.Drift(0, 10, 3);
        for (var i = 1; i < 2000; i++)
        {
            var value = AudioMath.Drift(i * 0.05, 10, 3);
            Assert.InRange(value, -1f, 1f);
            Assert.True(Math.Abs(value - previous) < 0.05f, "Drift should move gently between frames.");
            previous = value;
        }

        Assert.Equal(AudioMath.Drift(12.3, 10, 3), AudioMath.Drift(12.3, 10, 3));
        Assert.NotEqual(AudioMath.Drift(12.3, 10, 3), AudioMath.Drift(12.3, 10, 4));
    }
}
