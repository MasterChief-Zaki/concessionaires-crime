using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Game.Player;
using Concessionaire.Game.Prologue;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// The drive's part about those who stand in the hall, and about what she carries among them: each of them stops her where
/// she sees them (<see cref="PeopleCheck"/>), none of them shuts a way she needs, and the tray, the glasses and her arms
/// stay within her own body, so that they go into nobody.
/// </summary>
public partial class PrologueTestDriver
{
    /// <summary>A short way past the stair is this much longer than the straight line at most.</summary>
    private const float Detour = 1.35f;

    /// <summary>The widest window there is, in which the most is seen at the sides.</summary>
    private const float WidestView = 21f / 9f;

    /// <summary>Every guest who stands stops a push from about a metre away, from every side she can come from.</summary>
    private async Task<bool> GuestsStopHer(PrologueScene scene)
    {
        await Frame();
        var guests = PeopleCheck.Standing(scene);
        var pushed = guests.Select(g => PeopleCheck.Push(scene.Player, g)).ToList();
        foreach (var fault in pushed.Select(p => p.Fault).OfType<string>())
        {
            GD.PushError($"[test-drive] FAIL: {fault}.");
        }

        if (guests.Count == 0)
        {
            GD.PushError("[test-drive] FAIL: nobody stands in the hall.");
            return false;
        }

        GD.Print($"[test-drive] {pushed.Count(p => p.Fault is null)} of the {guests.Count} who stand in the hall stop her where she sees them, walked at from {pushed.Sum(p => p.Sides)} sides: {pushed.Min(p => p.Nearest):0.00} to {pushed.Max(p => p.Farthest):0.00} m from their middle");
        return pushed.All(p => p.Fault is null);
    }

    /// <summary>
    /// From where she starts there is a way to the earring, to every table, to every opening and to the foot of the stair;
    /// past the stair there is a short one on each side; and none of them leads through a guest.
    /// </summary>
    private static bool HasWaysThroughTheHall(PrologueScene scene, Rid map)
    {
        var guests = PeopleCheck.Standing(scene);
        var start = Marker(scene, "PlayerStart_prologue");
        var foot = Marker(scene, "NpcSpot_hall_stair_foot");
        var tables = scene.Director.Content.Groups.Select(g => (g.Id, Zone: scene.Zone(g.Id))).ToList();
        List<(string What, Vector3 From, Vector3 To, float Detour)> ways =
        [
            ("the earring", start, HallEarring.Spot + new Vector3(0.3f, 0, 0.95f), float.MaxValue),
            .. tables.Select(t => ($"table {t.Id}", start, StandPoint(map, t.Zone.Centre, t.Zone.Radius, [.. tables.Where(o => o.Id != t.Id).Select(o => o.Zone)]), float.MaxValue)),
            .. Openings(scene).Select(o => (o.Name, start, o.Before, float.MaxValue)),
            ("the foot of the stair", start, foot, float.MaxValue),
            ("the foot of the stair, past its east side", BesideStair(1), foot, Detour),
            ("the foot of the stair, past its west side", BesideStair(-1), foot, Detour),
        ];
        var ok = true;
        foreach (var (what, from, to, detour) in ways)
        {
            var path = NavigationServer3D.MapGetPath(map, from, to, optimize: true);
            var length = path.Zip(path.Skip(1), (a, b) => a.DistanceTo(b)).Sum();
            var end = path.Length < 2 ? from : path[^1];
            var missed = new Vector2(end.X - to.X, end.Z - to.Z).Length();
            var (guest, gap) = guests.Select(g => (g, Gap: Nearest(path, g.GlobalPosition))).MinBy(g => g.Gap);
            var straight = new Vector2(to.X - from.X, to.Z - from.Z).Length();
            GD.Print($"[test-drive] the way to {what}: {length:0.0} m, {straight:0.0} m straight, {gap:0.00} m from the nearest guest's middle");
            var fault = missed > 0.3f ? $"ends {missed:0.00} m short of it"
                : gap < PeopleCheck.Least ? $"leads through {guest.Name}, {gap:0.00} m from their middle"
                : length > straight * detour ? $"goes a long way round: {length:0.0} m for {straight:0.0} m"
                : null;
            if (fault is not null)
            {
                GD.PushError($"[test-drive] FAIL: the way to {what} {fault}.");
                ok = false;
            }
        }

        return ok;

        // In the aisle, behind the column that the way round the stair passes.
        static Vector3 BesideStair(int side) => new(side * 4.8f, 0, -12.6f);
    }

