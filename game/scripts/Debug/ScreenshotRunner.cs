using System.Collections.Generic;
using Concessionaire.Core.Settings;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// Debug capture path. Does nothing unless the game is started with user arguments, e.g.
/// <c>godot --path game -- --shot=C:/tmp/menu.png --locale=ar_EG --size=1920x1080 --panel=options</c>.
/// Waits for the scene to settle, saves the viewport to PNG and quits. Settings are applied
/// for the run only and never written to disk. <c>--stage=2</c> shows the UI as it decays in
/// Act II (or 3); <c>--settle=0.09</c> captures that many seconds after the last input,
/// e.g. part way through a brush wipe.
/// </summary>
public partial class ScreenshotRunner : Node
{
    public override async void _Ready()
    {
        var args = ParseArgs(OS.GetCmdlineUserArgs());
        if (!args.TryGetValue("shot", out var path))
        {
            QueueFree();
            return;
        }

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

        if (args.TryGetValue("scene", out var scene) && scene.Length > 0)
        {
            Callable.From(() => GetTree().ChangeSceneToFile(scene)).CallDeferred();
        }

        var delay = args.TryGetValue("delay", out var d) && double.TryParse(d, System.Globalization.CultureInfo.InvariantCulture, out var secs) ? secs : 6.0;
        await ToSignal(GetTree().CreateTimer(delay), SceneTreeTimer.SignalName.Timeout);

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

        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);

        var image = GetViewport().GetTexture().GetImage();
        var error = image.SavePng(path);
        GD.Print(error == Error.Ok ? $"Saved {image.GetWidth()}x{image.GetHeight()} capture to {path}" : $"Capture failed: {error}");
        GetTree().Quit(error == Error.Ok ? 0 : 1);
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
