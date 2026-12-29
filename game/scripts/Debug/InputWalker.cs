using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>How a <see cref="InputWalker.Walk"/> ended.</summary>
public enum WalkOutcome
{
    /// <summary>The walker reached the end of its path.</summary>
    Arrived,

    /// <summary>The walker made no headway for the stuck time and stopped short.</summary>
    Stuck,

    /// <summary>The walker left the tree under the walk (the scene changed, as at the top of the stair).</summary>
    Gone,
}

/// <summary>
/// TEST TOOL, not gameplay (debug builds only): walks a first-person walker the way a player with a gamepad would,
/// by holding the <c>move_*</c> and <c>look_*</c> actions, along a path on a navmesh of the scene it is in
/// (<see cref="AddNavmesh"/>). It never moves or turns the walker directly. Shared by the demo reel and the investigation drive's <c>--walk-route</c>.
/// </summary>
public sealed class InputWalker(Node host, Func<(CharacterBody3D Body, Camera3D Camera)> view, string logTag)
{
    /// <summary>Seconds with no headway before a walk counts as stuck.</summary>
    public const double DefaultStuckSeconds = 4;

    private const float StickRadiansPerSecond = 2.4f;
    private const float Deadzone = 0.2f;
    private static readonly string[] Actions = ["move_forward", "move_back", "move_left", "move_right", "look_left", "look_right", "look_up", "look_down"];

    private float _turn;
    private float _tilt;

    /// <summary>How far short of its goal the last walk stopped, when it was <see cref="WalkOutcome.Stuck"/>.</summary>
    public float LastShortfall { get; private set; }

    public static Vector2 PlanOf(Vector3 world) => new(world.X, -world.Z);

    public static Vector3 WorldOf(Vector2 plan, float y = 0) => new(plan.X, y, -plan.Y);

    public static void ReleaseAll()
    {
        foreach (var action in Actions)
        {
            Input.ActionRelease(action);
        }
    }

    /// <summary>The length of the navmesh path from <paramref name="from"/> to the mesh point nearest <paramref name="to"/>; MaxValue with no path.</summary>
    public static float PathLength(Rid map, Vector3 from, Vector3 to)
    {
        var path = NavigationServer3D.MapGetPath(map, from, NavigationServer3D.MapGetClosestPoint(map, to), optimize: true);
        var length = 0f;
        for (var i = 1; i < path.Length; i++)
        {
            length += path[i].DistanceTo(path[i - 1]);
        }

        return path.Length == 0 ? float.MaxValue : length;
    }

    /// <summary>
    /// Bakes a navmesh from what stops the walker in <paramref name="scene"/> as it stands now, with the villa's own settings,
    /// and waits until its map can be asked for a way. The villa's saved mesh knows the rooms, not the people in them. That
    /// one may be on the world's map, so this one has a map of its own. A <paramref name="tight"/> mesh takes twice as long
    /// and leads wherever the walker fits, also past somebody in a corridor, who leaves 12 cm to spare.
    /// </summary>
    public async Task<Rid> AddNavmesh(Node scene, string name, bool tight = false)
    {
        var began = Time.GetTicksMsec();
        var mesh = (NavigationMesh)GD.Load<NavigationMesh>(PrologueTestDriver.NavmeshPath).Duplicate();
        if (tight)
        {
            (mesh.CellSize, mesh.AgentRadius) = (0.05f, 0.25f);
        }

        var bodies = new NavigationMeshSourceGeometryData3D();
        NavigationServer3D.ParseSourceGeometryData(mesh, bodies, scene);
        NavigationServer3D.BakeFromSourceGeometryData(mesh, bodies);
        var map = NavigationServer3D.MapCreate();
        NavigationServer3D.MapSetCellSize(map, mesh.CellSize);
        NavigationServer3D.MapSetCellHeight(map, mesh.CellHeight);
        NavigationServer3D.MapSetActive(map, true);
        var region = new NavigationRegion3D { Name = name, NavigationMesh = mesh };
        region.SetNavigationMap(map);
        region.TreeExited += () => NavigationServer3D.FreeRid(map);
        scene.AddChild(region);
        while (NavigationServer3D.MapGetIterationId(map) == 0 || NavigationServer3D.MapGetClosestPoint(map, view().Body.GlobalPosition) == Vector3.Zero)
        {
            await PhysicsFrame();
        }

        GD.Print($"[{logTag}] {name}: {mesh.GetPolygonCount()} polygons of {scene.Name} in {Time.GetTicksMsec() - began} ms");
        return map;
    }

