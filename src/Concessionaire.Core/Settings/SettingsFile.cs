using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Concessionaire.Core.Settings;

/// <summary>
/// Reads and writes <see cref="GameSettings"/> as an INI file that Godot's ConfigFile can also open
/// (<c>user://settings.cfg</c>). Unknown keys are ignored and bad values fall back to defaults,
/// so a hand-edited or older file never stops the game from starting.
/// </summary>
public static class SettingsFile
{
    private const string GeneralSection = "general";
    private const string AudioSection = "audio";
    private const string VideoSection = "video";
    private const string InputSection = "input";
    private const string AccessibilitySection = "accessibility";

    private static readonly (VolumeBus Bus, string Key)[] BusKeys =
    [
        (VolumeBus.Music, "music_volume"),
        (VolumeBus.Ambience, "ambience_volume"),
        (VolumeBus.Voice, "voice_volume"),
        (VolumeBus.Sfx, "sfx_volume"),
    ];

    public static string Serialize(GameSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var sb = new StringBuilder();
        AppendSection(sb, GeneralSection, ("locale", Quote(settings.Locale)));
        AppendSection(
            sb,
            AudioSection,
            ("master_volume", Number(settings.MasterVolume)),
            ("music_volume", Number(settings.MusicVolume)),
            ("ambience_volume", Number(settings.AmbienceVolume)),
            ("voice_volume", Number(settings.VoiceVolume)),
            ("sfx_volume", Number(settings.SfxVolume)));
        AppendSection(sb, VideoSection, ("window_mode", Quote(ToToken(settings.WindowMode))), ("window_view", Quote(settings.WindowView == WindowView.Simple ? "simple" : "full")));
        AppendSection(sb, InputSection, ("mouse_sensitivity", Number(settings.MouseSensitivity)));
        AppendSection(sb, AccessibilitySection, ("reduced_motion", settings.ReducedMotion ? "true" : "false"));
        return sb.ToString();
    }

    /// <summary>
    /// Writes the settings to <paramref name="path"/>, whole or not at all: to a temporary file beside it, which then
    /// replaces it, so a full disk or a crash part way leaves the settings that were there.
    /// </summary>
    public static void Write(string path, GameSettings settings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var temp = path + ".tmp";
        File.WriteAllText(temp, Serialize(settings));
        File.Move(temp, path, overwrite: true);
    }

    public static GameSettings Parse(string? text)
    {
        var settings = GameSettings.Defaults;
        if (string.IsNullOrWhiteSpace(text))
        {
            return settings;
        }

        var values = ReadIni(text);
        if (values.TryGetValue((GeneralSection, "locale"), out var locale))
        {
            settings = settings.WithLocale(Unquote(locale));
        }

        if (values.TryGetValue((AudioSection, "master_volume"), out var volume) && TryNumber(volume, out var v))
        {
            settings = settings.WithMasterVolume(v);
        }

        foreach (var (bus, key) in BusKeys)
        {
            if (values.TryGetValue((AudioSection, key), out var raw) && TryNumber(raw, out var level))
            {
                settings = settings.WithVolume(bus, level);
            }
        }

        if (values.TryGetValue((VideoSection, "window_mode"), out var mode) && TryWindowMode(Unquote(mode), out var m))
        {
            settings = settings.WithWindowMode(m);
        }

        if (values.TryGetValue((VideoSection, "window_view"), out var view) && Enum.TryParse<WindowView>(Unquote(view), ignoreCase: true, out var w))
        {
            settings = settings.WithWindowView(w);
        }

        if (values.TryGetValue((InputSection, "mouse_sensitivity"), out var sens) && TryNumber(sens, out var s))
        {
            settings = settings.WithMouseSensitivity(s);
        }

        if (values.TryGetValue((AccessibilitySection, "reduced_motion"), out var reduced) && bool.TryParse(Unquote(reduced), out var r))
        {
            settings = settings.WithReducedMotion(r);
        }

        return settings;
    }

    private static Dictionary<(string Section, string Key), string> ReadIni(string text)
    {
        var result = new Dictionary<(string, string), string>();
        var section = string.Empty;
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } raw)
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == ';' || line[0] == '#')
            {
                continue;
            }

            if (line[0] == '[' && line[^1] == ']')
            {
                section = line[1..^1].Trim();
                continue;
            }

            var eq = line.IndexOf('=', StringComparison.Ordinal);
            if (eq <= 0)
            {
                continue;
            }

            result[(section, line[..eq].Trim())] = line[(eq + 1)..].Trim();
        }

        return result;
    }

    private static void AppendSection(StringBuilder sb, string name, params (string Key, string Value)[] entries)
    {
        if (sb.Length > 0)
        {
            sb.Append('\n');
        }

        sb.Append('[').Append(name).Append("]\n\n");
        foreach (var (key, value) in entries)
        {
            sb.Append(key).Append('=').Append(value).Append('\n');
        }
    }

    private static string Quote(string value) => "\"" + value.Replace("\"", string.Empty, StringComparison.Ordinal) + "\"";

    private static string Unquote(string value) =>
        value.Length >= 2 && value[0] == '"' && value[^1] == '"' ? value[1..^1] : value;

    private static string Number(float value) => value.ToString("0.0###", CultureInfo.InvariantCulture);

    private static bool TryNumber(string text, out float value) =>
        float.TryParse(Unquote(text), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    private static string ToToken(WindowMode mode) => mode switch
    {
        WindowMode.Windowed => "windowed",
        _ => "fullscreen",
    };

    private static bool TryWindowMode(string token, out WindowMode mode)
    {
        switch (token.Trim().ToUpperInvariant())
        {
            case "WINDOWED":
                mode = WindowMode.Windowed;
                return true;
            case "FULLSCREEN":
                mode = WindowMode.Fullscreen;
                return true;
            default:
                mode = GameSettings.Defaults.WindowMode;
                return false;
        }
    }
}
