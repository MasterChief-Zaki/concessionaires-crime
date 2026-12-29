using System.Collections.Generic;
using Concessionaire.Core.Settings;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Prologue;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// Debug capture path. Does nothing unless the game is started with user arguments, e.g.
/// <c>godot --path game -- --shot=C:/tmp/menu.png --locale=ar_EG --size=1920x1080 --panel=options</c>.
/// Waits for the scene to settle, saves the viewport to PNG and quits. Settings are applied
/// for the run only and never written to disk. <c>--stage=2</c> shows the UI as it decays in
/// Act II (or 3); <c>--settle=0.09</c> captures that many seconds after the last input,
/// e.g. part way through a brush wipe. <c>--fill="topic|name"</c> fills the topic screen's lines.
/// <c>--fps</c> measures the frame rate before the capture, uncapped; <c>--effect-costs</c> (debug builds) then measures
/// what each rendering effect costs, switching them off one at a time (<c>RenderEffects</c>); <c>--scale=1.3333</c> renders the 3D
/// at that multiple of the window (2560x1440 from 1920x1080), as the villa walkthrough does.
/// <c>--views="name:x,y,z,yaw,pitch;..."</c> looks through a free camera at each place in turn and saves <c>SHOT_name.png</c>
/// for each (with <c>--fps</c>, measuring each view first), for checking a scene from fixed viewpoints.
/// <para>
/// <c>--test-drive --shots=DIR --scene=res://scenes/prologue/prologue.tscn</c> (debug builds
/// only) applies the same run-only settings, opens the prologue and hands it to the
/// <see cref="PrologueTestDriver"/> test tool, which plays it through the hall, the discovery and
/// the hand-off with simulated input and saves its own captures. With <c>--scene=res://scenes/investigation/investigation.tscn</c>
/// and <c>--case=FILE</c> or <c>--tutorial</c> it hands the run to the <see cref="InvestigationTestDriver"/> instead, which plays
/// the whole case through the real panels. <c>--scene=</c> the discovery
/// scene starts at the top of the stair instead. <c>--timescale=3</c> runs the game that much faster.
/// </para>
/// <para>
/// <c>--demo=SEGMENT</c> (debug builds only) applies the same run-only settings and hands the run to the
/// <see cref="DemoReelDriver"/>, which plays one segment of the demo reel at a human pace for recording.
/// </para>
/// <para>
/// <c>--flow-drive=PART,PART --shots=DIR</c> (debug builds only) hands the run to the <see cref="FlowTestDriver"/>, which
/// plays the order of a run from the menu: the prologue and the ways to skip it, what to learn, the case.
/// </para>
/// <para>
/// <c>--language-check=PART --from=en_GB --to=ar_EG</c> (debug builds only) hands the run to the <see cref="LanguageCheck"/>,
/// which changes the language in the middle of that part of the game and lists what does not follow.
/// </para>
/// <para>
/// <c>--closing-drive=PLAY,PLAY --shots=DIR</c> (debug builds only) hands the run to the <see cref="ClosingDrive"/>, which
/// plays the way from the accusation to the menu.
/// </para>
/// <para>
/// Any of these runs also gets a <see cref="DriveMouseGuard"/>, which keeps the real mouse out of it.
/// </para>
/// </summary>
public partial class ScreenshotRunner : Node
{
    public override async void _Ready()
    {
        var args = ParseArgs(OS.GetCmdlineUserArgs());
        var hasShot = args.TryGetValue("shot", out var path);
        var testDrive = OS.IsDebugBuild() && args.ContainsKey("test-drive") && args.TryGetValue("shots", out var shots) && shots.Length > 0;
        var demo = OS.IsDebugBuild() && args.TryGetValue("demo", out var segment) && segment.Length > 0;
        var flow = OS.IsDebugBuild() && args.ContainsKey("flow-drive") && args.ContainsKey("shots");
        var language = OS.IsDebugBuild() && args.TryGetValue("language-check", out var part) && part.Length > 0;
        var closing = OS.IsDebugBuild() && args.ContainsKey("closing-drive") && args.ContainsKey("shots");
        if (!hasShot && !testDrive && !demo && !flow && !language && !closing)
        {
            QueueFree();
            return;
        }

        // Whoever is at the PC keeps their mouse: it must not hover, click or look in the run.
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new DriveMouseGuard());

        var settings = SettingsService.Instance;
        settings.PersistChanges = false;
        settings.Update(s =>
        {
            var next = s.WithWindowMode(WindowMode.Windowed);
            return args.TryGetValue("locale", out var locale) ? next.WithLocale(locale) : next;
        });

        if (args.TryGetValue("stage", out var stage) && int.TryParse(stage, out var act) && act is >= 1 and <= 3)
        {
            UiTheme.SetStage((UiStage)act);
        }

