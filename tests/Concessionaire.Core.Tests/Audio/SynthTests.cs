using System;
using System.Linq;
using Concessionaire.Core.Audio;
using Xunit;

namespace Concessionaire.Core.Tests.Audio;

public class SynthTests
{
    [Fact]
    public void VariantsDifferButEachIsRepeatable()
    {
        Assert.Equal(Synth.Swish(1), Synth.Swish(1));
        Assert.NotEqual(Synth.Swish(1), Synth.Swish(2));
        Assert.NotEqual(Synth.Stamp(1, 1f), Synth.Stamp(1, 1.08f));
    }

    [Fact]
    public void UiSoundsStartAndEndAtZero()
    {
        foreach (var sound in new[] { Synth.Swish(7), Synth.Stamp(11) })
        {
            Assert.True(Math.Abs(sound[0]) < 0.01f);
            Assert.Equal(0f, sound[^1], 0.0001f);
        }
    }

    [Fact]
    public void StepsInTheRainAndTheLampAreCleanAndRepeatable()
    {
        Assert.Equal(Synth.StepGravel(3), Synth.StepGravel(3));
        Assert.NotEqual(Synth.StepSplash(3), Synth.StepSplash(4));
        foreach (var sound in new[] { Synth.StepSplash(3), Synth.StepGravel(3), Synth.LampLit() })
        {
            Assert.All(sound, s => Assert.True(float.IsFinite(s)));
            Assert.True(Math.Abs(sound[0]) < 0.01f);
            Assert.Equal(0f, sound[^1], 0.0001f);
            Assert.InRange(Synth.Peak(sound), 0.05f, 1.5f);
        }
    }

    [Fact]
    public void CrossfadedLoopsHaveNoClickAtTheSeam()
    {
        var rain = Synth.Rain(5, 3f, muffled: false);
        var frames = rain.Length / 2;
        for (var c = 0; c < 2; c++)
        {
            var seam = Math.Abs(rain[c] - rain[(frames - 1) * 2 + c]);
            var typicalStep = Enumerable.Range(1, frames - 1).Average(i => Math.Abs(rain[i * 2 + c] - rain[(i - 1) * 2 + c]));
            Assert.True(seam < typicalStep * 8, $"Seam jump {seam} vs typical step {typicalStep}");
        }
    }

    [Fact]
    public void RunningWaterIsSeamlessAndTheDoorOnlyDullsIt()
    {
        var open = Synth.RunningWater(5, 3f);
        var shut = Synth.BehindDoor(open);
        Assert.Equal(open, Synth.RunningWater(5, 3f));
        Assert.Equal(open.Length, shut.Length);
        foreach (var water in new[] { open, shut })
        {
            Assert.All(water, s => Assert.True(float.IsFinite(s)));
            var typicalStep = Enumerable.Range(1, water.Length - 1).Average(i => Math.Abs(water[i] - water[i - 1]));
            Assert.True(Math.Abs(water[0] - water[^1]) < typicalStep * 8);
        }

        Assert.True(Brightness(shut) < Brightness(open) / 2);
        var rain = Synth.Rain(5, 3f, muffled: false);
        Assert.True(Brightness(open) < Brightness([.. rain.Where((_, i) => i % 2 == 0)]) * 0.8, "water runs lower than rain on glass");

        static double Brightness(float[] sound) =>
            Enumerable.Range(1, sound.Length - 1).Average(i => Math.Abs(sound[i] - sound[i - 1])) / sound.Average(s => Math.Abs(s));
    }

    [Fact]
    public void MurmurIsRepeatableSeamlessAndPausesBetweenPhrases()
    {
        var murmur = Synth.Murmur(3, 4f);
        Assert.Equal(murmur, Synth.Murmur(3, 4f));
        Assert.NotEqual(murmur, Synth.Murmur(4, 4f));
        Assert.Equal(Synth.SampleRate * 4, murmur.Length);
        Assert.True(Synth.Rms(murmur) > 0.001f);

        // Speech comes and goes: some 50 ms windows are near silent, others clearly voiced.
        var window = Synth.SampleRate / 20;
        var levels = Enumerable.Range(0, murmur.Length / window)
            .Select(w => Synth.Rms(murmur[(w * window)..((w + 1) * window)]))
            .ToArray();
        Assert.Contains(levels, l => l < levels.Max() * 0.1f);
        Assert.True(levels.Count(l => l > levels.Max() * 0.3f) > levels.Length / 5);

        var seam = Math.Abs(murmur[0] - murmur[^1]);
        var typicalStep = Enumerable.Range(1, murmur.Length - 1).Average(i => Math.Abs(murmur[i] - murmur[i - 1]));
        Assert.True(seam < typicalStep * 8 + 0.01f, $"Seam jump {seam} vs typical step {typicalStep}");
    }

