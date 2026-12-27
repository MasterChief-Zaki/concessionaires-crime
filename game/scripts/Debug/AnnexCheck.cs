using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Game.Levels.Annex;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// Checks the annex (scenes/dev/annex_check.tscn), on the keys alone but for where each part starts:
/// <c>--walk</c> opens every door by hand and walks the layout's routes; <c>--shots=FOLDER</c> saves pictures.
/// </summary>
public partial class AnnexCheck : Node
{
    /// <summary>Name, eye and target in plan metres (x, y, z), and the hour.</summary>
    private static readonly (string Name, double[] Eye, double[] To, double Hour, string Open)[] Views =
    [
        ("01_start", [6.55, -5.10, 1.58], [4.73, -2.77, 1.45], 10.83, ""),
        ("02_first_door", [6.0, -4.3, 1.58], [6.0, 10, 1.75], 12.0, "small_room"),
        ("03_room_door_open", [6.55, -5.10, 1.58], [5.0, -3.0, 1.4], 10.9, "small_room"),
        ("04_axis", [6.0, -1.7, 1.58], [6.0, 10, 1.9], 11.5, "small_room"),
        ("05_hall", [5.35, 9.0, 1.5], [7.6, 16.9, 1.8], 11.7, "small_room"),
        ("06_court_back", [6.0, 11.0, 1.58], [6.0, -3.0, 1.6], 11.5, "small_room"),
        ("07_long_room", [-3.6, 9.0, 1.58], [-5.8, 0.6, 1.2], 12.0, "long_room"),
        ("08_bath", [15.7, 3.9, 1.58], [16.5, 0.0, 1.4], 12.6, ""),
        ("09_passage", [9.0, -4.0, 1.58], [17.0, -3.9, 1.5], 11.5, ""),
        ("10_yard", [-1.2, 11.2, 1.58], [-0.6, 18.0, 1.4], 12.2, "yard"),
        ("11_west_walk", [-1.35, -1.6, 1.58], [-1.2, 10, 1.6], 11.0, ""),
        ("12_office", [14.2, 6.2, 1.58], [17.6, 7.6, 1.2], 11.5, ""),
    ];

    private AnnexScene _annex = null!;
    private bool _failed;

    public override async void _Ready()
    {
        _annex = GetNode<AnnexScene>("Annex");
        await Frames(20);
        var folder = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--shots=", System.StringComparison.Ordinal))?["--shots=".Length..];
        if (folder is null)
        {
            await Walk();
        }
        else
        {
            await Shoot(folder);
        }

        GD.Print(_failed ? "[annex] FAILED" : "[annex] passed");
        GetTree().Quit(_failed ? 1 : 0);
    }

    private async Task Walk()
    {
        await UseDoor("small_room", new Vector2(6.0f, -3.9f), 0, true);
        await UseDoor("small_room", new Vector2(4.9f, -1.4f), 180, false);
        await UseDoor("small_room", new Vector2(6.0f, -1.5f), 180, true);
        await UseDoor("long_room", new Vector2(-1.6f, 4.7f), 90, true);
        await UseDoor("bath", new Vector2(15.75f, 3.6f), 0, false);
        await UseDoor("bath", new Vector2(13.7f, 3.8f), -90, true);
        await UseDoor("yard", new Vector2(-1.35f, 9.0f), 0, true);
        foreach (var route in _annex.Layout.GetProperty("routes").EnumerateObject())
        {
            var points = route.Value.EnumerateArray().Select(p => new Vector2(p[0].GetSingle(), p[1].GetSingle())).ToList();
            await Follow(route.Name, points, route.Name.StartsWith("slow", System.StringComparison.Ordinal) ? 0.35f : 1f);
        }

        await Follow("yard", [new(-1.35f, 8.8f), new(-1.3f, 10.8f), new(-1.4f, 14f), new(0.0f, 18.6f)], 1f);
        await Follow("bath", [new(13.5f, 3.75f), new(15.6f, 3.6f), new(15.95f, 2.9f), new(15.9f, 1.6f)], 1f);
    }