    /// <summary>How near a path comes to a point of the floor.</summary>
    private static float Nearest(Vector3[] path, Vector3 point)
    {
        var p = new Vector2(point.X, point.Z);
        return path.Zip(path.Skip(1), (a, b) => Geometry2D.GetClosestPointToSegment(p, new Vector2(a.X, a.Z), new Vector2(b.X, b.Z)).DistanceTo(p)).DefaultIfEmpty(float.MaxValue).Min();
    }

    /// <summary>
    /// Three seconds of the forward key into the guest nearest to her must leave her standing in front of them, with nothing
    /// she carries in them.
    /// </summary>
    private async Task<bool> PushIntoGuest(PrologueScene scene, Rid map)
    {
        const float From = 1.1f;
        var here = scene.Player.GlobalPosition;
        var (guest, from, _) = PeopleCheck.Standing(scene)
            .SelectMany(g => Enumerable.Range(0, 16).Select(i => (Guest: g, From: g.GlobalPosition + (Vector3.Forward.Rotated(Vector3.Up, Mathf.Tau * i / 16) * From))))
            .Where(s => NavigationServer3D.MapGetClosestPoint(map, s.From) is var on && new Vector2(on.X - s.From.X, on.Z - s.From.Z).Length() < 0.1f)
            .Select(s => (s.Guest, s.From, Length: InputWalker.PathLength(map, here, s.From)))
            .MinBy(s => s.Length);
        await WalkPath(map, from);
        await TurnTo(PlanOf(guest.GlobalPosition));
        await Shot("03_before_a_guest");
        var began = Apart();
        var started = scene.Now;
        var least = began;
        Input.ActionPress("move_forward");
        while (scene.Now - started < 3)
        {
            await Frame();
            least = Mathf.Min(least, Apart());
        }

        ReleaseAll();
        await Shot("03_at_a_guest");
        if (least < PeopleCheck.Least || least > PeopleCheck.Most)
        {
            GD.PushError($"[test-drive] FAIL: three seconds of the forward key into {guest.Name} from {began:0.00} m took her to {least:0.00} m from their middle.");
            return false;
        }

        // However she turns her head, what she carries comes no further than this.
        var eye = scene.Player.Camera.GlobalPosition;
        var theirs = VisibleTriangles.Of(guest, new Aabb(guest.GlobalPosition - new Vector3(1, 0.1f, 1), new Vector3(2, 2.2f, 2))).Corners().Min(c => c.At.DistanceTo(eye));
        var hers = Hands(scene.Player).Farthest;
        if (hers > theirs)
        {
            GD.PushError($"[test-drive] FAIL: before {guest.Name} what she carries reaches {hers:0.00} m from her eye, and they begin {theirs:0.00} m from it.");
            return false;
        }

        GD.Print($"[test-drive] three seconds of the forward key into {guest.Name} from {began:0.00} m left her {Apart():0.00} m from their middle; they begin {theirs:0.00} m from her eye, and what she carries ends {hers:0.00} m from it");
        return true;

        float Apart()
        {
            var off = scene.Player.GlobalPosition - guest.GlobalPosition;
            return new Vector2(off.X, off.Z).Length();
        }
    }

    /// <summary>A few steps and a sharp turn, in which her hands reach out furthest.</summary>
    private async Task<bool> HandsInStride(NadiaController nadia)
    {
        Input.ActionPress("move_forward");
        await Seconds(0.9);
        var ok = HandsFit(nadia, "walking");
        Input.ActionPress("look_left");
        await Seconds(0.2);
        ok &= HandsFit(nadia, "turning as she walks");
        ReleaseAll();
        return ok;
    }