        if (args.TryGetValue("size", out var size) && TryParseSize(size, out var px))
        {
            DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Borderless, true);
            DisplayServer.WindowSetSize(px);
            DisplayServer.WindowSetPosition(Vector2I.Zero);
        }

        if (args.ContainsKey("fps"))
        {
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        }

        // 3D at a multiple of the window, e.g. --scale=1.3333 renders 2560x1440 from 1920x1080.
        if (args.TryGetValue("scale", out var sc) && float.TryParse(sc, System.Globalization.CultureInfo.InvariantCulture, out var scale3d) && scale3d > 0)
        {
            GetViewport().Scaling3DScale = scale3d;
        }

        if (args.TryGetValue("scene", out var scene) && scene.Length > 0)
        {
            Callable.From(() => GetTree().ChangeSceneToFile(scene)).CallDeferred();
        }

        if (args.TryGetValue("timescale", out var ts) && double.TryParse(ts, System.Globalization.CultureInfo.InvariantCulture, out var scale) && scale > 0)
        {
            Engine.TimeScale = scale;
        }

        if (testDrive)
        {
            await StartTestDrive(args["shots"]);
            return;
        }

        if (flow)
        {
            GetTree().Root.CallDeferred(Node.MethodName.AddChild, new FlowTestDriver(args["flow-drive"], args["shots"]));
            return;
        }

        if (language)
        {
            var check = new LanguageCheck(
                args["language-check"], args.GetValueOrDefault("from", "en_GB"), args.GetValueOrDefault("to", "ar_EG"), args.GetValueOrDefault("only"), args.GetValueOrDefault("shots"));
            GetTree().Root.CallDeferred(Node.MethodName.AddChild, check);
            return;
        }

        if (closing)
        {
            GetTree().Root.CallDeferred(Node.MethodName.AddChild, new ClosingDrive(args["closing-drive"], args["shots"]));
            return;
        }

        if (demo)
        {
            var driver = new DemoReelDriver(args["demo"]);
            GetTree().Root.CallDeferred(Node.MethodName.AddChild, driver);
            return;
        }

        var delay = args.TryGetValue("delay", out var d) && double.TryParse(d, System.Globalization.CultureInfo.InvariantCulture, out var secs) ? secs : 6.0;
        await ToSignal(GetTree().CreateTimer(delay), SceneTreeTimer.SignalName.Timeout);

        // A capture of the prologue is of the reception: its opening film is left first.
        if (PrologueScene.Current?.Film is { Running: true } film)
        {
            film.Skip();
            await ToSignal(GetTree().CreateTimer(1.5), SceneTreeTimer.SignalName.Timeout);
        }

        if (args.TryGetValue("hide", out var hide))
        {
            foreach (var name in hide.Split(','))
            {
                if (GetTree().CurrentScene?.FindChild(name, true, false) is Node3D n)
                {
                    n.Visible = false;
                }
            }
        }

        if (args.TryGetValue("focus", out var focus) && int.TryParse(focus, out var index))
        {
            MainMenu.Current?.FocusItem(index);
        }

        // The topic screen's two lines, e.g. --fill="Tides|Hana"; focus moves to Begin.
        if (args.TryGetValue("fill", out var fill))
        {
            var parts = fill.Split('|', 2);
            TopicScreen.Current?.DebugFill(parts[0], parts.Length > 1 ? parts[1] : string.Empty);
        }

        // Simulated input, e.g. --keys=down,down,accept,right (ui_* actions, a quarter second apart).
        if (args.TryGetValue("keys", out var keys))
        {
            var list = keys.Split(',', System.StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < list.Length; i++)
            {
                if (i > 0)
                {
                    await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
                }

                foreach (var pressed in new[] { true, false })
                {
                    Input.ParseInputEvent(new InputEventAction { Action = "ui_" + list[i], Pressed = pressed });
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                }
            }
        }

        if (args.TryGetValue("panel", out var panel))
        {
            MainMenu.Current?.OpenPanelByName(panel);
        }

#if DEBUG
        RenderEffects.ApplyOverrides(this, args);
#endif

        var settle = args.TryGetValue("settle", out var st) && double.TryParse(st, System.Globalization.CultureInfo.InvariantCulture, out var settleSecs) ? settleSecs : 0.8;
        await ToSignal(GetTree().CreateTimer(settle), SceneTreeTimer.SignalName.Timeout);
        if (args.ContainsKey("fps"))
        {
            var start = Time.GetTicksUsec();
            var frames = Engine.GetFramesDrawn();
            await ToSignal(GetTree().CreateTimer(4.0), SceneTreeTimer.SignalName.Timeout);
            var seconds = (Time.GetTicksUsec() - start) / 1_000_000.0;
            var fps = (Engine.GetFramesDrawn() - frames) / seconds;
            GD.Print($"Average {fps:0.0} fps ({1000.0 / fps:0.00} ms) over {seconds:0.0} s, uncapped");
        }

        if (args.TryGetValue("views", out var views))
        {
            // --window-view=compare: every view twice, with the simple outside and with the full one.
            var outsides = args.GetValueOrDefault("window-view") switch
            {
                "compare" => new WindowView[] { WindowView.Simple, WindowView.Full },
                "simple" => [WindowView.Simple],
                _ => [WindowView.Full],
            };
            var failed = false;
            foreach (var outside in outsides)
            {
                settings.Update(s => s.WithWindowView(outside));
                var named = outsides.Length > 1 ? $"{(path!.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase) ? path[..^4] : path)}_{outside}" : path!;
                failed |= !await CaptureViews(named, views, args.ContainsKey("fps"));
            }

            GetTree().Quit(failed ? 1 : 0);
            return;
        }

