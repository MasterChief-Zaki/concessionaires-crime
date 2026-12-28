using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Game.Prologue;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// The drive's part about those who stand in the hall: each of them stops her where she sees them (<see cref="PeopleCheck"/>).
/// </summary>
public partial class PrologueTestDriver
{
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