    [Fact]
    public void CrowdIsStereoAndDark()
    {
        var crowd = Synth.Crowd(5, 3f, voices: 6);
        Assert.Equal(Synth.SampleRate * 3 * 2, crowd.Length);
        var left = Enumerable.Range(0, crowd.Length / 2).Select(i => crowd[i * 2]).ToArray();
        var right = Enumerable.Range(0, crowd.Length / 2).Select(i => crowd[i * 2 + 1]).ToArray();
        Assert.NotEqual(left, right);

        // Darkened: sample-to-sample movement is small next to the signal itself.
        var step = Enumerable.Range(1, left.Length - 1).Average(i => Math.Abs(left[i] - left[i - 1]));
        Assert.True(step < Synth.Rms(left) * 0.3f, $"step {step} vs rms {Synth.Rms(left)}");
    }

    [Fact]
    public void LoopCrossfadeShortensByTheFadeAndKeepsTheMiddle()
    {
        var input = Enumerable.Range(0, 100).Select(i => (float)i).ToArray();
        var looped = Synth.LoopCrossfade(input, 1, 10);

        Assert.Equal(90, looped.Length);
        Assert.Equal(input[50], looped[50]);
        Assert.Throws<ArgumentOutOfRangeException>(() => Synth.LoopCrossfade(input, 1, 60));
    }

    [Fact]
    public void NormaliseHitsTheRmsTargetUnderTheCeiling()
    {
        var bed = Synth.Rain(9, 2f, muffled: true);
        Synth.Normalise(bed, -24f, -1f);

        Assert.Equal(-24f, AudioMath.GainToDb(Synth.Rms(bed)), 0.1f);
        Assert.True(AudioMath.GainToDb(Synth.Peak(bed)) <= -1f + 0.001f);
    }

    [Fact]
    public void NormaliseLetsThePeakCeilingWin()
    {
        var spike = new float[1000];
        spike[500] = 1f;
        Synth.Normalise(spike, -3f, -6f);

        Assert.Equal(-6f, AudioMath.GainToDb(Synth.Peak(spike)), 0.01f);
    }

    [Fact]
    public void RoomToneIsQuietAndSeamless()
    {
        var tone = Synth.RoomTone(3, 2f);
        Assert.Equal(Synth.SampleRate * 2, tone.Length);
        Assert.True(Synth.Peak(tone) < 1f);
        Assert.True(Math.Abs(tone[0] - tone[^1]) < 0.01f);
    }

    [Fact]
    public void CrashSoundsVaryButEachIsRepeatable()
    {
        Assert.Equal(Synth.TrayCrash(1), Synth.TrayCrash(1));
        Assert.NotEqual(Synth.TrayCrash(1), Synth.TrayCrash(2));
        Assert.Equal(Synth.GlassShatter(4), Synth.GlassShatter(4));
        Assert.NotEqual(Synth.GlassShatter(4), Synth.GlassShatter(5));
    }

    [Fact]
    public void CrashSoundsAreLoudButNeverClipAndEndInSilence()
    {
        foreach (var sound in new[] { Synth.TrayCrash(3), Synth.GlassShatter(3) })
        {
            Assert.True(Synth.Peak(sound) <= 1f);
            Assert.True(Synth.Peak(sound) > 0.5f, "A crash should be loud");
            Assert.True(Math.Abs(sound[0]) < 0.05f);
            Assert.Equal(0f, sound[^1], 0.0001f);
            Assert.All(sound, s => Assert.True(float.IsFinite(s)));
        }
    }

    [Fact]
    public void TheTrayRingsLongerThanTheGlassTinkles()
    {
        Assert.True(Synth.TrayCrash(1).Length > Synth.GlassShatter(1).Length);
    }
}
