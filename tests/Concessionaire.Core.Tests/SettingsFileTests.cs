using System;
using System.IO;
using Concessionaire.Core.Settings;
using Xunit;

namespace Concessionaire.Core.Tests;

public class SettingsFileTests
{
    [Fact]
    public void RoundTripsEveryValue()
    {
        var settings = GameSettings.Defaults
            .WithLocale("ar_EG")
            .WithMasterVolume(0.35f)
            .WithWindowMode(WindowMode.Windowed)
            .WithWindowView(WindowView.Simple)
            .WithMouseSensitivity(2.25f)
            .WithReducedMotion(true);

        var loaded = SettingsFile.Parse(SettingsFile.Serialize(settings));

        Assert.Equal(settings, loaded);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \n")]
    public void MissingFileGivesDefaults(string? text)
    {
        Assert.Equal(GameSettings.Defaults, SettingsFile.Parse(text));
    }

    [Fact]
    public void WritesAGodotConfigFileCompatibleLayout()
    {
        var text = SettingsFile.Serialize(GameSettings.Defaults);

        Assert.Contains("[general]\n\nlocale=\"en_GB\"\n", text, System.StringComparison.Ordinal);
        Assert.Contains("[audio]\n\nmaster_volume=0.8\n", text, System.StringComparison.Ordinal);
        Assert.Contains("[video]\n\nwindow_mode=\"fullscreen\"\nwindow_view=\"full\"\n", text, System.StringComparison.Ordinal);
        Assert.Contains("[input]\n\nmouse_sensitivity=1.0\n", text, System.StringComparison.Ordinal);
        Assert.Contains("[accessibility]\n\nreduced_motion=false\n", text, System.StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[video]\n\nwindow_mode=\"windowed\"\n", WindowView.Full)]
    [InlineData("[video]\n\nwindow_view=\"simple\"\n", WindowView.Simple)]
    [InlineData("[video]\n\nwindow_view=\"7\"\n", WindowView.Full)]
    public void Window_view_falls_back_to_the_full_one(string text, WindowView expected)
    {
        Assert.Equal(expected, SettingsFile.Parse(text).WindowView);
    }

    [Fact]
    public void BadValuesFallBackPerKeyAndUnknownKeysAreIgnored()
    {
        const string text = """
            ; edited by hand
            [general]
            locale="klingon"
            colour="mauve"

            [audio]
            master_volume=loud

            [video]
            window_mode="borderless"

            [input]
            mouse_sensitivity=12
            """;

        var loaded = SettingsFile.Parse(text);

        Assert.Equal("en_GB", loaded.Locale);
        Assert.Equal(GameSettings.Defaults.MasterVolume, loaded.MasterVolume);
        Assert.Equal(GameSettings.Defaults.WindowMode, loaded.WindowMode);
        Assert.Equal(GameSettings.MaxMouseSensitivity, loaded.MouseSensitivity);
    }

    [Fact]
    public void ParsesNumbersInvariantly()
    {
        var loaded = SettingsFile.Parse("[audio]\nmaster_volume=0.5\n[input]\nmouse_sensitivity=1.75");

        Assert.Equal(0.5f, loaded.MasterVolume);
        Assert.Equal(1.75f, loaded.MouseSensitivity);
    }

    [Fact]
    public void Bus_volumes_round_trip_through_file()
    {
        var settings = GameSettings.Defaults
            .WithVolume(VolumeBus.Music, 0.15f)
            .WithVolume(VolumeBus.Ambience, 0.35f)
            .WithVolume(VolumeBus.Voice, 0.55f)
            .WithVolume(VolumeBus.Sfx, 0.95f);

        var text = SettingsFile.Serialize(settings);

        Assert.Contains("music_volume=0.15", text, System.StringComparison.Ordinal);
        Assert.Equal(settings, SettingsFile.Parse(text));
    }

    [Fact]
    public void Older_file_without_bus_keys_keeps_defaults()
    {
        var loaded = SettingsFile.Parse("[audio]\nmaster_volume=0.5\n");

        Assert.Equal(0.5f, loaded.MasterVolume);
        Assert.Equal(GameSettings.Defaults.MusicVolume, loaded.MusicVolume);
        Assert.Equal(GameSettings.Defaults.AmbienceVolume, loaded.AmbienceVolume);
        Assert.Equal(GameSettings.Defaults.VoiceVolume, loaded.VoiceVolume);
        Assert.Equal(GameSettings.Defaults.SfxVolume, loaded.SfxVolume);
    }

    [Fact]
    public void Older_file_without_reduced_motion_leaves_it_off()
    {
        const string older = "[general]\n\nlocale=\"fr\"\n\n[audio]\n\nmaster_volume=0.5\n\n[video]\n\nwindow_mode=\"windowed\"\n\n[input]\n\nmouse_sensitivity=1.5\n";

        var loaded = SettingsFile.Parse(older);

        Assert.False(loaded.ReducedMotion);
        Assert.Equal("fr", loaded.Locale);
        Assert.Equal(1.5f, loaded.MouseSensitivity);
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("True", true)]
    [InlineData("\"true\"", true)]
    [InlineData("false", false)]
    [InlineData("yes please", false)]
    [InlineData("", false)]
    public void Reduced_motion_reads_true_and_takes_anything_else_as_off(string written, bool expected)
    {
        Assert.Equal(expected, SettingsFile.Parse($"[accessibility]\nreduced_motion={written}\n").ReducedMotion);
    }

    [Fact]
    public void A_write_replaces_the_file_and_one_that_fails_leaves_it_whole()
    {
        var directory = Directory.CreateTempSubdirectory("concessionaire-settings-").FullName;
        try
        {
            var path = Path.Combine(directory, "settings.cfg");
            SettingsFile.Write(path, GameSettings.Defaults.WithLocale("fr"));
            var kept = GameSettings.Defaults.WithLocale("ar_EG").WithReducedMotion(true);
            SettingsFile.Write(path, kept);
            Assert.Equal(kept, SettingsFile.Parse(File.ReadAllText(path)));
            Assert.Equal([path], Directory.GetFiles(directory));

            // Nothing can be written where the temporary file goes, as on a full disk.
            Directory.CreateDirectory(path + ".tmp");
            Assert.ThrowsAny<Exception>(() => SettingsFile.Write(path, GameSettings.Defaults));

            Assert.Equal(kept, SettingsFile.Parse(File.ReadAllText(path)));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Bad_bus_value_falls_back_to_default()
    {
        var loaded = SettingsFile.Parse("[audio]\nmusic_volume=\"loud\"\n");

        Assert.Equal(0.7f, loaded.MusicVolume);
    }
}
