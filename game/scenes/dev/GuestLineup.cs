using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Core.Prologue;
using Concessionaire.Game.Characters;
using Concessionaire.Game.Prologue;
using Godot;

namespace Concessionaire.Game.Dev;

/// <summary>
/// Dev-only line-up of the party's background guests, for checking their looks: every guest the wardrobe deals, in
/// rows of six, then the elegant lady and her confidante, saved as PNGs; then it quits. Run it through the screenshot
/// runner, which sets the window up and would otherwise capture after its delay:
/// <c>godot --path game -- --shot=DIR/end.png --delay=900 --scene=res://scenes/dev/guest_lineup.tscn --out=DIR --size=1920x1080</c>.
/// <c>--env=villa</c> stands each row in the grand hall under its own lamps instead of the studio's;
/// <c>--count=28</c> is how many guests are dealt; <c>--cast</c> adds the household's five after them, to judge the
/// guests' skin and dress beside theirs; <c>--sets=front,back,threeq,head,torso,talk,standB,seated</c> picks what is
/// captured (default: all; <c>face</c> is one close-up each instead of <c>head</c>'s four). Files are
/// <c>front_ROW.png</c>, <c>head_NN.png</c> and so on.
/// </summary>
public partial class GuestLineup : Node3D
{
    private const int PerRow = 6;
    private const float Spacing = 0.95f;

    // An open spot in the grand hall, between the tables and the buffet, under the pendants (as NpcPreview's).
    private static readonly Vector3 HallSpot = new(1.6f, 0f, -7.4f);

    private readonly List<Node3D> _people = [];
    private string _out = "user://lineup";
    private Vector3 _origin = Vector3.Zero;
    private Camera3D _camera = null!;

    public override async void _Ready()
    {
        var args = new Dictionary<string, string>();
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            var parts = a.TrimStart('-').Split('=', 2);
            args[parts[0]] = parts.Length > 1 ? parts[1] : string.Empty;
        }