    /// <summary>
    /// Walks up to <paramref name="target"/> on the navmesh, to the nearest spot from which the interact ray reaches
    /// it, and looks at it. Only input: no placement. Throws <see cref="WalkFailure"/> when no spot reaches it, when the
    /// view does not end on it, and (with <paramref name="failWhenStuck"/>) when the walk there stops short. It aims at
    /// <paramref name="aimAt"/> when given, else at a person's face, or the centre of a prop's bounds.
    /// </summary>
    public async Task Approach(Rid map, Interactable target, string what, string? standMarker = null, bool failWhenStuck = false, double stuckSeconds = DefaultStuckSeconds, Vector3? aimAt = null)
    {
        var reasons = new Dictionary<string, int>(StringComparer.Ordinal);
        void Reject(string why) => reasons[why] = reasons.GetValueOrDefault(why) + 1;
        var body = view().Body;
        var bounds = Interactable.Bounds(target);
        var aim = aimAt ?? (target is CaseNpc npc ? npc.FacePoint : target.GlobalTransform * bounds.GetCenter());
        var space = body.GetWorld3D().DirectSpaceState;
        var best = (Spot: Vector3.Zero, Cost: float.MaxValue);
        foreach (var distance in new[] { 1.25f, 1.5f, 1.0f, 1.75f })
        {
            for (var i = 0; i < 24; i++)
            {
                var angle = Mathf.Tau * i / 24;
                // At the target's own height, so the nearest mesh is the floor it stands on (upstairs too), not the walker's.
                var flat = target.GlobalPosition + (new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * distance);
                var onMesh = NavigationServer3D.MapGetClosestPoint(map, flat);
                if (new Vector2(onMesh.X - flat.X, onMesh.Z - flat.Z).Length() > 0.15f)
                {
                    Reject("off mesh");
                    continue;
                }

                var eye = onMesh + (Vector3.Up * 1.58f);
                if (eye.DistanceTo(aim) > Interactable.Reach - 0.2f)
                {
                    Reject("out of reach");
                    continue;
                }

                var query = PhysicsRayQueryParameters3D.Create(eye, aim, Interactable.WorldLayer | Interactable.ReachLayer);
                query.Exclude = [body.GetRid()];
                var hit = space.IntersectRay(query);
                if (hit.Count == 0 || !Owns(target, hit["collider"].AsGodotObject() as Node))
                {
                    Reject(hit.Count == 0 ? "ray hit nothing" : $"ray hit {(hit["collider"].AsGodotObject() as Node)?.Name}");
                    continue;
                }

                // For a spot nobody can walk to the server gives the way to the nearest they can.
                if (NavigationServer3D.MapGetPath(map, body.GlobalPosition, onMesh, optimize: true) is not [.., var end] || end.DistanceTo(onMesh) > 0.1f)
                {
                    Reject("no way there");
                    continue;
                }

                var cost = PathLength(map, body.GlobalPosition, onMesh);
                if (cost < best.Cost)
                {
                    best = (onMesh, cost);
                }
            }
        }

        GD.Print($"[{logTag}] stand search for {what}: {string.Join(", ", reasons.Select(r => $"{r.Key} x{r.Value}"))}");
        if (best.Cost == float.MaxValue && standMarker is not null && InvestigationScene.Current?.FindChild(standMarker, true, false) is Node3D marker)
        {
            GD.Print($"[{logTag}] standing at the authored {standMarker} instead");
            best = (marker.GlobalPosition, 0);
        }

        Require(best.Cost < float.MaxValue, $"no spot on the navmesh reaches {what}");
        var outcome = await Walk(map, best.Spot, stuckSeconds: stuckSeconds);
        if (failWhenStuck && outcome != WalkOutcome.Arrived)
        {
            var at = body.GlobalPosition;
            throw new WalkFailure($"the walk to {what} {(outcome == WalkOutcome.Stuck ? $"got stuck {LastShortfall:0.00} m short" : "lost the walker")}, at ({at.X:0.00}, {at.Z:0.00}) heading for ({best.Spot.X:0.00}, {best.Spot.Z:0.00})");
        }

        await LookAt(aim);
        var player = (InvestigatorController)body;
        for (var i = 0; i < 6 && !ReferenceEquals(player.Focus, target); i++)
        {
            // The ray met something else first (an edge of the reach volume): settle the view a little lower.
            await LookAt(aim + (Vector3.Down * 0.08f * (i + 1)));
        }

        Require(ReferenceEquals(player.Focus, target), $"looking at {what} does not focus it (focus {player.Focus?.Name})");
    }

