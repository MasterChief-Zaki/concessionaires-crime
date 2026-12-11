using Godot;
#if DEBUG
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Levels.Villa;
#endif

namespace Concessionaire.Game.Debug;

/// <summary>
/// Autoload <c>PerfOverlay</c>. TEST TOOL, not gameplay: in a debug build, F3 shows a small readout in the top
/// corner (frame rate, CPU and GPU render time, draw calls, primitives, video memory, the room the camera is in)
/// and, while it is up, F5 to F11 switch the rendering effects off and on one at a time (<c>RenderEffects</c>).
/// <c>--perf-overlay</c> opens it at start. A release export compiles all of it out and frees the node at once.
/// No game action uses a function key, so the keys never reach play.
/// </summary>
public partial class PerfOverlay : CanvasLayer
{
#if DEBUG
    private const double RefreshSeconds = 0.25;

    private static readonly (Key Key, RenderEffect Effect)[] Keys =
    [
        (Key.F5, RenderEffect.Ssr),
        (Key.F6, RenderEffect.Ssao),
        (Key.F7, RenderEffect.Sdfgi),
        (Key.F8, RenderEffect.Fog),
        (Key.F9, RenderEffect.Glow),
        (Key.F10, RenderEffect.Film),
        (Key.F11, RenderEffect.Shadows),
    ];

    private readonly Dictionary<RenderEffect, Label> _effectRows = [];
    private PanelContainer _panel = null!;
    private Label _numbers = null!;
    private double _sinceRefresh;
    private Node? _scene;
    private RoomLocator? _rooms;
#endif

    public override void _Ready()
    {
#if DEBUG
        if (!OS.IsDebugBuild())
        {
            QueueFree();
            return;
        }

        Name = "PerfOverlay";
        Layer = 120;
        ProcessMode = ProcessModeEnum.Always;
        Build();
        SetShown(Array.IndexOf(OS.GetCmdlineUserArgs(), "--perf-overlay") >= 0);
#else
        QueueFree();
#endif
    }

#if DEBUG
    public override void _Input(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return;
        }

        if (key.PhysicalKeycode == Key.F3 || key.Keycode == Key.F3)
        {
            SetShown(!_panel.Visible);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (!_panel.Visible)
        {
            return;
        }

        foreach (var (k, effect) in Keys)
        {
            if (key.PhysicalKeycode == k || key.Keycode == k)
            {
                RenderEffects.Toggle(this, effect);
                GD.Print($"[perf] {RenderEffects.Label(effect)} {(RenderEffects.IsOn(this, effect) ? "on" : "off")}");
                Refresh();
                GetViewport().SetInputAsHandled();
                return;
            }
        }
    }

    public override void _Process(double delta)
    {
        if (!_panel.Visible)
        {
            return;
        }

        _sinceRefresh += delta;
        if (_sinceRefresh >= RefreshSeconds)
        {
            _sinceRefresh = 0;
            Refresh();
        }
    }

    private void SetShown(bool shown)
    {
        _panel.Visible = shown;
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), shown);
        if (shown)
        {
            Refresh();
        }
    }

    private void Build()
    {
        var font = GD.Load<Font>("res://fonts/archivo/Archivo-Variable.ttf");
        var ink = new Color("efe4cb");
        var style = new StyleBoxFlat
        {
            BgColor = new Color("17110e", 0.86f),
            ContentMarginLeft = 14,
            ContentMarginRight = 14,
            ContentMarginTop = 10,
            ContentMarginBottom = 10,
        };
        style.BorderWidthLeft = 3;
        style.BorderColor = new Color("9b1c1f");

        _panel = new PanelContainer { Name = "Panel", MouseFilter = Control.MouseFilterEnum.Ignore };
        _panel.AddThemeStyleboxOverride("panel", style);
        AddChild(_panel);
        _panel.AnchorLeft = _panel.AnchorRight = 1f;
        _panel.AnchorTop = _panel.AnchorBottom = 0f;
        _panel.GrowHorizontal = Control.GrowDirection.Begin;
        _panel.OffsetLeft = _panel.OffsetRight = -16f;
        _panel.OffsetTop = _panel.OffsetBottom = 16f;

        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 2);
        _panel.AddChild(column);

        _numbers = NewLabel(font, ink, 15);
        column.AddChild(_numbers);
        var rule = new ColorRect { Color = new Color("e6d6b2", 0.25f), CustomMinimumSize = new Vector2(0, 1) };
        column.AddChild(rule);
        foreach (var (key, effect) in Keys)
        {
            var row = NewLabel(font, ink, 14);
            _effectRows[effect] = row;
            column.AddChild(row);
        }

        var help = NewLabel(font, new Color("e6d6b2", 0.6f), 12);
        help.Text = "F3 hide";
        column.AddChild(help);
    }

    private static Label NewLabel(Font font, Color colour, int size)
    {
        var label = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
        label.AddThemeFontOverride("font", font);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", colour);
        return label;
    }

    private void Refresh()
    {
        var scene = GetTree().CurrentScene;
        if (scene != _scene)
        {
            _scene = scene;
            _rooms = null;
            RenderEffects.ForgetScene();
        }

        var viewport = GetViewport().GetViewportRid();
        var mib = Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed) / (1024.0 * 1024.0);
        _numbers.Text = string.Create(CultureInfo.InvariantCulture,
            $"{Engine.GetFramesPerSecond():0} fps    GPU {RenderingServer.ViewportGetMeasuredRenderTimeGpu(viewport):0.00} ms    " +
            $"CPU {RenderingServer.ViewportGetMeasuredRenderTimeCpu(viewport):0.00} ms\n" +
            $"{Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame):0} draws    " +
            $"{Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame) / 1000.0:0}k prims    {mib:0} MiB video\n" +
            $"Room  {Room()}");
        foreach (var (key, effect) in Keys)
        {
            var row = _effectRows[effect];
            var has = RenderEffects.Has(this, effect);
            var on = has && RenderEffects.IsOn(this, effect);
            row.Text = $"{key}  {RenderEffects.Label(effect),-12} {(has ? (on ? "on" : "off") : "—")}";
            row.Modulate = new Color(1, 1, 1, on ? 1f : 0.5f);
        }
    }

    private string Room()
    {
        if (GetViewport().GetCamera3D() is not { } camera || _scene is null)
        {
            return "—";
        }

        if (_rooms is null)
        {
            var root = _scene as Node3D
                ?? _scene.FindChildren("*", nameof(Node3D), recursive: true, owned: false).OfType<VillaRoom>().FirstOrDefault()?.GetParent() as Node3D;
            if (root is null)
            {
                return "—";
            }

            _rooms = new RoomLocator(root);
        }

        var id = _rooms.Locate(camera.GlobalPosition + (Vector3.Down * 1.6f));
        return id.Length > 0 ? id : "—";
    }
#endif
}