        _out = args.GetValueOrDefault("out", _out);
        var villa = args.GetValueOrDefault("env", "studio") == "villa";
        var count = int.TryParse(args.GetValueOrDefault("count", "28"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 28;
        var sets = args.GetValueOrDefault("sets", "front,back,threeq,head,torso,talk,standB,seated").Split(',');
        DirAccess.MakeDirRecursiveAbsolute(_out);

        if (villa)
        {
            AddChild(GD.Load<PackedScene>("res://levels/villa/villa.tscn").Instantiate<Node3D>());
            _origin = HallSpot;
        }
        else
        {
            BuildStudio();
        }

        _camera = new Camera3D { Fov = 34, Current = true };
        AddChild(_camera);

        // The hall's guests are dealt in order; then the lady's table.
        for (var i = 0; i < count; i++)
        {
            Place(new FillerGuest($"filler:lineup_{i}", seated: false, GuestWardrobe.ForGuest(i, seated: false)));
        }

        string[] named = args.ContainsKey("cast")
            ? ["elegant_lady", "confidante", "gamal", "samir", "yassin", "fouad", "nawal"]
            : ["elegant_lady", "confidante"];
        foreach (var id in named)
        {
            var actor = new CharacterActor(id, seated: false, _people.Count);
            Place(actor);
            actor.Load();
        }

        // Long enough for every body to load and the lights to settle (the first row came out dark otherwise).
        var rows = (_people.Count + PerRow - 1) / PerRow;
        await Frames(150);
        await Freeze("Idle_Stand", 0.8);

        for (var row = 0; row < rows; row++)
        {
            Show(row);
            await Frames(4);
            if (sets.Contains("front"))
            {
                Frame(front: true);
                await Shot($"front_{row}");
            }

            if (sets.Contains("back"))
            {
                Frame(front: false);
                await Shot($"back_{row}");
            }

            if (sets.Contains("threeq"))
            {
                _camera.Position = _origin + new Vector3(6.4f, 1.25f, 6.8f);
                _camera.LookAt(_origin + new Vector3(0, 0.95f, 0), Vector3.Up);
                await Shot($"threeq_{row}");
            }

            for (var i = row * PerRow; i < Math.Min(_people.Count, (row + 1) * PerRow); i++)
            {
                if (sets.Contains("head") || sets.Contains("face"))
                {
                    var eye = EyesOf(_people[i]);
                    _camera.Position = eye + new Vector3(0.22f, 0.05f, 0.62f);
                    _camera.LookAt(eye + new Vector3(0, 0.03f, 0), Vector3.Up);
                    await Shot($"head_{i:00}");
                }

                if (sets.Contains("head"))
                {
                    var eye = EyesOf(_people[i]);
                    _camera.Position = eye + new Vector3(0, 0.03f, 0.66f);
                    _camera.LookAt(eye + new Vector3(0, 0.02f, 0), Vector3.Up);
                    await Shot($"headfront_{i:00}");
                    _camera.Position = eye + new Vector3(-0.66f, 0.04f, 0.02f);
                    _camera.LookAt(eye + new Vector3(0, 0.02f, -0.02f), Vector3.Up);
                    await Shot($"headside_{i:00}");
                    _camera.Position = eye + new Vector3(0.2f, 0.08f, -0.7f);
                    _camera.LookAt(eye + new Vector3(0, 0.0f, -0.08f), Vector3.Up);
                    await Shot($"headback_{i:00}");
                }

                if (sets.Contains("torso"))
                {
                    var p = _people[i].GlobalPosition;
                    _camera.Position = p + new Vector3(0.25f, 1.3f, 1.25f);
                    _camera.LookAt(p + new Vector3(0, 1.12f, 0), Vector3.Up);
                    await Shot($"torso_{i:00}");
                }
            }
        }

        // The same guests mid-gesture, in the second pose and seated.
        foreach (var (set, clip, at, seated) in new[]
                 {
                     ("talk", "Talk_A", 1.1, false), ("standB", "Idle_Stand_B", 0.8, false), ("seated", "Idle_Seated", 0.8, true),
                 })
        {
            if (!sets.Contains(set))
            {
                continue;
            }

            Show(-1);
            await Freeze(clip, at);
            for (var row = 0; row < rows; row++)
            {
                Show(row);
                await Frames(4);
                Frame(front: true, seated);
                await Shot($"{set}_{row}");
                Frame(front: false, seated);
                await Shot($"{set}_back_{row}");
            }
        }

        GD.Print("[lineup] done");
        GetTree().Quit();
    }

    private void BuildStudio()
    {
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.16f, 0.14f, 0.13f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.55f, 0.5f, 0.45f),
            AmbientLightEnergy = 0.55f,
            TonemapMode = Godot.Environment.ToneMapper.Agx,
            TonemapExposure = 1.0f,
        };
        AddChild(new WorldEnvironment { Environment = env });
        AddLight(new Vector3(-35, -30, 0), 1.6f, new Color(1f, 0.92f, 0.82f), shadows: true);
        AddLight(new Vector3(-20, 150, 0), 0.6f, new Color(0.85f, 0.9f, 1f), shadows: false);
        AddLight(new Vector3(-25, 70, 0), 0.5f, new Color(1f, 0.95f, 0.9f), shadows: false);
        var floor = new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(60, 20) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.32f, 0.27f, 0.23f), Roughness = 0.9f },
        };
        AddChild(floor);
    }

    private void AddLight(Vector3 euler, float energy, Color colour, bool shadows)
    {
        var light = new DirectionalLight3D { LightEnergy = energy, LightColor = colour, ShadowEnabled = shadows };
        AddChild(light);
        light.RotationDegrees = euler;
    }

    /// <summary>Every row stands on the same spot (one is shown at a time), so each is lit alike.</summary>
    private void Place(Node3D person)
    {
        AddChild(person);
        var col = _people.Count % PerRow;
        person.Position = _origin + new Vector3((col - ((PerRow - 1) / 2f)) * Spacing, 0, 0);
        person.RotationDegrees = new Vector3(0, 180, 0);
        _people.Add(person);
    }

    private void Show(int row)
    {
        for (var i = 0; i < _people.Count; i++)
        {
            _people[i].Visible = row < 0 || i / PerRow == row;
        }
    }

    private async Task Freeze(string clip, double at)
    {
        foreach (var p in _people)
        {
            p.ProcessMode = ProcessModeEnum.Inherit;
        }

        foreach (var p in _people)
        {
            foreach (var player in p.FindChildren("*", "AnimationPlayer", recursive: true, owned: false))
            {
                if (player is AnimationPlayer ap && ap.HasAnimation(clip))
                {
                    ap.Active = true;
                    ap.Play(clip);
                    ap.Seek(Math.Min(at, ap.CurrentAnimationLength * 0.5), update: true);
                    ap.Pause();
                }
            }
        }

        await Frames(2);
        foreach (var p in _people)
        {
            p.ProcessMode = ProcessModeEnum.Disabled;
        }
    }

    private void Frame(bool front, bool seated = false)
    {
        var y = seated ? 0.75f : 0.95f;
        _camera.Position = _origin + (front ? new Vector3(0.3f, y + 0.25f, 9.6f) : new Vector3(-0.3f, y + 0.25f, -9.6f));
        _camera.LookAt(_origin + new Vector3(0, y, 0), Vector3.Up);
    }

    private static Vector3 EyesOf(Node3D person)
    {
        foreach (var node in person.FindChildren("*_Eyes", "MeshInstance3D", recursive: true, owned: false))
        {
            if (node is MeshInstance3D mesh)
            {
                return mesh.GlobalTransform * mesh.GetAabb().GetCenter();
            }
        }

        return person.GlobalPosition + new Vector3(0, 1.55f, 0);
    }

    private async Task Shot(string name)
    {
        await Frames(3);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng($"{_out}/{name}.png");
    }

    private async Task Frames(int count)
    {
        for (var i = 0; i < count; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }
}