    /// <summary>
    /// Walks the navmesh path to <paramref name="goal"/> as a person would: steering smoothly toward a point a little
    /// way along the path, easing in and out of the walk, slowing for sharp turns. Stops short, Stuck, after
    /// <paramref name="stuckSeconds"/> with no headway.
    /// </summary>
    public async Task<WalkOutcome> Walk(Rid map, Vector3 goal, float pace = 0.78f, double stuckSeconds = DefaultStuckSeconds)
    {
        var body = view().Body;
        var raw = NavigationServer3D.MapGetPath(map, body.GlobalPosition, goal, optimize: true);
        if (raw.Length == 0)
        {
            GD.PushWarning($"[{logTag}] no path to {goal}");
            return WalkOutcome.Arrived;
        }

        return await WalkVia([.. raw.Skip(raw.Length > 1 ? 1 : 0).Select(PlanOf)], pace, stuckSeconds);
    }

    /// <summary>The same walk through points of the plan, for ground that has no navmesh.</summary>
    public async Task<WalkOutcome> WalkVia(IReadOnlyList<Vector2> points, float pace = 0.78f, double stuckSeconds = DefaultStuckSeconds)
    {
        var body = view().Body;
        var goal = points[^1];
        List<Vector2> path = [PlanOf(body.GlobalPosition), .. points];
        var segment = 0;
        var forward = 0f;
        var stuck = (Distance: float.MaxValue, At: 0.0);
        var clock = 0.0;
        var outcome = WalkOutcome.Arrived;
        while (true)
        {
            if (!GodotObject.IsInstanceValid(body) || !body.IsInsideTree())
            {
                ReleaseAll();
                return WalkOutcome.Gone;
            }

            var dt = (float)host.GetPhysicsProcessDeltaTime();
            clock += dt;
            var pos = PlanOf(body.GlobalPosition);
            segment = Advance(path, segment, pos);
            var remaining = Remaining(path, segment, pos);
            if (remaining < 0.18f)
            {
                break;
            }

            if (remaining < stuck.Distance - 0.05f)
            {
                stuck = (remaining, clock);
            }
            else if (clock - stuck.At > stuckSeconds)
            {
                GD.PushWarning($"[{logTag}] stuck {remaining:0.00} m short of {goal}; going on.");
                LastShortfall = remaining;
                outcome = WalkOutcome.Stuck;
                break;
            }

            // Held up by a corner the view cuts: look at the way just before the feet instead.
            var ahead = Ahead(path, segment, pos, Mathf.Min(clock - stuck.At > 1 ? 0.4f : 1.5f, remaining));
            var yaw = YawTo(ahead);
            var wantTurn = Mathf.Clamp(yaw * 1.8f, -0.95f, 0.95f);
            _turn = Mathf.Lerp(_turn, wantTurn, 1f - Mathf.Exp(-7f * dt));
            var wantTilt = Mathf.Clamp((-0.06f - Pitch()) * 2f, -0.5f, 0.5f);
            _tilt = Mathf.Lerp(_tilt, wantTilt, 1f - Mathf.Exp(-6f * dt));
            var wantForward = pace * Mathf.Clamp(remaining / 1.1f, 0.22f, 1f) * Mathf.Clamp(1f - (Mathf.Abs(yaw) / 1.1f), 0f, 1f);
            forward = Mathf.MoveToward(forward, wantForward, dt * (wantForward > forward ? 0.9f : 1.6f));
            Hold(_turn, _tilt, forward);
            await PhysicsFrame();
        }

        // Ease to a stop rather than halting dead.
        for (var t = 0f; t < 0.25f; t += (float)host.GetPhysicsProcessDeltaTime())
        {
            if (!GodotObject.IsInstanceValid(body) || !body.IsInsideTree())
            {
                break;
            }

            _turn *= 0.85f;
            _tilt *= 0.85f;
            forward *= 0.8f;
            Hold(_turn, _tilt, forward);
            await PhysicsFrame();
        }

        _turn = _tilt = 0;
        ReleaseAll();
        return outcome;
    }