#if DEBUG
        // --effect-costs: what each rendering effect costs here, switched off one at a time (debug builds only).
        if (OS.IsDebugBuild() && args.ContainsKey("effect-costs"))
        {
            await RenderEffects.MeasureCosts(this);
        }
#endif

        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);

        var image = GetViewport().GetTexture().GetImage();
        var error = image.SavePng(path!);
        GD.Print(error == Error.Ok ? $"Saved {image.GetWidth()}x{image.GetHeight()} capture to {path}" : $"Capture failed: {error}");
        GetTree().Quit(error == Error.Ok ? 0 : 1);
    }

    /// <summary>Saves <c>path_name.png</c> from each of the views (<c>name:x,y,z,yaw,pitch</c>, separated by semicolons).</summary>
    private async System.Threading.Tasks.Task<bool> CaptureViews(string path, string views, bool measure)
    {
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        var stem = path.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase) ? path[..^4] : path;
        var camera = new Camera3D { Fov = 62, Near = 0.05f };
        GetTree().CurrentScene.AddChild(camera);
        var settingsView = SettingsService.Instance.Current.WindowView;
        var failed = false;
        foreach (var view in views.Split(';', System.StringSplitOptions.RemoveEmptyEntries))
        {
            var named = view.Split(':', 2);
            var numbers = named.Length == 2 ? named[1].Split(',') : [];
            var at = new float[5];
            var parsed = numbers.Length == 5;
            for (var i = 0; parsed && i < 5; i++)
            {
                parsed = float.TryParse(numbers[i], System.Globalization.NumberStyles.Float, invariant, out at[i]);
            }

            if (!parsed)
            {
                GD.PushError($"--views: '{view}' is not name:x,y,z,yaw,pitch");
                failed = true;
                continue;
            }

            camera.GlobalPosition = new Vector3(at[0], at[1], at[2]);
            camera.RotationDegrees = new Vector3(at[4], at[3], 0);
            camera.MakeCurrent();
            await ToSignal(GetTree().CreateTimer(2.5), SceneTreeTimer.SignalName.Timeout);
            if (measure)
            {
                var start = Time.GetTicksUsec();
                var frames = Engine.GetFramesDrawn();
                await ToSignal(GetTree().CreateTimer(4.0), SceneTreeTimer.SignalName.Timeout);
                var seconds = (Time.GetTicksUsec() - start) / 1_000_000.0;
                var fps = (Engine.GetFramesDrawn() - frames) / seconds;
                GD.Print($"VIEW {named[0]} ({settingsView}): {fps:0.0} fps ({1000.0 / fps:0.00} ms), "
                    + $"{Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame):0} draws, "
                    + $"{Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame) / 1000:0}k triangles, "
                    + $"{Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed) / 1048576:0} MB");
            }

            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            var error = GetViewport().GetTexture().GetImage().SavePng($"{stem}_{named[0]}.png");
            GD.Print(error == Error.Ok ? $"Saved view {named[0]}" : $"View {named[0]} failed: {error}");
            failed |= error != Error.Ok;
        }

        camera.QueueFree();
        return !failed;
    }

    /// <summary>Waits for the prologue (or the discovery) scene, then starts the test driver on the root, so it follows the run across scenes.</summary>
    private async System.Threading.Tasks.Task StartTestDrive(string shots)
    {
        for (var i = 0; i < 600 && PrologueScene.Current is null && DiscoveryScene.Current is null && InvestigationScene.Current is null; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        if (InvestigationScene.Current is not null)
        {
            GetTree().Root.AddChild(new InvestigationTestDriver(shots));
            return;
        }

        if (PrologueScene.Current is null && DiscoveryScene.Current is null)
        {
            GD.PushError("--test-drive needs --scene=res://scenes/prologue/prologue.tscn (or discovery.tscn, or investigation.tscn with --case= or --tutorial).");
            GetTree().Quit(1);
            return;
        }

        GetTree().Root.AddChild(new PrologueTestDriver(shots));
    }

    private static Dictionary<string, string> ParseArgs(string[] raw)
    {
        var result = new Dictionary<string, string>();
        foreach (var arg in raw)
        {
            if (!arg.StartsWith("--", System.StringComparison.Ordinal))
            {
                continue;
            }

            var eq = arg.IndexOf('=', System.StringComparison.Ordinal);
            if (eq > 2)
            {
                result[arg[2..eq]] = arg[(eq + 1)..];
            }
            else
            {
                result[arg[2..]] = string.Empty;
            }
        }

        return result;
    }

    private static bool TryParseSize(string text, out Vector2I size)
    {
        size = default;
        var parts = text.Split('x');
        if (parts.Length == 2 && int.TryParse(parts[0], out var w) && int.TryParse(parts[1], out var h) && w > 0 && h > 0)
        {
            size = new Vector2I(w, h);
            return true;
        }

        return false;
    }
}
