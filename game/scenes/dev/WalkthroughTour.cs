using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Concessionaire.Game.Dev;

/// <summary>
/// Dev-only route test for the villa walkthrough. With the user argument <c>--tour</c> it drives
/// the walker along navmesh paths through every built doorway and up the main stair, prints each
/// leg (or where it got stuck) and the frame times seen on the way, then quits. <c>--scale=1.3333</c>
/// renders 3D at that multiple of the window, e.g. 2560x1440 from a 1920x1080 window.
/// </summary>
public partial class WalkthroughTour : Node
{
    private static readonly string[] Route =
    [
        "Entry_hall_from_service", "Entry_hall_from_library", "Entry_library_from_hall",
        "NpcSpot_library_map_table", "NpcSpot_library_window", "NpcSpot_library_stair_head",
        "NpcSpot_library_ladder", "NpcSpot_library_corner_bay", "Entry_winter_garden_from_library", "Entry_hall_from_library",
        "Entry_salon_from_hall", "NpcSpot_salon_console", "Entry_salon_behind_cloth", "NpcSpot_salon_dining_door", "NpcSpot_salon_dais_step",
        "Entry_salon_from_hall",
        "NpcSpot_hall_stair_foot", "NpcSpot_hall_landing", "Entry_games_from_gallery", "Entry_hall_stair_head_west",
        "NpcSpot_hall_gallery_west", "Entry_upper_from_gallery", "NpcSpot_upper_corridor_window", "Entry_archive_from_corridor",
        "Entry_office_from_landing", "NpcSpot_office_window", "Entry_map_room_from_corridor", "Entry_workshop_from_corridor",
    ];

    private readonly List<double> _frameTimes = [];
    private double _gpuMs;
    private double _cpuMs;
    private int _samples;
    private WalkthroughController _walker = null!;

    public override async void _Ready()
    {
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--tour") < 0)
        {
            QueueFree();
            return;
        }

        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
        var scaleArg = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--scale=", System.StringComparison.Ordinal));
        if (scaleArg is not null)
        {
            GetViewport().Scaling3DScale = float.Parse(scaleArg[8..], System.Globalization.CultureInfo.InvariantCulture);
        }

        _walker = GetNode<WalkthroughController>("../Player");
        _walker.SetPhysicsProcess(false);
        GetTree().Root.FindChild("PrologueStairGate", true, false)?.QueueFree();
        var map = _walker.GetWorld3D().NavigationMap;
        while (NavigationServer3D.MapGetIterationId(map) == 0
            || NavigationServer3D.MapGetClosestPoint(map, _walker.GlobalPosition) == Vector3.Zero)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        }

        var failures = 0;
        foreach (var name in Route)
        {
            if (GetTree().Root.FindChild(name, true, false) is not Node3D target)
            {
                GD.Print($"MISSING {name}");
                failures++;
                continue;
            }

            var reached = await Walk(map, target.GlobalPosition);
            GD.Print($"{(reached ? "reached" : "STUCK  ")} {name} at {_walker.GlobalPosition:F1}");
            if (!reached)
            {
                failures++;
                _walker.GlobalPosition = target.GlobalPosition + Vector3.Up * 0.05f;
            }
        }

        var sorted = _frameTimes.Skip(30).OrderBy(t => t).ToList();
        if (sorted.Count > 0)
        {
            var mean = sorted.Average();
            var low = sorted[(int)(sorted.Count * 0.99) - 1];
            var size = GetViewport().GetVisibleRect().Size * GetViewport().Scaling3DScale;
            GD.Print($"Tour at {size.X:0}x{size.Y:0} (3D): {1.0 / mean:0.0} fps average ({mean * 1000:0.00} ms), "
                + $"1% low {1.0 / low:0.0} fps over {sorted.Count} frames; render GPU {_gpuMs / _samples:0.00} ms, "
                + $"CPU {_cpuMs / _samples:0.00} ms");
        }

        GD.Print($"Tour done: {failures} problem(s)");
        GetTree().Quit(failures);
    }

    public override void _Process(double delta)
    {
        _frameTimes.Add(delta);
        var rid = GetViewport().GetViewportRid();
        _gpuMs += RenderingServer.ViewportGetMeasuredRenderTimeGpu(rid);
        _cpuMs += RenderingServer.ViewportGetMeasuredRenderTimeCpu(rid);
        _samples++;
    }

    private async System.Threading.Tasks.Task<bool> Walk(Rid map, Vector3 goal)
    {
        var path = NavigationServer3D.MapGetPath(map, _walker.GlobalPosition, goal, true);
        var corner = 1;
        var best = float.MaxValue;
        var sinceProgress = 0.0;
        while (corner < path.Length)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            var delta = (float)GetPhysicsProcessDeltaTime();
            var to = path[corner] - _walker.GlobalPosition;
            to.Y = 0f;
            if (to.Length() < 0.25f)
            {
                corner++;
                best = float.MaxValue;
                continue;
            }

            _walker.Rotation = new Vector3(0f, Mathf.Atan2(-to.X, -to.Z), 0f);
            _walker.Move(new Vector2(0f, -1f), true, delta);
            sinceProgress = to.Length() < best - 0.05f ? 0.0 : sinceProgress + delta;
            best = Mathf.Min(best, to.Length());
            if (sinceProgress > 3.0)
            {
                return false;
            }
        }

        return _walker.GlobalPosition.DistanceTo(goal) < 0.9f;
    }
}