    /// <summary>Turns the view, yaw and pitch, smoothly onto <paramref name="point"/>.</summary>
    public async Task LookAt(Vector3 point)
    {
        var clock = 0.0;
        while (clock < 7)
        {
            var dt = (float)host.GetPhysicsProcessDeltaTime();
            clock += dt;
            var eye = view().Camera.GlobalPosition;
            var to = point - eye;
            var yaw = YawTo(PlanOf(point));
            var pitch = Mathf.Atan2(to.Y, new Vector2(to.X, to.Z).Length()) - Pitch();
            if (Mathf.Abs(yaw) < 0.012f && Mathf.Abs(pitch) < 0.012f && Mathf.Abs(_turn) < 0.05f && Mathf.Abs(_tilt) < 0.05f)
            {
                break;
            }

            _turn = Mathf.Lerp(_turn, Mathf.Clamp(yaw * 2.4f, -0.9f, 0.9f), 1f - Mathf.Exp(-7f * dt));
            _tilt = Mathf.Lerp(_tilt, Mathf.Clamp(pitch * 2.4f, -0.6f, 0.6f), 1f - Mathf.Exp(-7f * dt));
            Hold(_turn, _tilt, 0);
            await PhysicsFrame();
        }

        _turn = _tilt = 0;
        ReleaseAll();
        await PhysicsFrame();
    }

    /// <summary>
    /// The centre of <paramref name="target"/>'s reach volume, the box the interact ray must meet; its bounds' centre when
    /// it has none. (A prop's bounds take in its key light, whose range can lift their centre clear of the prop.)
    /// </summary>
    public static Vector3 ReachCentre(Interactable target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target.GetNodeOrNull<CollisionShape3D>("Reach/Shape") is { } shape
            ? shape.GlobalPosition
            : target.GlobalTransform * Interactable.Bounds(target).GetCenter();
    }

    private static bool Owns(Interactable target, Node? node)
    {
        for (var n = node; n is not null; n = n.GetParent())
        {
            if (ReferenceEquals(n, target))
            {
                return true;
            }
        }

        return false;
    }

    private static void Require(bool condition, string failure)
    {
        if (!condition)
        {
            throw new WalkFailure(failure);
        }
    }

    /// <summary>The camera's pitch, radians, positive up.</summary>
    private float Pitch()
    {
        var forward = -view().Camera.GlobalBasis.Z;
        return Mathf.Asin(Mathf.Clamp(forward.Y, -1f, 1f));
    }

