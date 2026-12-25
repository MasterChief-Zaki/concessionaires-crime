using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Core.Animation;
using Concessionaire.Game.Characters;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Dev;

/// <summary>
/// Dev-only viewer for the ghost spectacles, in a studio, before a painted backdrop lit like the reference picture, or
/// inside the villa. Open the scene and drive it by hand (the keys are printed and shown), or run it for captures:
/// <c>godot --path game res://scenes/dev/ghost_preview.tscn -- --shots=DIR --hold="NAME:key=value,key=value;NAME:..."</c>
/// holds each state in turn and saves <c>DIR/NAME.png</c>. The keys are <c>mood</c> and <c>gesture</c> (their names),
/// <c>at</c> (seconds into the gesture, or since <c>do</c>), <c>do</c> (appear, vanish, fold), <c>strength</c>,
/// <c>voice</c>, <c>view</c> (front, wide, tq, side, back, top, hinge, shell, bridge, eye, room, reference, or 1m, 2.5m
/// and so on for the player's own eyes from that far), <c>yaw</c>
/// <c>pitch</c> <c>roll</c> (turning the whole pair), <c>look</c> (camera, or yaw/pitch as 30/10), <c>move</c>
/// (metres a second sideways, to see it fly), <c>calm</c> (1 for reduced motion), <c>spot</c> (x/y/z/yaw, from here on)
/// and <c>glass</c> (metres in front of it, or behind when negative, to hang a pane of the villa's window glass).
/// <list type="bullet">
/// <item><c>--env=studio|reference|villa</c>; in the villa <c>--spot=x,y,z,yaw</c> puts it anywhere and <c>--dark</c> puts out
/// every lamp, leaving only what comes in at the windows.</item>
/// <item><c>--reel</c> plays every state in order and quits, for Godot's <c>--write-movie</c>.</item>
/// <item><c>--size=1920x1080</c> sets the window; <c>--fps</c> prints the frame time with and without the
/// spectacles, as the player sees them from a metre away or from another <c>--view</c>.</item>
/// </list>
/// </summary>
public partial class GhostPreview : Node3D
{
    // In the grand hall, at eye height between the tables, facing back down the room.
    private static readonly float[] HallSpot = [2.1f, 1.55f, -7.4f, 180f];

    private static readonly (string Keys, string Does)[] Help =
    [
        ("1-6", "idle, attentive, curious, amused, thinking, peering"),
        ("Q W E R T Y", "nod, shake, tilt, bob, recoil, blink"),
        ("A  V  F  U", "appear, vanish, fold, unfold"),
        ("S (held)", "speak"),
        ("L", "look at the camera / ahead"),
        ("Up, Down", "ghost strength"),
        ("Left, Right", "turn the camera"),
        ("C", "reduced motion"),
    ];

    private GhostGlasses _ghost = null!;
    private Camera3D _camera = null!;
    private Label _legend = null!;
    private MeshInstance3D? _pane;
    private Vector3 _home;
    private float _homeYaw;
    private float _orbit;
    private bool _live;
    private bool _watching = true;
    private double _syllable;

    public override void _Ready()
    {
        var args = ParseArgs(OS.GetCmdlineUserArgs());
        _ghost = GetNode<GhostGlasses>("GhostGlasses");
        _camera = GetNode<Camera3D>("Camera");
        _legend = GetNode<Label>("Legend/Text");
        var env = args.GetValueOrDefault("env", "studio");
        _home = _ghost.Position;
        if (env == "villa")
        {
            GetNode<Node3D>("Studio").QueueFree();
            GetNode<Node3D>("Reference").QueueFree();
            var villa = GD.Load<PackedScene>("res://levels/villa/villa.tscn").Instantiate<Node3D>();
            AddChild(villa);
            if (args.ContainsKey("dark"))
            {
                PutOut(villa);
            }

            var spot = Floats(args.GetValueOrDefault("spot", string.Empty));
            spot = spot.Length == 4 ? spot : HallSpot;
            _home = new Vector3(spot[0], spot[1], spot[2]);
            _homeYaw = spot[3];
        }
        else
        {
            GetNode<Node3D>(env == "reference" ? "Studio" : "Reference").QueueFree();
        }

        Place(new Dictionary<string, string>());
        var capture = args.TryGetValue("shots", out var folder) && folder.Length > 0;
        if (capture || args.ContainsKey("reel") || args.ContainsKey("fps"))
        {
            _legend.Visible = false;
            SettingsService.Instance.PersistChanges = false;
            SettingsService.Instance.Update(s => s.WithWindowMode(Concessionaire.Core.Settings.WindowMode.Windowed));
            if (args.GetValueOrDefault("size", "1920x1080").Split('x') is [var w, var h])
            {
                DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Borderless, true);
                DisplayServer.WindowSetSize(new Vector2I(int.Parse(w, CultureInfo.InvariantCulture), int.Parse(h, CultureInfo.InvariantCulture)));
                DisplayServer.WindowSetPosition(Vector2I.Zero);
            }
        }

