using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Game.Audio;
using Godot;

namespace Concessionaire.Game.Dev;

/// <summary>
/// Dev-only companion of the walk round the outside of the villa. It always adds the sound of the rain. With the
/// user argument <c>--tour</c> it also walks the player, with the real physics, from the street gate to the front
/// door, round the west garden to the terrace, down to the river gate, through the service yard and back, tries the
/// terrace doors and the street's barriers, prints each leg (or where it got stuck, fell or was jolted) and the
/// frame times seen on the way, then quits. <c>--tour=arrival</c> walks only from the street to the front door, at
/// walking pace: for recording.
/// </summary>
public partial class OutsideTour : Node
{
    // Villa coordinates: x east, y north. The heights come from the ground.
    private static readonly Leg[] Legs =
    [
        new("street to gate", [new(1.2f, -57f), new(-0.4f, -28f), new(-0.7f, -19.5f)]),
        new("gate to front door", [new(-0.7f, -17.4f), new(-2.6f, -14.6f), new(-2.6f, -12.6f), new(0f, -10.6f), new(0f, -7.2f)]),
        new("front door to west garden", [new(0f, -10.6f), new(-2.6f, -12.6f), new(-5.5f, -9.2f), new(-8.5f, -8.2f), new(-11.5f, -9.4f), new(-14.5f, -9.4f), new(-18f, -7.2f)]),
        new("west garden to terrace", [new(-20.6f, -3.2f), new(-20.6f, 17.4f), new(-20.2f, 20f), new(-18f, 20f), new(-15.5f, 20f)]),
        new("along the terrace", [new(-6f, 20.5f), new(0f, 21.5f), new(7f, 21.6f), new(17f, 21.9f), new(20.8f, 21.9f)]),
        new("service yard and back", [new(24f, 20.6f), new(28.2f, 19.2f), new(28.8f, 16f), new(28.8f, 8f), new(28.6f, -6f), new(28.6f, -15.5f), new(28.8f, 8f), new(28.8f, 17.5f), new(24f, 20.6f), new(20.8f, 21.9f)]),
        new("terrace to river gate", [new(17f, 21.9f), new(0f, 21.6f), new(0f, 26.5f), new(0f, 36f), new(0f, 46.8f)]),
        new("kiosk", [new(0f, 36f), new(9.5f, 36f), new(12.5f, 36f), new(12.5f, 38f), new(12.5f, 36f)]),
        new("lower garden to terrace", [new(0f, 36f), new(-25.2f, 36f), new(-25.2f, 22.6f), new(-22.2f, 21.8f), new(-20.2f, 20f), new(-15.5f, 20f)]),
        new("terrace back to front door", [new(-18f, 20f), new(-20.2f, 20f), new(-20.6f, 17.4f), new(-20.6f, -3.2f), new(-18f, -7.2f), new(-14.5f, -9.4f), new(-11.5f, -9.4f), new(-8.5f, -8.2f), new(-5.5f, -9.2f), new(-2.6f, -12.6f), new(0f, -10.6f), new(0f, -7.2f)]),
        new("front door to street", [new(0f, -10.6f), new(-2.6f, -12.6f), new(-2.6f, -14.6f), new(-0.7f, -17.4f), new(-0.7f, -25f)]),
        new("into the west barrier", [new(-60f, -25f)], Closed: true),
        new("into the east barrier", [new(60f, -25f)], Closed: true),
        new("into the side street's barrier", [new(2.5f, -25f), new(2.5f, -100f)], Closed: true),
    ];

    private readonly List<double> _frameTimes = [];
    private double _biggestStep;
    private WalkthroughController _walker = null!;
    private Camera3D _camera = null!;

    public override async void _Ready()
    {
        AddChild(new RainAmbience(GetNode("../RainSpots").GetChildren().OfType<Node3D>()));
        var tour = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--tour", System.StringComparison.Ordinal));
        SetProcess(tour is not null);
        if (tour is null)
        {
            return;
        }

        var arrival = tour == "--tour=arrival";
        DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
        DisplayServer.WindowSetSize(new Vector2I(1920, 1080));
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        _walker = GetNode<WalkthroughController>("../Player");
        _walker.SetPhysicsProcess(false);
        _camera = _walker.GetNode<Camera3D>("Camera");
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);

