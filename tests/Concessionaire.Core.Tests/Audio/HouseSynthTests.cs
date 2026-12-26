using System;
using System.Linq;
using Concessionaire.Core.Audio;
using Xunit;

namespace Concessionaire.Core.Tests.Audio;

public class HouseSynthTests
{
    [Fact]
    public void StoveHissIsRepeatableSteadyAndSeamless()
    {
        var hiss = HouseSynth.StoveHiss(3, 2f);
        Assert.Equal(hiss, HouseSynth.StoveHiss(3, 2f));
        Assert.Equal(Synth.SampleRate * 2, hiss.Length);
        Assert.All(hiss, s => Assert.True(float.IsFinite(s)));

        var window = Synth.SampleRate / 10;
        var levels = Enumerable.Range(0, hiss.Length / window).Select(w => Synth.Rms(hiss[(w * window)..((w + 1) * window)])).ToArray();
        Assert.True(levels.Max() < levels.Min() * 2f, $"The hiss swings from {levels.Min()} to {levels.Max()}");
        var step = Enumerable.Range(1, hiss.Length - 1).Average(i => Math.Abs(hiss[i] - hiss[i - 1]));
        Assert.True(Math.Abs(hiss[0] - hiss[^1]) < step * 8);
    }

    [Fact]
    public void DripsFallWithSilenceBetweenAndAtTheSeam()
    {
        var drips = HouseSynth.Drips(5, 8f);
        Assert.Equal(drips, HouseSynth.Drips(5, 8f));
        Assert.Equal(0f, drips[0]);
        Assert.Equal(0f, drips[^1]);

        var window = Synth.SampleRate / 20;
        var loud = Enumerable.Range(0, drips.Length / window).Count(w => Synth.Rms(drips[(w * window)..((w + 1) * window)]) > 0.02f);
        Assert.InRange(loud, 3, drips.Length / window / 3);
        Assert.True(Synth.Peak(drips) <= 1f);
    }
}