    private static bool HandsFit(NadiaController nadia, string when)
    {
        if (HandsFault(nadia, when) is not { } fault)
        {
            return true;
        }

        GD.PushError($"[test-drive] FAIL: {fault}.");
        return false;
    }

    /// <summary>
    /// What is wrong with how she holds the tray, if anything. Whatever reaches further from her eye than her own body does
    /// goes into the walls and the people she stands at; whatever is nearer than her view begins is cut open.
    /// </summary>
    private static string? HandsFault(NadiaController nadia, string when)
    {
        var body = ((CapsuleShape3D)nadia.GetNode<CollisionShape3D>("Body").Shape).Radius;
        var near = nadia.Camera.Near;
        var hands = Hands(nadia);
        GD.Print($"[test-drive] {when}, her tray, glasses and arms reach {hands.Farthest:0.000} m from her eye, and what she sees of them begins {hands.Nearest:0.000} m from it ({hands.Triangles} triangles)");
        return hands.Triangles == 0 ? $"{when}, she carries nothing"
            : hands.Farthest > body ? $"{when}, what she carries reaches {hands.Farthest:0.00} m from her eye, and her body only {body:0.00} m"
            : hands.Nearest <= near ? $"{when}, what she carries is cut open: it begins {hands.Nearest:0.000} m from her eye, and her view {near:0.000} m"
            : null;
    }

    /// <summary>How far the tray, the glasses and her arms reach from her eye, and how far before it the nearest she can see of them is.</summary>
    private static (float Farthest, float Nearest, int Triangles) Hands(NadiaController nadia)
    {
        var eye = nadia.Camera;
        var toEye = eye.GlobalTransform.AffineInverse();
        var up = Mathf.Tan(Mathf.DegToRad(eye.Fov / 2));
        var (farthest, nearest, corners) = (0f, float.MaxValue, 0);
        foreach (var (_, at) in VisibleTriangles.Of(eye, new Aabb(eye.GlobalPosition - (Vector3.One * 2), Vector3.One * 4)).Corners())
        {
            var p = toEye * at;
            corners++;
            farthest = Mathf.Max(farthest, p.Length());
            if (p.Z < 0 && Mathf.Abs(p.Y) < -p.Z * up && Mathf.Abs(p.X) < -p.Z * up * WidestView)
            {
                nearest = Mathf.Min(nearest, -p.Z);
            }
        }

        return (farthest, nearest, corners / 3);
    }

    /// <summary>
    /// Watches the tray leave her hands in the stumble. It is seen falling through the room from then on: it must leave them
    /// at its true size, and in the very direction she saw it in. The list is empty once it has.
    /// </summary>
    private static List<string> WatchRelease(DiscoveryScene scene)
    {
        List<string> faults = ["the tray never left her hands"];
        var (tray, eye) = (scene.Player.Tray, scene.Player.Camera);
        var seen = Vector3.Zero;
        void Look()
        {
            if (GodotObject.IsInstanceValid(tray) && eye.IsAncestorOf(tray))
            {
                seen = eye.ToLocal(tray.GlobalPosition);
            }
        }

        void Released()
        {
            scene.GetTree().ProcessFrame -= Look;
            tray.TreeExiting -= Released;
            faults.Clear();
            var now = eye.ToLocal(tray.GlobalPosition);
            var (size, turned) = (tray.GlobalBasis.Scale, Mathf.RadToDeg(now.AngleTo(seen)));
            GD.Print($"[test-drive] the tray left her hands {size.X:0.000} of its true size, {now.Length():0.00} m from her eye and {turned:0.00} degrees from where she saw it");
            if (!size.IsEqualApprox(Vector3.One) || turned > 0.5f)
            {
                faults.Add($"the tray left her hands {size.X:0.00} of its true size and {turned:0.0} degrees from where she saw it");
            }
        }

        scene.GetTree().ProcessFrame += Look;
        tray.TreeExiting += Released;
        return faults;
    }
}
