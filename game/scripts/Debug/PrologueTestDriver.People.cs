using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Game.Prologue;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// The drive's part about those who stand in the hall: each of them stops her where she sees them (<see cref="PeopleCheck"/>),
/// and none of them shuts a way she needs.
/// </summary>
public partial class PrologueTestDriver
{
    /// <summary>A short way past the stair is this much longer than the straight line at most.</summary>
    private const float Detour = 1.35f;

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
    /// Three seconds of the forward key into the guest nearest to her must leave her standing in front of them.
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

        GD.Print($"[test-drive] three seconds of the forward key into {guest.Name} from {began:0.00} m left her {Apart():0.00} m from their middle");
        return true;

        float Apart()
        {
            var off = scene.Player.GlobalPosition - guest.GlobalPosition;
            return new Vector2(off.X, off.Z).Length();
        }
    }
}