    /// <summary>The signed yaw (radians) from the body's facing to a plan point; positive is to the left.</summary>
    private float YawTo(Vector2 plan)
    {
        var body = view().Body;
        var forward = -body.GlobalBasis.Z;
        var to = WorldOf(plan) - body.GlobalPosition;
        return new Vector2(forward.X, forward.Z).AngleTo(new Vector2(to.X, to.Z)) * -1f;
    }

    /// <summary>
    /// Holds the look and move sticks so the walker turns at <paramref name="yawRate"/> and <paramref name="pitchRate"/>
    /// radians a second and walks at <paramref name="forward"/> of full speed: the stick values are chosen through the
    /// actions' radial deadzone, so the rates come out as asked.
    /// </summary>
    private static void Hold(float yawRate, float pitchRate, float forward)
    {
        var sensitivity = Mathf.Max(SettingsService.Instance.Current.MouseSensitivity, 0.05f);
        var look = new Vector2(-yawRate, -pitchRate) / (StickRadiansPerSecond * sensitivity);
        Stick(look, "look_left", "look_right", "look_up", "look_down");
        Stick(new Vector2(0, -forward), "move_left", "move_right", "move_forward", "move_back");
    }

    private static void Stick(Vector2 output, string negX, string posX, string negY, string posY)
    {
        foreach (var action in new[] { negX, posX, negY, posY })
        {
            Input.ActionRelease(action);
        }

        var length = Mathf.Min(output.Length(), 1f);
        if (length < 0.002f)
        {
            return;
        }

        var raw = output.Normalized() * (Deadzone + ((1f - Deadzone) * length));
        if (raw.X != 0)
        {
            Input.ActionPress(raw.X < 0 ? negX : posX, Mathf.Abs(raw.X));
        }

        if (raw.Y != 0)
        {
            Input.ActionPress(raw.Y < 0 ? negY : posY, Mathf.Abs(raw.Y));
        }
    }

    private static int Advance(List<Vector2> path, int segment, Vector2 pos)
    {
        // Move on to a later segment once the walker is nearer it than the current one.
        while (segment < path.Count - 2 && DistanceToSegment(path[segment + 1], path[segment + 2], pos) <= DistanceToSegment(path[segment], path[segment + 1], pos) + 0.05f)
        {
            segment++;
        }

        return segment;
    }

    private static float DistanceToSegment(Vector2 a, Vector2 b, Vector2 p) => p.DistanceTo(Closest(a, b, p));

    private static Vector2 Closest(Vector2 a, Vector2 b, Vector2 p)
    {
        var ab = b - a;
        var t = ab.LengthSquared() < 1e-6f ? 0f : Mathf.Clamp((p - a).Dot(ab) / ab.LengthSquared(), 0f, 1f);
        return a + (ab * t);
    }

    private static float Remaining(List<Vector2> path, int segment, Vector2 pos)
    {
        if (path.Count == 1)
        {
            return pos.DistanceTo(path[0]);
        }

        var on = Closest(path[segment], path[segment + 1], pos);
        var length = on.DistanceTo(path[segment + 1]) + pos.DistanceTo(on);
        for (var i = segment + 1; i < path.Count - 1; i++)
        {
            length += path[i].DistanceTo(path[i + 1]);
        }

        return length;
    }

    private static Vector2 Ahead(List<Vector2> path, int segment, Vector2 pos, float distance)
    {
        if (path.Count == 1)
        {
            return path[0];
        }

        var at = Closest(path[segment], path[segment + 1], pos);
        for (var i = segment; i < path.Count - 1; i++)
        {
            var leg = at.DistanceTo(path[i + 1]);
            if (leg >= distance)
            {
                return at + ((path[i + 1] - at).Normalized() * distance);
            }

            distance -= leg;
            at = path[i + 1];
        }

        return path[^1];
    }

    private async Task PhysicsFrame() => await host.ToSignal(host.GetTree(), SceneTree.SignalName.PhysicsFrame);
}

/// <summary>A walk that could not do what it was asked: no spot reaches the target, the walk stopped short, or the view missed it.</summary>
public sealed class WalkFailure(string message) : Exception(message);
