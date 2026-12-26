using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Concessionaire.Core.Animation;
using Concessionaire.Game.Characters;
using Concessionaire.Game.Core;
using Godot;

namespace Concessionaire.Game.Dev;

/// <summary>
/// Dev-only viewer for the party NPC models. Reads user arguments, places the characters and
/// frames a camera, for use with the screenshot runner:
/// <c>godot --path game -- --scene=res://scenes/dev/npc_preview.tscn --shot=PATH --npcs=yassin --view=tq --pose=stand</c>.
/// <c>--npcs</c> is a comma list of ids (<c>nadia</c> and <c>investigator</c> included; default: all five), <c>--view</c> is
/// front, side, back, tq, face, mouth, hand (the left one, its cuff and wrist) or lineup (a prop id such as <c>nawal/earring_single</c> gets a close-up), <c>--pose</c> stand or seat, <c>--env</c> studio or villa
/// (the grand hall's own lights; <c>--spot=x,z</c> moves the group), <c>--time</c> the second of the idle to hold, and
/// <c>--anim</c> another clip to hold instead (<c>Talk_A</c>, <c>Talk_Seated_A</c>, <c>Idle_Stand_LookAway</c>...).
/// <c>--say=TEXT</c> (or <c>--say=auto</c> for a line in the run's language) puts live <see cref="CharacterActor"/>s in
/// instead, looking at the camera and saying the line from <c>--sayat</c> seconds (default 6.3), again every few seconds.
/// </summary>
public partial class NpcPreview : Node3D
{
    private static readonly Dictionary<string, string> Lines = new()
    {
        ["en_GB"] = "Good evening. I was in the library all night, and I heard nothing at all until the shout.",
        ["ar_EG"] = "مساء الخير. كنت في المكتبة طول الليل، وما سمعتش حاجة خالص لحد الصرخة.",
        ["fr"] = "Bonsoir. J'étais à la bibliothèque toute la nuit, et je n'ai rien entendu avant le cri.",
        ["es"] = "Buenas noches. Estuve toda la noche en la biblioteca y no oí nada en absoluto hasta el grito.",
        ["ru"] = "Добрый вечер. Я всю ночь пробыл в библиотеке и до самого крика ничего не слышал.",
        ["zh_CN"] = "晚上好。我整晚都在藏书室，直到那声喊叫之前，什么也没听见。",
    };

    private readonly List<CharacterActor> _actors = [];
    private string _say = string.Empty;
    private string _locale = "en_GB";
    private double _sayAt = 6.3;
    private double _clock;
    private static readonly string[] Cast = ["yassin", "gamal", "samir", "fouad", "nawal"];

    // An open spot in the grand hall, between the tables and the buffet, under the pendants.
    private static readonly Vector3 HallSpot = new(1.6f, 0f, -7.4f);

    public override void _Ready()
    {
        var args = ParseArgs(OS.GetCmdlineUserArgs());
        var ids = args.TryGetValue("npcs", out var list) && list.Length > 0 ? list.Split(',') : Cast;
        var view = args.GetValueOrDefault("view", "tq");
        var seated = args.GetValueOrDefault("pose", "stand") == "seat";
        var villa = args.GetValueOrDefault("env", "studio") == "villa";
        var time = double.TryParse(args.GetValueOrDefault("time", "1.0"), CultureInfo.InvariantCulture, out var t) ? t : 1.0;
        var anim = args.GetValueOrDefault("anim", string.Empty);
        _locale = SettingsService.Instance.CurrentLocale.Code;
        _say = args.GetValueOrDefault("say", string.Empty);
        if (_say == "auto")
        {
            _say = Lines.GetValueOrDefault(_locale, Lines["en_GB"]);
        }

        _sayAt = double.TryParse(args.GetValueOrDefault("sayat", "6.3"), CultureInfo.InvariantCulture, out var sa) ? sa : 6.3;

        var origin = Vector3.Zero;
        if (villa)
        {
            GetNode<Node3D>("Studio").QueueFree();
            var level = GD.Load<PackedScene>("res://levels/villa/villa.tscn").Instantiate<Node3D>();
            AddChild(level);
            origin = HallSpot;
            if (args.TryGetValue("spot", out var spot) && spot.Split(',') is [var sx, var sz]
                && float.TryParse(sx, CultureInfo.InvariantCulture, out var fx)
                && float.TryParse(sz, CultureInfo.InvariantCulture, out var fz))
            {
                origin = new Vector3(fx, 0f, fz);
            }
        }

        var spacing = view == "lineup" ? 0.95f : 0f;
        var tallest = 0f;
        for (var i = 0; i < ids.Length; i++)
        {
            var id = ids[i].Trim();
            // "nawal/earring_single" names a prop scene beside a character.
            var prop = id.Contains('/');
            var scene = GD.Load<PackedScene>(prop ? $"res://art/characters/{id}.tscn" : $"res://art/characters/{id}/{id}.tscn");
            if (scene is null)
            {
                GD.PushError($"No scene for {id}");
                continue;
            }

            Node3D npc = _say.Length > 0 && !prop ? new CharacterActor(id, seated) : scene.Instantiate<Node3D>();
            if (npc is CharacterActor actor && actor.Load())
            {
                _actors.Add(actor);
            }

            if (prop)
            {
                npc.Position = origin + new Vector3(0, 1f, 0);
                AddChild(npc);
                var propCam = GetNode<Camera3D>("Camera");
                propCam.Fov = 30;
                var at = npc.Position + new Vector3(0, -0.02f, 0);
                propCam.LookAtFromPosition(at + new Vector3(0.03f, 0.01f, 0.11f), at, Vector3.Up);
                return;
            }

            var x = (i - ((ids.Length - 1) / 2f)) * spacing;
            var seatY = seated && id != "nadia" ? 0.45f : 0f;
            npc.Position = origin + new Vector3(x, seatY, 0);

            // Everyone faces the camera (+Z); the scenes face -Z.
            npc.RotationDegrees = new Vector3(0, 180, 0);
            AddChild(npc);
            if (seated && id != "nadia")
            {
                AddChair(origin + new Vector3(x, 0, 0));
            }

            Hold(npc, anim.Length > 0 ? anim : seated ? "Idle_Seated" : "Idle_Stand", time);
            tallest = Mathf.Max(tallest, id switch { "yassin" => 1.8f, "gamal" => 1.78f, "samir" => 1.72f, "investigator" => 1.7f, "fouad" => 1.66f, _ => 1.62f });
        }

        Frame(view, origin, tallest, ids.Length, seated);
        if (view == "hand" && FindChild("Skeleton3D", true, false) is Skeleton3D skeleton)
        {
            var hand = (skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(skeleton.FindBone("LeftHand"))).Origin;
            var cam = GetNode<Camera3D>("Camera");
            cam.Fov = 40;
            cam.LookAtFromPosition(hand + new Vector3(0.24f, 0.07f, 0.16f), hand + new Vector3(0, -0.03f, 0), Vector3.Up);
        }
    }

