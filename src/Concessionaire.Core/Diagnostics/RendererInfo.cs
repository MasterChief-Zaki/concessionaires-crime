using System;

namespace Concessionaire.Core.Diagnostics;

/// <summary>
/// Describes the renderer a run ended up on, for the smoke report and the log. Godot falls back from
/// Forward+ (Vulkan) to the Compatibility renderer (OpenGL 3) when Vulkan is missing; that fallback
/// keeps the game playable but drops SDFGI, volumetric fog and screen-space reflections, so it is named.
/// </summary>
public static class RendererInfo
{
    public const string Compatibility = "gl_compatibility";

    /// <summary>True when the run uses the Compatibility renderer although the project asks for another.</summary>
    public static bool IsFallback(string configuredMethod, string currentMethod) =>
        string.Equals(currentMethod, Compatibility, StringComparison.Ordinal)
        && !string.IsNullOrEmpty(configuredMethod)
        && !string.Equals(configuredMethod, Compatibility, StringComparison.Ordinal);

    /// <summary>For example "forward_plus, vulkan, AMD Radeon RX 6600" or, after a fallback, "gl_compatibility, opengl3, llvmpipe (fallback from forward_plus: no SDFGI, fog or SSR)".</summary>
    public static string Describe(string configuredMethod, string currentMethod, string driver, string adapter)
    {
        var text = $"{Named(currentMethod)}, {Named(driver)}";
        if (!string.IsNullOrWhiteSpace(adapter))
        {
            text += ", " + adapter.Trim();
        }

        return IsFallback(configuredMethod, currentMethod)
            ? $"{text} (fallback from {configuredMethod}: no SDFGI, fog or SSR)"
            : text;
    }

    private static string Named(string value) => string.IsNullOrWhiteSpace(value) ? "unknown" : value.Trim();
}
