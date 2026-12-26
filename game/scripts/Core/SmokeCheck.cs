using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Diagnostics;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Voice;
using Concessionaire.Game.Audio;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Prologue;
using Godot;

namespace Concessionaire.Game.Core;

/// <summary>
/// Release smoke check (autoload <c>Smoke</c>). Does nothing unless the user arguments contain
/// <c>--smoke</c>, e.g. <c>ConcessionairesCrime.console.exe --headless -- --smoke</c>. It works in
/// release builds: after <c>--smoke-frames=N</c> frames (default 60) it checks that the main menu
/// loaded and that the autoloads, audio buses, translations, fonts, case template, agents' files and model
/// setup are usable, records the renderer in use, prints the <see cref="SmokeReport"/> and quits with its exit code. If the run has not
/// finished after <see cref="WatchdogSeconds"/> seconds it prints <c>SMOKE FAIL</c> and quits with 1.
/// </summary>
public partial class SmokeCheck : Node
{
    public const int DefaultFrames = 60;

    /// <summary>Real seconds after which a smoke run that has not finished fails.</summary>
    public const double WatchdogSeconds = 90;

    private static readonly string[] RequiredAutoloads = ["Settings", "AudioMix", "Fader"];
    private static readonly string[] OptionalAutoloads = ["Cases"];
    private static readonly string[] RequiredBuses = ["Music", "Ambience", "Voice", "SFX", "Murmur", "Room", "Party"];
    private static readonly string[] LocaleCodes = [.. Locales.All.Select(l => l.Code)];
    private static readonly string[] FontExtensions = [".ttf", ".otf", ".woff", ".woff2"];

    private const string MenuKey = "ui.menu.campaign";
    private const string FontRoot = "res://fonts";
    private const string VoiceManifestPath = "res://audio/voice/manifest.json";

    public override async void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        if (!args.Contains("--smoke"))
        {
            QueueFree();
            return;
        }

        ProcessMode = ProcessModeEnum.Always;
        GetTree().CreateTimer(WatchdogSeconds, processAlways: true, ignoreTimeScale: true).Timeout += () =>
        {
            GD.Print($"SMOKE FAIL\n  FAIL watchdog: no result after {WatchdogSeconds} s");
            GetTree().Quit(1);
        };

        var frames = ReadFrames(args);
        for (var i = 0; i < frames; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        var report = new SmokeReport();
        Run(report, CheckMainMenu);
        Run(report, CheckAutoloads);
        Run(report, CheckBuses);
        Run(report, CheckTranslations);
        Run(report, CheckFonts);
        Run(report, CheckCaseTemplate);
        Run(report, CheckRoomMix);
        Run(report, CheckCampaignAgents);
        Run(report, CheckPrologueAgents);
        Run(report, CheckModel);
        Run(report, CheckVoiceManifest);
        Run(report, CheckRenderer);

        GD.Print(report.Format());
        GetTree().Quit(report.ExitCode);
    }

