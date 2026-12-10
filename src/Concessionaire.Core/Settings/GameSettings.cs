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

    public WindowMode WindowMode { get; private init; } = WindowMode.Fullscreen;

    /// <summary>Multiplier applied to mouse look; 1 is the designed speed.</summary>
    public float MouseSensitivity { get; private init; } = 1f;

    public GameSettings WithLocale(string locale) =>
        this with { Locale = Locales.Resolve(locale).Code };

    public GameSettings WithMasterVolume(float volume) =>
        this with { MasterVolume = ClampFinite(volume, MinVolume, MaxVolume, Defaults.MasterVolume) };

    public GameSettings WithWindowMode(WindowMode mode) =>
        this with { WindowMode = Enum.IsDefined(mode) ? mode : Defaults.WindowMode };

    public GameSettings WithMouseSensitivity(float sensitivity) =>
        this with
        {
            MouseSensitivity = ClampFinite(sensitivity, MinMouseSensitivity, MaxMouseSensitivity, Defaults.MouseSensitivity),
        };

    private static float ClampFinite(float value, float min, float max, float fallback) =>
        float.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;
}
