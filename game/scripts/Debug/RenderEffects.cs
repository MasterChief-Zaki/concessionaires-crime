#if DEBUG
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>The rendering effects a debug build can switch off one at a time, to see what each costs.</summary>
public enum RenderEffect
{
    Ssr,
    Ssao,
    Sdfgi,
    Fog,
    Glow,
    Film,
    Shadows,
}

/// <summary>
/// TEST TOOL, not gameplay (debug builds only; compiled out of release exports): switches the current scene's
/// rendering effects on and off at run time, and measures what each one costs. Effects live on the world's
/// <see cref="Godot.Environment"/> (SSR, SSAO, SDFGI, volumetric fog, glow), on the <c>FilmFinish</c> canvas layer,
/// and on every light that casts shadows. Changes are made to the loaded resources for this run only; nothing is saved.
/// </summary>
public static class RenderEffects
{
    private static readonly HashSet<ulong> ShadowedLights = [];
    private static bool _shadowsOff;

    public static IReadOnlyList<RenderEffect> All { get; } = Enum.GetValues<RenderEffect>();

    public static string Label(RenderEffect effect) => effect switch
    {
        RenderEffect.Ssr => "SSR",
        RenderEffect.Ssao => "SSAO",
        RenderEffect.Sdfgi => "SDFGI",
        RenderEffect.Fog => "Fog",
        RenderEffect.Glow => "Glow",
        RenderEffect.Film => "Film finish",
        RenderEffect.Shadows => "Shadows",
        _ => effect.ToString(),
    };

    /// <summary>Whether the scene has the effect at all (a scene without a film finish, say, cannot switch it).</summary>
    public static bool Has(Node node, RenderEffect effect) => effect switch
    {
        RenderEffect.Film => Film(node) is not null,
        RenderEffect.Shadows => true,
        _ => Env(node) is not null,
    };

    public static bool IsOn(Node node, RenderEffect effect)
    {
        var env = Env(node);
        return effect switch
        {
            RenderEffect.Ssr => env?.SsrEnabled ?? false,
            RenderEffect.Ssao => env?.SsaoEnabled ?? false,
            RenderEffect.Sdfgi => env?.SdfgiEnabled ?? false,
            RenderEffect.Fog => env?.VolumetricFogEnabled ?? false,
            RenderEffect.Glow => env?.GlowEnabled ?? false,
            RenderEffect.Film => Film(node)?.Visible ?? false,
            RenderEffect.Shadows => !_shadowsOff,
            _ => false,
        };
    }

    public static void Set(Node node, RenderEffect effect, bool on)
    {
        var env = Env(node);
        switch (effect)
        {
            case RenderEffect.Ssr when env is not null:
                env.SsrEnabled = on;
                break;
            case RenderEffect.Ssao when env is not null:
                env.SsaoEnabled = on;
                break;
            case RenderEffect.Sdfgi when env is not null:
                env.SdfgiEnabled = on;
                break;
            case RenderEffect.Fog when env is not null:
                env.VolumetricFogEnabled = on;
                break;
            case RenderEffect.Glow when env is not null:
                env.GlowEnabled = on;
                break;
            case RenderEffect.Film when Film(node) is { } film:
                film.Visible = on;
                break;
            case RenderEffect.Shadows:
                SetShadows(node, on);
                break;
            default:
                break;
        }
    }

    public static void Toggle(Node node, RenderEffect effect) => Set(node, effect, !IsOn(node, effect));

    /// <summary>A new scene brings its own lights: forget which ones were switched off in the last.</summary>
    public static void ForgetScene()
    {
        ShadowedLights.Clear();
        _shadowsOff = false;
    }

    /// <summary>
    /// Measures the GPU and CPU render time with every effect on, then with each effect off in turn (each one
    /// switched back on before the next), over <paramref name="seconds"/> per sample after a settle. Logs a table
    /// (<c>[perf]</c> lines) and returns it. The effects the scene has are restored as they were.
    /// </summary>
    public static async Task<string> MeasureCosts(Node node, double seconds = 3.0, double settle = 1.5)
    {
        var viewport = node.GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(viewport, true);
        var start = All.Where(e => Has(node, e)).ToDictionary(e => e, e => IsOn(node, e));
        await Wait(node, settle);
        var (gpu, cpu, fps) = await Sample(node, viewport, seconds);
        var table = new StringBuilder();
        table.AppendLine(CultureInfo.InvariantCulture, $"[perf] all on: gpu {gpu:0.00} ms, cpu {cpu:0.00} ms, {fps:0.0} fps");
        foreach (var (effect, wasOn) in start)
        {
            if (!wasOn)
            {
                table.AppendLine(CultureInfo.InvariantCulture, $"[perf] {Label(effect)}: already off");
                continue;
            }

            Set(node, effect, false);
            await Wait(node, settle);
            var (g, c, f) = await Sample(node, viewport, seconds);
            Set(node, effect, true);
            await Wait(node, settle);
            table.AppendLine(CultureInfo.InvariantCulture,
                $"[perf] {Label(effect)} off: gpu {g:0.00} ms (saves {gpu - g:0.00}), cpu {c:0.00} ms (saves {cpu - c:0.00}), {f:0.0} fps");
        }

        var text = table.ToString().TrimEnd();
        GD.Print(text);
        return text;
    }