    private static int ReadFrames(string[] args)
    {
        const string prefix = "--smoke-frames=";
        var value = Array.Find(args, a => a.StartsWith(prefix, StringComparison.Ordinal));
        return value is not null
            && int.TryParse(value.AsSpan(prefix.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)
            && n > 0
            ? n
            : DefaultFrames;
    }

    private static void Run(SmokeReport report, Action<SmokeReport> check)
    {
        try
        {
            check(report);
        }
        catch (Exception exception)
        {
            report.Fail(check.Method.Name, $"{exception.GetType().Name}: {exception.Message}");
        }
    }

    private void CheckMainMenu(SmokeReport report)
    {
        var expected = ProjectSettings.GetSetting("application/run/main_scene").AsString();
        var actual = GetTree().CurrentScene?.SceneFilePath ?? string.Empty;
        if (actual.Length > 0 && actual == expected)
        {
            report.Pass("main menu", actual);
        }
        else
        {
            report.Fail("main menu", $"expected {expected}, current scene is '{actual}'");
        }
    }

    private void CheckAutoloads(SmokeReport report)
    {
        var root = GetTree().Root;
        foreach (var name in RequiredAutoloads)
        {
            if (root.GetNodeOrNull(name) is null)
            {
                report.Fail($"autoload {name}", "missing");
            }
            else
            {
                report.Pass($"autoload {name}");
            }
        }

        foreach (var name in OptionalAutoloads)
        {
            if (!ProjectSettings.HasSetting($"autoload/{name}"))
            {
                report.Pass($"autoload {name}", "not declared in this build");
            }
            else if (root.GetNodeOrNull(name) is null)
            {
                report.Fail($"autoload {name}", "declared but missing");
            }
            else
            {
                report.Pass($"autoload {name}");
            }
        }
    }

    private static void CheckBuses(SmokeReport report)
    {
        var missing = RequiredBuses.Where(bus => AudioServer.GetBusIndex(bus) < 0).ToList();
        if (missing.Count == 0)
        {
            report.Pass("audio buses", string.Join(", ", RequiredBuses));
        }
        else
        {
            report.Fail("audio buses", "missing " + string.Join(", ", missing));
        }
    }

    private static void CheckTranslations(SmokeReport report)
    {
        var texts = new List<string>();
        foreach (var locale in LocaleCodes)
        {
            var text = TranslationServer.FindTranslations(locale, true)
                .Select(translation => translation.GetMessage(MenuKey).ToString())
                .FirstOrDefault(message => message.Length > 0) ?? string.Empty;
            if (text.Length == 0 || text == MenuKey)
            {
                report.Fail("translations", $"{MenuKey} has no {locale} text");
                return;
            }

            texts.Add(text);
        }

        if (texts.Distinct(StringComparer.Ordinal).Count() == texts.Count)
        {
            report.Pass("translations", $"{MenuKey} differs in {string.Join(", ", LocaleCodes)}");
        }
        else
        {
            report.Fail("translations", $"{MenuKey} is the same in two locales: {string.Join(" | ", texts)}");
        }
    }

    private static void CheckFonts(SmokeReport report)
    {
        var fonts = new List<string>();
        CollectFonts(FontRoot, fonts);
        if (fonts.Count == 0)
        {
            report.Fail("fonts", $"no fonts under {FontRoot}");
            return;
        }

        var failed = fonts.Where(path => ResourceLoader.Load<FontFile>(path) is null).ToList();
        if (failed.Count == 0)
        {
            report.Pass("fonts", $"{fonts.Count} loaded");
        }
        else
        {
            report.Fail("fonts", "could not load " + string.Join(", ", failed));
        }
    }

    private static void CollectFonts(string directory, List<string> fonts)
    {
        foreach (var entry in ResourceLoader.ListDirectory(directory))
        {
            var path = $"{directory}/{entry.TrimEnd('/')}";
            if (entry.EndsWith('/'))
            {
                CollectFonts(path, fonts);
            }
            else if (FontExtensions.Any(ext => entry.EndsWith(ext, StringComparison.OrdinalIgnoreCase)))
            {
                fonts.Add(path);
            }
        }
    }

    private static void CheckCaseTemplate(SmokeReport report)
    {
        var json = ReadText(CampaignContent.TemplatePath);
        if (json is null)
        {
            report.Fail("case template", $"could not open {CampaignContent.TemplatePath}");
            return;
        }

        var problems = CaseTemplateValidator.Validate(CaseJson.DeserializeTemplate(json));
        if (problems.Count == 0)
        {
            report.Pass("case template");
        }
        else
        {
            report.Fail("case template", string.Join("; ", problems.Select(p => $"{p.Code} at {p.Path}")));
        }
    }

    private static void CheckRoomMix(SmokeReport report)
    {
        if (ReadText(RoomMix.Path) is not { } json)
        {
            report.Fail("room mix", $"could not open {RoomMix.Path}");
            return;
        }

        RoomMix.Parse(json);
        report.Pass("room mix");
    }

    /// <summary>The Campaign does not open a case without these.</summary>
    private static void CheckCampaignAgents(SmokeReport report)
    {
        var content = InvestigationScene.LoadContent();
        report.Pass("campaign agents", $"{string.Join(", ", content.Profiles.Keys)} at {content.Setting.LocationName}");
    }

    /// <summary>Without these the prologue plays, but its agents only have their written lines.</summary>
    private static void CheckPrologueAgents(SmokeReport report)
    {
        var problems = new List<string>();
        var content = PrologueScene.LoadContent(PrologueScene.ContentPath);
        var agents = PrologueScene.LoadAgents(content, problems.Add);
        if (agents is not null && problems.Count == 0)
        {
            report.Pass("prologue agents", $"{string.Join(", ", agents.Profiles.Keys)} at {agents.Setting.LocationName}");
        }
        else
        {
            report.Fail("prologue agents", string.Join("; ", problems));
        }
    }

    private static void CheckModel(SmokeReport report)
    {
        var (_, description) = AgentModels.Create();
        report.Pass("model", description);
    }

    private static void CheckVoiceManifest(SmokeReport report)
    {
        if (!FileAccess.FileExists(VoiceManifestPath))
        {
            report.Pass("voice manifest", "none in this build");
            return;
        }

        var manifest = VoiceManifest.Parse(ReadText(VoiceManifestPath) ?? string.Empty);
        foreach (var clip in manifest.Clips)
        {
            var path = VoicePlayer.Folder + clip.File;
            if (!ResourceLoader.Exists(path) || GD.Load<AudioStream>(path) is not { } stream)
            {
                report.Fail("voice manifest", $"{path} is not in this build");
                return;
            }

            if (Math.Abs(stream.GetLength() - clip.Seconds) > 0.05)
            {
                report.Fail("voice manifest", $"{path} is {stream.GetLength():0.00} s, not {clip.Seconds:0.00} s");
                return;
            }
        }

        report.Pass("voice manifest", $"{manifest.Clips.Count} clips");
    }

    // Always passes: it records which renderer the run got, so a Vulkan-less machine shows its fallback.
    private static void CheckRenderer(SmokeReport report)
    {
        var configured = ProjectSettings.GetSetting("rendering/renderer/rendering_method", "forward_plus").AsString();
        report.Pass("renderer", RendererInfo.Describe(
            configured,
            RenderingServer.GetCurrentRenderingMethod(),
            RenderingServer.GetCurrentRenderingDriverName(),
            RenderingServer.GetVideoAdapterName()));
    }

    private static string? ReadText(string path)
    {
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        return file?.GetAsText();
    }
}
