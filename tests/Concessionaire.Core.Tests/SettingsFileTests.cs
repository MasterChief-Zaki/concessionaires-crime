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
            .WithMouseSensitivity(2.25f);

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
        Assert.Contains("[video]\n\nwindow_mode=\"fullscreen\"\n", text, System.StringComparison.Ordinal);
        Assert.Contains("[input]\n\nmouse_sensitivity=1.0\n", text, System.StringComparison.Ordinal);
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
}
