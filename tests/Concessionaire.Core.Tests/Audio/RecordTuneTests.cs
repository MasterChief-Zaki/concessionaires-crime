using System;
using System.Linq;
using Concessionaire.Core.Audio;
using Xunit;

namespace Concessionaire.Core.Tests.Audio;

public class RecordTuneTests
{
    private static readonly float[] Tune = RecordTune.Render();

    [Fact]
    public void The_tune_is_short_clean_and_always_the_same()
    {
        Assert.Equal(RecordTune.Seconds * Synth.SampleRate, Tune.Length);
        Assert.All(Tune, s => Assert.True(float.IsFinite(s) && Math.Abs(s) <= 0.98f));
        Assert.Equal(0f, Tune[0]);
        Assert.Equal(0f, Tune[^1]);
        Assert.Equal(-20, 20 * Math.Log10(Math.Sqrt(Tune.Average(s => (double)s * s))), 0.5);
        Assert.Equal(Tune, RecordTune.Render());
    }

    /// <summary>Sent past at half speed, the held note has half the pitch: what the strip shows is what is heard.</summary>
    [Theory]
    [InlineData(1.0)]
    [InlineData(0.75)]
    [InlineData(0.5)]
    public void Played_slower_the_held_note_sounds_lower_by_the_same_share(double share)
    {
        var from = (int)(RecordTune.HeldFrom * Synth.SampleRate) + 2000;
        var heard = Enumerable.Range(0, 20000).Select(i => (double)Tune[from + (int)(i * share)]).ToArray();
        Assert.True(Strength(heard, RecordTune.HeldHertz * share) > 20 * Strength(heard, RecordTune.HeldHertz * share * 1.12));
        Assert.True(Strength(heard, RecordTune.HeldHertz * share) > 20 * Strength(heard, RecordTune.HeldHertz * share / 1.12));
    }

    /// <summary>How much of one frequency there is in the samples.</summary>
    private static double Strength(double[] samples, double hertz)
    {
        var (re, im) = (0.0, 0.0);
        for (var i = 0; i < samples.Length; i++)
        {
            var window = 0.5 - 0.5 * Math.Cos(Math.Tau * i / samples.Length);
            var (sin, cos) = Math.SinCos(Math.Tau * hertz * i / Synth.SampleRate);
            re += samples[i] * cos * window;
            im += samples[i] * sin * window;
        }

        return Math.Sqrt(re * re + im * im);
    }
}