    public override void _Process(double delta)
    {
        if (_actors.Count == 0)
        {
            return;
        }

        _clock += delta;
        var seconds = SpeechTiming.EstimateSeconds(_say, _locale);
        if (_clock >= _sayAt)
        {
            _sayAt = _clock + seconds + 1.5;
            foreach (var actor in _actors)
            {
                actor.LookAt(GetNode<Camera3D>("Camera"));
                actor.SetSpeaking(true, VisemeTrack.FromText(_say, _locale, seconds));
            }
        }
    }

    private static void Hold(Node3D npc, string clip, double time)
    {
        if (npc.GetNodeOrNull<AnimationPlayer>("Model/AnimationPlayer") is not { } player || !player.HasAnimation(clip))
        {
            return;
        }

        player.Play(clip);
        player.Seek(time, true);
        player.Pause();
    }

    private void AddChair(Vector3 at)
    {
        var wood = new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.13f, 0.08f), Roughness = 0.5f };
        var seat = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.46f, 0.05f, 0.46f), Material = wood }, Position = at + new Vector3(0, 0.425f, 0.02f) };
        var back = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.44f, 0.5f, 0.04f), Material = wood }, Position = at + new Vector3(0, 0.7f, -0.22f) };
        AddChild(seat);
        AddChild(back);
    }

    private void Frame(string view, Vector3 origin, float height, int count, bool seated)
    {
        var cam = GetNode<Camera3D>("Camera");
        var mid = seated ? 0.75f : height * 0.52f;
        var target = origin + new Vector3(0, mid, 0);
        Vector3 eye;
        switch (view)
        {
            case "front":
                eye = target + new Vector3(0, 0.05f, 4.4f);
                break;
            case "side":
                eye = target + new Vector3(-4.4f, 0.05f, 0);
                break;
            case "back":
                eye = target + new Vector3(0, 0.05f, -4.4f);
                break;
            case "face":
                target = origin + new Vector3(0, (seated ? 1.12f : height) - 0.13f, 0);
                eye = target + new Vector3(0.18f, 0.02f, 0.62f);
                cam.Fov = 30;
                break;
            case "mouth":
                target = origin + new Vector3(0, (seated ? 1.12f : height) - 0.2f, 0);
                eye = target + new Vector3(0.08f, 0.02f, 0.5f);
                cam.Fov = 24;
                break;
            case "lineup":
                eye = target + new Vector3(0, 0.15f, 2.2f + (count * 0.62f));
                break;
            default:
                eye = target + new Vector3(2.6f, 0.35f, 3.4f);
                break;
        }

        cam.LookAtFromPosition(eye, target, Vector3.Up);
    }

    private static Dictionary<string, string> ParseArgs(string[] raw)
    {
        return raw.Where(a => a.StartsWith("--", System.StringComparison.Ordinal))
            .Select(a => a[2..].Split('=', 2))
            .GroupBy(p => p[0])
            .ToDictionary(g => g.Key, g => g.Last().Length > 1 ? g.Last()[1] : string.Empty);
    }
}
