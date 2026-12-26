using System;
using Concessionaire.Core.Settings;
using Xunit;

namespace Concessionaire.Core.Tests;

public class GameSettingsTests
{
    [Fact]
    public void DefaultsAreSensible()
    {
        var d = GameSettings.Defaults;

        Assert.Equal("en_GB", d.Locale);
        Assert.InRange(d.MasterVolume, 0f, 1f);
        Assert.Equal(WindowMode.Fullscreen, d.WindowMode);
        Assert.Equal(1f, d.MouseSensitivity);
        Assert.False(d.ReducedMotion);
    }

    [Theory]
    [InlineData(-1f, 0f)]
    [InlineData(0.25f, 0.25f)]
    [InlineData(7f, 1f)]
    [InlineData(float.NaN, 0.8f)]
    public void VolumeIsClamped(float input, float expected)
    {
        Assert.Equal(expected, GameSettings.Defaults.WithMasterVolume(input).MasterVolume);
    }

    [Theory]
    [InlineData(0f, GameSettings.MinMouseSensitivity)]
    [InlineData(1.5f, 1.5f)]
    [InlineData(99f, GameSettings.MaxMouseSensitivity)]
    [InlineData(float.PositiveInfinity, 1f)]
    public void SensitivityIsClamped(float input, float expected)
    {
        Assert.Equal(expected, GameSettings.Defaults.WithMouseSensitivity(input).MouseSensitivity);
    }

    [Theory]
    [InlineData("ar_EG", "ar_EG")]
    [InlineData("ar", "ar_EG")]
    [InlineData("fr_CA", "fr")]
    [InlineData("en-US", "en_GB")]
    [InlineData("de_DE", "en_GB")]
    [InlineData("", "en_GB")]
    public void LocaleResolvesToAShippedLanguage(string input, string expected)
    {
        Assert.Equal(expected, GameSettings.Defaults.WithLocale(input).Locale);
    }

    [Fact]
    public void UnknownWindowModeFallsBackToDefault()
    {
        Assert.Equal(GameSettings.Defaults.WindowMode, GameSettings.Defaults.WithWindowMode((WindowMode)42).WindowMode);
    }

    [Fact]
    public void WithMethodsDoNotMutateTheOriginal()
    {
        var original = GameSettings.Defaults;
        _ = original.WithMasterVolume(0.1f).WithLocale("fr");

        Assert.Equal(0.8f, original.MasterVolume);
        Assert.Equal("en_GB", original.Locale);
    }

    [Fact]
    public void Bus_volumes_default_to_designed_levels()
    {
        var d = GameSettings.Defaults;

        Assert.Equal(0.7f, d.MusicVolume);
        Assert.Equal(0.8f, d.AmbienceVolume);
        Assert.Equal(1f, d.VoiceVolume);
        Assert.Equal(0.8f, d.SfxVolume);
    }

    [Fact]
    public void WithVolume_clamps_and_rejects_non_finite()
    {
        var d = GameSettings.Defaults;

        Assert.Equal(1f, d.WithVolume(VolumeBus.Music, 1.5f).Volume(VolumeBus.Music));
        Assert.Equal(0f, d.WithVolume(VolumeBus.Ambience, -0.2f).Volume(VolumeBus.Ambience));
        Assert.Equal(0.8f, d.WithVolume(VolumeBus.Sfx, float.NaN).Volume(VolumeBus.Sfx));
        Assert.Equal(1f, d.WithVolume(VolumeBus.Voice, float.NaN).Volume(VolumeBus.Voice));
        Assert.Equal(0.25f, d.WithVolume(VolumeBus.Voice, 0.25f).VoiceVolume);
    }

    [Fact]
    public void WithVolume_unknown_bus_throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GameSettings.Defaults.WithVolume((VolumeBus)99, 0.5f));
        Assert.Throws<ArgumentOutOfRangeException>(() => GameSettings.Defaults.Volume((VolumeBus)99));
    }
}
