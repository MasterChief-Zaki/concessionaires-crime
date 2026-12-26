using System;
using Concessionaire.Core.Localization;

namespace Concessionaire.Core.Settings;

/// <summary>
/// Player-facing settings. Immutable; use the <c>With*</c> methods to change a value.
/// Every value is clamped or validated on the way in, so an instance is always usable.
/// </summary>
public sealed record GameSettings
{
    public const float MinVolume = 0f;
    public const float MaxVolume = 1f;
    public const float MinMouseSensitivity = 0.1f;
    public const float MaxMouseSensitivity = 3f;

    public static GameSettings Defaults { get; } = new();

    public string Locale { get; private init; } = Locales.Default.Code;

    /// <summary>Linear master volume, 0 (silent) to 1 (full).</summary>
    public float MasterVolume { get; private init; } = 0.8f;

    /// <summary>Linear music volume, 0 to 1 (before the master slider).</summary>
    public float MusicVolume { get; private init; } = 0.7f;

    /// <summary>Linear ambience volume, 0 to 1.</summary>
    public float AmbienceVolume { get; private init; } = 0.8f;

    /// <summary>Linear voice volume, 0 to 1.</summary>
    public float VoiceVolume { get; private init; } = 1f;

    /// <summary>Linear sound-effects volume, 0 to 1.</summary>
    public float SfxVolume { get; private init; } = 0.8f;

    public WindowMode WindowMode { get; private init; } = WindowMode.Fullscreen;

    /// <summary>How much of the outside is drawn behind the windows.</summary>
    public WindowView WindowView { get; private init; } = WindowView.Full;

    /// <summary>Multiplier applied to mouse look; 1 is the designed speed.</summary>
    public float MouseSensitivity { get; private init; } = 1f;

    /// <summary>Whether the interface and the camera cut or fade instead of moving.</summary>
    public bool ReducedMotion { get; private init; }

    public GameSettings WithLocale(string locale) =>
        this with { Locale = Locales.Resolve(locale).Code };

    public GameSettings WithMasterVolume(float volume) =>
        this with { MasterVolume = ClampFinite(volume, MinVolume, MaxVolume, Defaults.MasterVolume) };

    public float Volume(VolumeBus bus) => bus switch
    {
        VolumeBus.Music => MusicVolume,
        VolumeBus.Ambience => AmbienceVolume,
        VolumeBus.Voice => VoiceVolume,
        VolumeBus.Sfx => SfxVolume,
        _ => throw new ArgumentOutOfRangeException(nameof(bus), bus, "Unknown volume bus."),
    };

    /// <summary>Sets one bus's volume, clamped to 0-1; a non-finite value becomes that bus's default.</summary>
    public GameSettings WithVolume(VolumeBus bus, float volume)
    {
        var value = ClampFinite(volume, MinVolume, MaxVolume, Defaults.Volume(bus));
        return bus switch
        {
            VolumeBus.Music => this with { MusicVolume = value },
            VolumeBus.Ambience => this with { AmbienceVolume = value },
            VolumeBus.Voice => this with { VoiceVolume = value },
            VolumeBus.Sfx => this with { SfxVolume = value },
            _ => throw new ArgumentOutOfRangeException(nameof(bus), bus, "Unknown volume bus."),
        };
    }

    public GameSettings WithWindowMode(WindowMode mode) =>
        this with { WindowMode = Enum.IsDefined(mode) ? mode : Defaults.WindowMode };

    public GameSettings WithWindowView(WindowView view) =>
        this with { WindowView = Enum.IsDefined(view) ? view : Defaults.WindowView };

    public GameSettings WithMouseSensitivity(float sensitivity) =>
        this with
        {
            MouseSensitivity = ClampFinite(sensitivity, MinMouseSensitivity, MaxMouseSensitivity, Defaults.MouseSensitivity),
        };

    public GameSettings WithReducedMotion(bool reduced) => this with { ReducedMotion = reduced };

    private static float ClampFinite(float value, float min, float max, float fallback) =>
        float.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;
}