    /// <summary>
    /// Run-only rendering overrides for comparison captures: <c>--tonemap=aces|agx|filmic</c>, <c>--exposure=</c>,
    /// <c>--white=</c> (the white point of whichever tonemapper is in use), <c>--agx-contrast=</c>, <c>--ssaa=off|fxaa|smaa</c>,
    /// <c>--msaa=0|2|4|8</c> and <c>--fog-size=N</c> (the volumetric fog's froxel grid, N x N x N). Applied to the
    /// current scene's environment; logs what it applied.
    /// </summary>
    public static void ApplyOverrides(Node node, IReadOnlyDictionary<string, string> args)
    {
        var viewport = node.GetViewport();
        var applied = new List<string>();
        if (args.TryGetValue("ssaa", out var ssaa))
        {
            viewport.ScreenSpaceAA = ssaa switch
            {
                "smaa" => Viewport.ScreenSpaceAAEnum.Smaa,
                "fxaa" => Viewport.ScreenSpaceAAEnum.Fxaa,
                _ => Viewport.ScreenSpaceAAEnum.Disabled,
            };
            applied.Add($"ssaa={viewport.ScreenSpaceAA}");
        }

        if (args.TryGetValue("msaa", out var msaa))
        {
            viewport.Msaa3D = msaa switch
            {
                "2" => Viewport.Msaa.Msaa2X,
                "4" => Viewport.Msaa.Msaa4X,
                "8" => Viewport.Msaa.Msaa8X,
                _ => Viewport.Msaa.Disabled,
            };
            applied.Add($"msaa={viewport.Msaa3D}");
        }

        if (args.TryGetValue("fog-size", out var fog) && int.TryParse(fog, NumberStyles.Integer, CultureInfo.InvariantCulture, out var size))
        {
            RenderingServer.EnvironmentSetVolumetricFogVolumeSize(size, size);
            applied.Add($"fog-size={size}");
        }

        if (Env(node) is { } env)
        {
            if (args.TryGetValue("tonemap", out var mode))
            {
                env.TonemapMode = mode switch
                {
                    "agx" => Godot.Environment.ToneMapper.Agx,
                    "filmic" => Godot.Environment.ToneMapper.Filmic,
                    "linear" => Godot.Environment.ToneMapper.Linear,
                    _ => Godot.Environment.ToneMapper.Aces,
                };
                applied.Add($"tonemap={env.TonemapMode}");
            }

            if (Number(args, "exposure") is { } exposure)
            {
                env.TonemapExposure = exposure;
                applied.Add($"exposure={exposure}");
            }

            if (Number(args, "white") is { } white)
            {
                if (env.TonemapMode == Godot.Environment.ToneMapper.Agx)
                {
                    env.TonemapAgxWhite = white;
                }
                else
                {
                    env.TonemapWhite = white;
                }

                applied.Add($"white={white}");
            }

            if (Number(args, "agx-contrast") is { } contrast)
            {
                env.TonemapAgxContrast = contrast;
                applied.Add($"agx-contrast={contrast}");
            }
        }

        if (applied.Count > 0)
        {
            GD.Print($"[perf] overrides: {string.Join(", ", applied)}");
        }
    }

    private static float? Number(IReadOnlyDictionary<string, string> args, string key) =>
        args.TryGetValue(key, out var text) && float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

    private static async Task<(double Gpu, double Cpu, double Fps)> Sample(Node node, Rid viewport, double seconds)
    {
        double gpu = 0, cpu = 0;
        var frames = 0;
        var startUsec = Time.GetTicksUsec();
        while ((Time.GetTicksUsec() - startUsec) / 1_000_000.0 < seconds)
        {
            await node.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            gpu += RenderingServer.ViewportGetMeasuredRenderTimeGpu(viewport);
            cpu += RenderingServer.ViewportGetMeasuredRenderTimeCpu(viewport);
            frames++;
        }

        var elapsed = (Time.GetTicksUsec() - startUsec) / 1_000_000.0;
        return frames == 0 ? (0, 0, 0) : (gpu / frames, cpu / frames, frames / elapsed);
    }

    private static async Task Wait(Node node, double seconds) =>
        await node.ToSignal(node.GetTree().CreateTimer(seconds, processAlways: true), SceneTreeTimer.SignalName.Timeout);

    private static Godot.Environment? Env(Node node) => node.GetViewport()?.FindWorld3D()?.Environment;

    private static CanvasLayer? Film(Node node) =>
        node.GetTree().Root.FindChild("FilmFinish", recursive: true, owned: false) as CanvasLayer;

    private static void SetShadows(Node node, bool on)
    {
        var lights = node.GetTree().Root.FindChildren("*", nameof(Light3D), recursive: true, owned: false).OfType<Light3D>();
        if (!on && !_shadowsOff)
        {
            ShadowedLights.Clear();
            foreach (var light in lights.Where(l => l.ShadowEnabled))
            {
                ShadowedLights.Add(light.GetInstanceId());
                light.ShadowEnabled = false;
            }

            _shadowsOff = true;
        }
        else if (on && _shadowsOff)
        {
            foreach (var light in lights.Where(l => ShadowedLights.Contains(l.GetInstanceId())))
            {
                light.ShadowEnabled = true;
            }

            ShadowedLights.Clear();
            _shadowsOff = false;
        }
    }
}
#endif
