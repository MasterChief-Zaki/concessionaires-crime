using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Core.Save;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>The drive's part about those who stand in the house (<see cref="PeopleCheck"/>).</summary>
public partial class InvestigationTestDriver
{
    /// <summary>
    /// Whoever stands stops the investigator where one sees them, from every side, and lets them slide round: the forward key
    /// held a quarter of a metre beside their middle takes the investigator past. One may stand right before them, as one
    /// may be saved there, but not where they stand.
    /// </summary>
    private async Task PeopleStop()
    {
        const float Beside = 0.25f, Touching = 0.62f;
        await PhysicsFrames(1);
        var player = _scene.Player;
        var (home, yaw) = (player.GlobalPosition, player.Yaw);
        var people = PeopleCheck.Standing(_scene);
        var faults = new List<string>();
        foreach (var person in people)
        {
            await PhysicsFrames(1);
            var pushed = PeopleCheck.Push(player, person);
            if (pushed.Fault is not null)
            {
                faults.Add(pushed.Fault);
            }

            var stopped = $"{person.Name}: walked at from {pushed.Sides} sides, one is stopped {pushed.Nearest:0.00} to {pushed.Farthest:0.00} m from their middle";

            if (_scene.Rooms.CanStand(player, person.GlobalPosition, out _))
            {
                faults.Add($"one can be saved, and stand again, inside {person.Name}");
            }

            if (PeopleCheck.WayPast(player, person, Beside) is not { } past)
            {
                GD.Print($"[test-drive] {stopped}; there is no room to go past them");
                continue;
            }

            if (!_scene.Rooms.CanStand(player, person.GlobalPosition - (past.Way * Touching), out var problem))
            {
                faults.Add($"one stands right before {person.Name}, but could not be saved there: {problem}");
            }

            player.PlaceAt(past.From, Mathf.Atan2(-past.Way.X, -past.Way.Z));
            await PhysicsFrames(3);
            float Along() => (player.GlobalPosition - person.GlobalPosition).Dot(past.Way);
            Input.ActionPress("move_forward");
            for (var frame = 0; frame < 4 * Engine.PhysicsTicksPerSecond && Along() < 0.3f; frame++)
            {
                await PhysicsFrames(1);
            }

            Input.ActionRelease("move_forward");
            var along = Along();
            if (along < 0.3f)
            {
                faults.Add($"four seconds of the forward key {Beside:0.00} m beside the middle of {person.Name} did not take one past them: one stands {-along:0.00} m before them");
            }

            GD.Print($"[test-drive] {stopped}; the forward key {Beside:0.00} m beside it took one {along:0.00} m past them");
            await PhysicsFrames(20);
        }

        player.PlaceAt(home, yaw);
        await PhysicsFrames(3);
        foreach (var fault in faults)
        {
            GD.Print($"[test-drive] FAULT {fault}");
        }

        Require(people.Count == _scene.Npcs.Values.Count(n => !n.Seated) && people.Count > 0, $"{people.Count} people stand in the house");
        Require(faults.Count == 0, $"{faults.Count} fault(s) in how people stop one, the first: {faults.FirstOrDefault()}");
    }

    /// <summary>
    /// A save whose place someone stands on, as one written before they stood there might be: on Continue the investigator
    /// stands at the start marker, not inside them.
    /// </summary>
    private async Task ResumeWhereSomeoneStands(SaveMode mode)
    {
        var saves = SaveService.Instance;
        var old = _scene;
        var someone = PeopleCheck.Standing(_scene)[0];
        var name = someone.Name.ToString();
        _scene.Player.PlaceAt(someone.GlobalPosition, 0);
        Require(saves.SaveNow("drive"), "the case could not be saved");
        var problem = saves.Continue(saves.Load(mode, _offlineCase));
        Require(problem is null, $"the save could not be continued: {problem}");
        Require(GetTree().ReloadCurrentScene() == Error.Ok, "could not reopen the investigation");
        await WaitFor(() => InvestigationScene.Current is { Session: not null, Desk: not null } s && s != old && s.IsNodeReady(), 40, "the save did not open the investigation");
        _scene = InvestigationScene.Current!;
        Require(_scene.ResumedFrom is not null, "the investigation did not resume the save");
        await PhysicsFrames(10);
        var start = ((Node3D)_scene.FindChild("PlayerStart_investigation", recursive: true, owned: false)).GlobalPosition;
        var feet = _scene.Player.GlobalPosition;
        Require(new Vector2(feet.X - start.X, feet.Z - start.Z).Length() < 0.05f, $"a save made where {name} stands resumed at {feet}, not at the start marker");
        GD.Print($"[test-drive] a save made where {name} stands resumed at the start marker");
    }
}