        if (capture)
        {
            _ = Capture(folder!, args.GetValueOrDefault("hold", "idle:view=tq"), env == "villa" ? 5.0 : 1.5);
        }
        else if (args.ContainsKey("reel"))
        {
            _ = Reel(args.GetValueOrDefault("strength", string.Empty), args.GetValueOrDefault("view", env == "villa" ? "room" : "tq"));
        }
        else if (args.ContainsKey("fps"))
        {
            _ = Measure(args.GetValueOrDefault("view", "1m"));
        }
        else
        {
            _live = true;
            _ghost.Watch(_camera);
            _legend.Text = string.Join('\n', Help.Select(h => $"{h.Keys}: {h.Does}"));
            GD.Print(_legend.Text);
        }
    }

    public override void _Process(double delta)
    {
        if (!_live)
        {
            return;
        }

        var turn = Input.GetAxis("ui_left", "ui_right") * (float)delta;
        if (turn != 0)
        {
            _orbit += turn * 80f;
            Aim("tq", _orbit);
        }

        _ghost.Strength = Mathf.Clamp(_ghost.Strength + (Input.GetAxis("ui_down", "ui_up") * (float)delta * 0.4f), 0f, 1f);
        _ghost.VoiceLevel = Input.IsKeyPressed(Key.S) ? Babble(delta) : 0f;
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (!_live || @event is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return;
        }

        switch (key.PhysicalKeycode)
        {
            case >= Key.Key1 and <= Key.Key6:
                _ghost.Mood = (GhostMood)(key.PhysicalKeycode - Key.Key1);
                break;
            case Key.Q:
                _ghost.Play(GhostGesture.Nod);
                break;
            case Key.W:
                _ghost.Play(GhostGesture.Shake);
                break;
            case Key.E:
                _ghost.Play(GhostGesture.Tilt);
                break;
            case Key.R:
                _ghost.Play(GhostGesture.Bob);
                break;
            case Key.T:
                _ghost.Play(GhostGesture.Recoil);
                break;
            case Key.Y:
                _ghost.Play(GhostGesture.Blink);
                break;
            case Key.A:
                _ghost.Appear();
                break;
            case Key.V:
                _ghost.Vanish();
                break;
            case Key.F:
                _ghost.FoldAway();
                break;
            case Key.U:
                _ghost.Unfold();
                break;
            case Key.C:
                UiTheme.ReducedMotion = !UiTheme.ReducedMotion;
                break;
            case Key.L:
                _watching = !_watching;
                if (_watching)
                {
                    _ghost.Watch(_camera);
                }
                else
                {
                    _ghost.LookAhead();
                }

                break;
        }
    }

    // ---------------------------------------------------------------- captures

    /// <summary>Holds each state in turn by stepping the spectacles by hand, so the same request always gives the same picture.</summary>
    private async Task Capture(string folder, string states, double settle)
    {
        DirAccess.MakeDirRecursiveAbsolute(folder);
        _ghost.SetProcess(false);
        await Wait(settle);
        var failed = false;
        foreach (var state in states.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var named = state.Split(':', 2);
            var with = (named.Length > 1 ? named[1] : string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Split('=', 2)).ToDictionary(p => p[0].Trim(), p => p.Length > 1 ? p[1] : string.Empty);
            Hold(with);
            for (var i = 0; i < 24; i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }

            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            var error = GetViewport().GetTexture().GetImage().SavePng($"{folder}/{named[0]}.png");
            GD.Print(error == Error.Ok ? $"Saved {named[0]}" : $"{named[0]} failed: {error}");
            failed |= error != Error.Ok;
        }

        GetTree().Quit(failed ? 1 : 0);
    }

    private void Hold(Dictionary<string, string> with)
    {
        float Number(string key, float otherwise) =>
            with.TryGetValue(key, out var text) && float.TryParse(text, CultureInfo.InvariantCulture, out var value) ? value : otherwise;

        UiTheme.ReducedMotion = Number("calm", 0) > 0;
        _ghost.Strength = Number("strength", 0.18f);
        _ghost.VoiceLevel = 0;
        var act = with.GetValueOrDefault("do", string.Empty);
        _ghost.Unfold();
        _ghost.Snap(act != "appear");
        _ghost.Reseed((int)Number("seed", 5));
        _ghost.Mood = Enum.TryParse<GhostMood>(with.GetValueOrDefault("mood", "Idle"), true, out var mood) ? mood : GhostMood.Idle;
        Place(with);
        Step(with, 3.0);
        if (act == "appear")
        {
            _ghost.Appear();
        }
        else if (act == "vanish")
        {
            _ghost.Vanish();
        }
        else if (act == "fold")
        {
            _ghost.FoldAway();
        }

        if (Enum.TryParse<GhostGesture>(with.GetValueOrDefault("gesture", "-"), true, out var gesture))
        {
            _ghost.Play(gesture);
        }

        Step(with, Number("at", 0));
    }

    private void Step(Dictionary<string, string> with, double seconds)
    {
        var voice = with.TryGetValue("voice", out var v) ? Parse(v) : 0f;
        var speed = with.TryGetValue("move", out var m) ? Parse(m) : 0f;
        var side = _ghost.GlobalBasis.X * speed;
        var from = _ghost.GlobalPosition;
        for (var t = 0.0; t < seconds - 1e-6; t += 1.0 / 60)
        {
            _ghost.VoiceLevel = voice;
            _ghost.GlobalPosition = from + (side * (float)(t - seconds));
            _ghost.Advance(1.0 / 60);
        }

        _ghost.GlobalPosition = from;
    }

    private void Place(Dictionary<string, string> with)
    {
        float Number(string key) => with.TryGetValue(key, out var text) ? Parse(text) : 0f;

        if (with.TryGetValue("spot", out var spot) && spot.Split('/') is { Length: 4 } at)
        {
            _home = new Vector3(Parse(at[0]), Parse(at[1]), Parse(at[2]));
            _homeYaw = Parse(at[3]);
        }

        _ghost.GlobalPosition = _home;
        _ghost.GlobalRotationDegrees = new Vector3(Number("pitch"), _homeYaw + Number("yaw"), -Number("roll"));
        var view = with.GetValueOrDefault("view", "tq");
        _orbit = view == "tq" ? 32f : 0f;
        Aim(view, _orbit);
        if (with.TryGetValue("look", out var look))
        {
            if (look == "camera")
            {
                _ghost.LookAtPoint(_camera.GlobalPosition);
            }
            else if (look.Split('/') is [var yaw, var pitch])
            {
                var way = _ghost.GlobalBasis * (Basis.FromEuler(new Vector3(
                    Mathf.DegToRad(Parse(pitch)), Mathf.DegToRad(Parse(yaw)), 0)) * Vector3.Forward);
                _ghost.LookAtPoint(_ghost.GlobalPosition + (way * 2f));
            }
        }
        else
        {
            _ghost.LookAhead();
        }

        _pane?.QueueFree();
        _pane = null;
        if (with.ContainsKey("glass"))
        {
            _pane = new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(1.4f, 0.9f), Material = GD.Load<Material>("res://art/rooms/materials/M_Glass.tres") },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(_pane);
            // Half across the frame, so both sides of the pane's edge can be compared.
            var way = (_camera.GlobalPosition - _home).Normalized();
            var right = _camera.GlobalBasis.X;
            _pane.LookAtFromPosition(_home + (way * Number("glass")) + (right * 0.7f), _camera.GlobalPosition + (right * 0.7f), Vector3.Up, true);
        }
    }

    /// <summary>Puts out the villa's lamps: every light inside, and the glow of their glass.</summary>
    private static void PutOut(Node villa)
    {
        foreach (var node in villa.FindChildren("*", "OmniLight3D", true, false).Concat(villa.FindChildren("*", "SpotLight3D", true, false)))
        {
            var name = node.Name.ToString();
            ((Light3D)node).Visible = name.StartsWith("Storm", StringComparison.Ordinal) || name.StartsWith("Window", StringComparison.Ordinal)
                || name.StartsWith("Street", StringComparison.Ordinal);
        }

        foreach (var node in villa.FindChildren("Glow*", "MeshInstance3D", true, false))
        {
            ((MeshInstance3D)node).Visible = false;
        }
    }

    /// <summary>Puts the camera at a named view of the spectacles, seen from in front of the way they face.</summary>
    private void Aim(string view, float degrees)
    {
        var (from, to, fov) = view switch
        {
            [.. var far, 'm'] when float.TryParse(far, CultureInfo.InvariantCulture, out var metres) =>
                (new Vector3(0.12f * metres, 0.02f, -metres), new Vector3(0.08f * metres, -0.04f * metres, 0), 72f),
            "front" => (new Vector3(0.010f, 0.012f, -0.62f), new Vector3(0.010f, 0.010f, 0), 11f),
            "wide" => (new Vector3(0, 0.03f, -0.80f), new Vector3(0, -0.004f, 0), 18.5f),
            "side" => (new Vector3(-0.72f, 0.0f, 0.05f), new Vector3(0, 0.006f, 0.05f), 11.5f),
            "back" => (new Vector3(0.20f, 0.10f, 0.62f), new Vector3(0, 0.000f, 0.04f), 14f),
            "top" => (new Vector3(0, 0.62f, 0.02f), new Vector3(0, 0, 0.05f), 22f),
            "hinge" => (new Vector3(-0.020f, 0.045f, 0.110f), new Vector3(-0.064f, 0.019f, 0.017f), 26f),
            "shell" => (new Vector3(-0.085f, 0.035f, -0.120f), new Vector3(-0.052f, 0.021f, 0.0f), 26f),
            "bridge" => (new Vector3(0.03f, 0.035f, -0.17f), new Vector3(0, 0.014f, 0), 24f),
            "eye" => (new Vector3(-0.045f, -0.005f, -0.20f), new Vector3(-0.034f, -0.004f, 0), 20f),
            "room" => (new Vector3(0.10f, 0.02f, -0.95f), new Vector3(0.0f, 0.0f, 0), 27f),
            "far" => (new Vector3(0.25f, 0.05f, -1.7f), new Vector3(0.0f, -0.05f, 0), 60f),
            "reference" => (new Vector3(0, -0.010f, -0.78f), new Vector3(0, -0.010f, 0), 16f),
            _ => (new Vector3(0, 0.07f, -0.64f), new Vector3(0, 0.008f, 0.03f), 13f),
        };
        var facing = new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(_homeYaw)), _home);
        var orbit = new Basis(Vector3.Up, Mathf.DegToRad(degrees));
        _camera.Fov = fov;
        _camera.Near = 0.01f;
        var target = facing * to;
        _camera.LookAtFromPosition(facing * (to + (orbit * (from - to))), target, view == "top" ? facing.Basis * Vector3.Forward : Vector3.Up);
        if (view == "reference")
        {
            // The reference sets the frame a little right of centre and above the middle.
            _camera.HOffset = -0.024f;
            _camera.VOffset = 0.000f;
        }
    }

    /// <summary>Every state in order, at an actor's pace, looking at the camera between them.</summary>
    private async Task Reel(string strength, string view)
    {
        if (float.TryParse(strength, CultureInfo.InvariantCulture, out var s))
        {
            _ghost.Strength = s;
        }

        _ghost.Reseed(11);
        _ghost.Snap(false);
        Place(new Dictionary<string, string> { ["view"] = view });
        _ghost.Watch(_camera);
        await Wait(2.5); // the villa takes a moment to come up
        _ghost.Appear();
        await Wait(3.0);
        _ghost.Play(GhostGesture.Nod);
        await Wait(1.7);
        _ghost.Mood = GhostMood.Curious;
        await Wait(2.2);
        _ghost.Mood = GhostMood.Attentive;
        await Talk(2.6);
        _ghost.Mood = GhostMood.Thinking;
        await Wait(3.0);
        _ghost.Mood = GhostMood.Peering;
        await Wait(2.4);
        _ghost.Play(GhostGesture.Shake);
        await Wait(1.6);
        _ghost.Mood = GhostMood.Idle;
        await Wait(0.8);
        _ghost.Play(GhostGesture.Recoil);
        await Wait(2.2);
        _ghost.Mood = GhostMood.Amused;
        await Wait(0.5);
        _ghost.Play(GhostGesture.Bob);
        await Wait(2.2);
        _ghost.Mood = GhostMood.Idle;
        _ghost.FoldAway();
        await Wait(2.0);
        _ghost.Unfold();
        await Wait(1.5);
        _ghost.Vanish();
        await Wait(2.2);
        GetTree().Quit();
    }

    private async Task Talk(double seconds)
    {
        for (var t = 0.0; t < seconds; t += GetProcessDeltaTime())
        {
            _ghost.VoiceLevel = Babble(GetProcessDeltaTime());
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        _ghost.VoiceLevel = 0;
    }

    /// <summary>A stand-in for a voice's loudness: syllables of uneven stress, four or five a second.</summary>
    private float Babble(double delta)
    {
        _syllable += delta * 4.6;
        var stress = 0.55f + (0.45f * Mathf.Sin((float)Math.Floor(_syllable) * 2.4f));
        return Mathf.Max(0f, Mathf.Sin((float)(_syllable % 1.0) * Mathf.Pi)) * stress;
    }

    private async Task Measure(string view)
    {
        Place(new Dictionary<string, string> { ["view"] = view });
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        _ghost.Watch(_camera);
        await Wait(8);
        // Many short turns of each, so that whatever else the machine is doing falls on all of them alike.
        (string Name, float Strength, bool Shown, List<double> Times)[] states =
            [("without", 0f, false, []), ("solid", 0.18f, true, []), ("spectral", 1f, true, [])];
        for (var round = 0; round < 9; round++)
        {
            foreach (var (name, strength, shown, times) in states)
            {
                _ghost.Snap(shown);
                _ghost.Strength = strength;
                await Wait(0.4);
                var start = Time.GetTicksUsec();
                var frames = Engine.GetFramesDrawn();
                await Wait(1.0);
                times.Add((Time.GetTicksUsec() - start) / 1000.0 / (Engine.GetFramesDrawn() - frames));
            }
        }

        foreach (var (name, _, _, times) in states)
        {
            var over = times.Zip(states[0].Times, (with, without) => with - without).Order().ToList();
            GD.Print($"FRAME {name}: {times.Order().ElementAt(times.Count / 2):0.00} ms, {over[over.Count / 2]:+0.00;-0.00} (median of {times.Count})");
        }

        GetTree().Quit();
    }

    private async Task Wait(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    private static float Parse(string text) => float.Parse(text, CultureInfo.InvariantCulture);

    private static float[] Floats(string text) =>
        [.. text.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(t => Parse(t))];

    private static Dictionary<string, string> ParseArgs(string[] raw) =>
        raw.Where(a => a.StartsWith("--", StringComparison.Ordinal))
            .Select(a => a[2..].Split('=', 2))
            .GroupBy(p => p[0])
            .ToDictionary(g => g.Key, g => g.Last().Length > 1 ? g.Last()[1] : string.Empty);
}