    /// <summary>Stands before a door, looks at it and presses the interact key.</summary>
    private async Task UseDoor(string name, Vector2 from, float heading, bool open)
    {
        var door = _annex.Doors[name];
        _annex.Investigator.PlaceAt(AnnexScene.FromPlan(from.X, from.Y, 0.02), Mathf.DegToRad(heading), -0.1f);
        await Frames(10);
        var focus = _annex.Investigator.Focus;
        Input.ParseInputEvent(new InputEventAction { Action = "interact", Pressed = true });
        await Frames(2);
        Input.ParseInputEvent(new InputEventAction { Action = "interact", Pressed = false });
        await Frames(130);
        Report(focus == door && door.IsOpen == open, $"door {name} {(open ? "opens" : "shuts")} by hand (in view: {focus?.Name})");
    }

    private async Task Follow(string name, List<Vector2> points, float push)
    {
        var him = _annex.Investigator;
        var first = points[1] - points[0];
        him.PlaceAt(AnnexScene.FromPlan(points[0].X, points[0].Y, 0.02), Mathf.Atan2(-first.X, first.Y));
        var (next, seconds, metres, still) = (1, 0.0, 0f, 0);
        var last = him.GlobalPosition;
        while (next < points.Count && still < 180 && him.GlobalPosition.Y > -1f)
        {
            var to = AnnexScene.FromPlan(points[next].X, points[next].Y) - him.GlobalPosition;
            to.Y = 0;
            var off = Mathf.Wrap(Mathf.Atan2(-to.X, -to.Z) - him.Rotation.Y, -Mathf.Pi, Mathf.Pi);
            him.RotateY(Mathf.Clamp(off, -0.053f, 0.053f));
            Input.ActionPress("move_forward", Mathf.Abs(off) > 0.9f ? 0.25f : push);
            await Frames(1);
            var step = (him.GlobalPosition - last).Length();
            (last, metres, seconds) = (him.GlobalPosition, metres + step, seconds + (1.0 / Engine.PhysicsTicksPerSecond));
            still = step < 0.002f ? still + 1 : 0;
            next += to.Length() < 0.22f ? 1 : 0;
        }

        Input.ActionRelease("move_forward");
        Report(next == points.Count, string.Create(CultureInfo.InvariantCulture, $"route {name}: point {next} of {points.Count}, {metres:0.0} m in {seconds:0} s, ends at ({last.X:0.0}, {-last.Z:0.0}, {last.Y:0.00})"));
    }

    private async Task Shoot(string folder)
    {
        _annex.Investigator.InputEnabled = false;
        await Frames(60);
        foreach (var view in Views)
        {
            foreach (var (name, door) in _annex.Doors)
            {
                door.SetOpen(name == view.Open || name == "bath", atOnce: true);
            }

            _annex.Sun.Hour = view.Hour;
            var eye = AnnexScene.FromPlan(view.Eye[0], view.Eye[1], view.Eye[2]);
            var to = AnnexScene.FromPlan(view.To[0], view.To[1], view.To[2]) - eye;
            _annex.Investigator.PlaceAt(eye - (Vector3.Up * 1.58f), Mathf.Atan2(-to.X, -to.Z), Mathf.Atan2(to.Y, new Vector2(to.X, to.Z).Length()));
            await Frames(200);
            GetViewport().GetTexture().GetImage().SaveJpg($"{folder}/{view.Name}.jpg", 0.92f);
            GD.Print($"[annex] {view.Name}, {Engine.GetFramesPerSecond()} frames a second, {Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame):0} primitives, {Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed) / 1048576:0} MiB");
        }
    }

    private void Report(bool good, string what)
    {
        _failed |= !good;
        GD.Print($"[annex] {(good ? "ok" : "FAIL")} {what}");
    }

    private async Task Frames(int count)
    {
        for (var i = 0; i < count; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
    }
}
