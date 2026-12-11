using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;

namespace Concessionaire.Game.Dev;

/// <summary>
/// Dev-only viewer for the party NPC models. Reads user arguments, places the characters and
/// frames a camera, for use with the screenshot runner:
/// <c>godot --path game -- --scene=res://scenes/dev/npc_preview.tscn --shot=PATH --npcs=yassin --view=tq --pose=stand</c>.
/// <c>--npcs</c> is a comma list of ids (<c>nadia</c> included; default: all five), <c>--view</c> is
/// front, side, back, tq, face, mouth or lineup (a prop id such as <c>nawal/earring_single</c> gets a close-up), <c>--pose</c> stand or seat, <c>--env</c> studio or villa
/// (the grand hall's own lights; <c>--spot=x,z</c> moves the group), <c>--time</c> the second of the idle to hold, and
/// <c>--anim</c> another clip to hold instead (<c>Talk_A</c>, <c>Talk_Seated_A</c>, <c>Idle_Stand_LookAway</c>...).
/// </summary>
public partial class NpcPreview : Node3D
{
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

            var npc = scene.Instantiate<Node3D>();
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
            tallest = Mathf.Max(tallest, id switch { "yassin" => 1.8f, "gamal" => 1.78f, "samir" => 1.72f, "fouad" => 1.66f, _ => 1.62f });
        }

        Frame(view, origin, tallest, ids.Length, seated);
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