        var legs = arrival ? Legs.Take(2) : Legs;
        Place(Legs[0].Points[0]);
        var failures = 0;
        foreach (var leg in legs)
        {
            _biggestStep = 0;
            var reached = await Walk(leg.Points, run: !arrival);
            var at = _walker.GlobalPosition;
            var ok = reached != leg.Closed && at.Y > -4f;
            failures += ok ? 0 : 1;
            var what = (reached, leg.Closed) switch
            {
                (true, false) => "reached",
                (false, true) => "held   ",
                (true, true) => "OPEN   ",
                _ => "STUCK  ",
            };
            GD.Print(string.Create(CultureInfo.InvariantCulture,
                $"{what} {leg.Name}: at ({at.X:0.0}, {-at.Z:0.0}), height {at.Y:0.00}, biggest step in a tick {_biggestStep:0.000} m"));
            if (!reached && !leg.Closed)
            {
                Place(leg.Points[^1]);
            }
            else if (leg.Closed)
            {
                Place(new(-0.7f, -25f));
            }
        }

        if (arrival)
        {
            await ToSignal(GetTree().CreateTimer(1.5), SceneTreeTimer.SignalName.Timeout);
        }

        var sorted = _frameTimes.Skip(60).OrderBy(t => t).ToList();
        if (sorted.Count > 100)
        {
            var mean = sorted.Average();
            var low = sorted[(int)(sorted.Count * 0.99) - 1];
            GD.Print(string.Create(CultureInfo.InvariantCulture,
                $"Outside tour at {GetWindow().Size.X}x{GetWindow().Size.Y}: {1.0 / mean:0.0} fps average ({mean * 1000:0.00} ms), 1% low {1.0 / low:0.0} fps over {sorted.Count} frames"));
        }

        GD.Print($"Outside tour done: {failures} problem(s)");
        GetTree().Quit(failures);
    }

    public override void _Process(double delta) => _frameTimes.Add(delta);

    /// <summary>Sets the walker down on the ground at a place, for the start and after a leg that failed.</summary>
    private void Place(Vector2 at)
    {
        var from = new Vector3(at.X, 2.2f, -at.Y);
        var ray = PhysicsRayQueryParameters3D.Create(from, from + Vector3.Down * 8f, _walker.CollisionMask, [_walker.GetRid()]);
        var hit = _walker.GetWorld3D().DirectSpaceState.IntersectRay(ray);
        var height = hit.TryGetValue("position", out var p) ? p.AsVector3().Y : 0f;
        _walker.GlobalPosition = new Vector3(at.X, height + 0.03f, -at.Y);
        _walker.Velocity = Vector3.Zero;
    }

    /// <summary>Walks through the points, turning as a person would. False when no headway is made for two seconds.</summary>
    private async Task<bool> Walk(IReadOnlyList<Vector2> points, bool run)
    {
        foreach (var point in points)
        {
            var goal = new Vector3(point.X, 0f, -point.Y);
            var best = float.MaxValue;
            var still = 0.0;
            while (true)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                var delta = (float)GetPhysicsProcessDeltaTime();
                var to = goal - _walker.GlobalPosition;
                to.Y = 0f;
                if (to.Length() < 0.35f)
                {
                    break;
                }

                still = to.Length() < best - 0.02f ? 0.0 : still + delta;
                best = Mathf.Min(best, to.Length());
                if (still > 2.0 || _walker.GlobalPosition.Y < -4f)
                {
                    return false;
                }

                var turn = Mathf.AngleDifference(_walker.Rotation.Y, Mathf.Atan2(-to.X, -to.Z));
                var rate = run ? 5f : 1.1f;
                _walker.RotateY(Mathf.Clamp(turn * 3f, -rate, rate) * delta);
                _camera.Rotation = new Vector3(Mathf.MoveToward(_camera.Rotation.X, 0.07f, 0.1f * delta), 0f, 0f);
                var way = _walker.Basis.Inverse() * to.Normalized();
                var before = _walker.GlobalPosition.Y;
                _walker.Move(new Vector2(way.X, way.Z), run, delta);
                _biggestStep = Mathf.Max(_biggestStep, Mathf.Abs(_walker.GlobalPosition.Y - before));
            }
        }

        return true;
    }

    /// <param name="Name">What the leg is, for the log.</param>
    /// <param name="Points">Places to pass, in villa coordinates.</param>
    /// <param name="Closed">Whether the way must be shut: getting there is the failure.</param>
    private sealed record Leg(string Name, Vector2[] Points, bool Closed = false);
}
