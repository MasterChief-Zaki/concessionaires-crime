using System;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Core.Case;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Save;
using Concessionaire.Core.Settings;
using Concessionaire.Game.Arrival;
using Concessionaire.Game.Core;
using Concessionaire.Game.Prologue;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>The arrival, walked with the keys: early, late, failed, called off and skipped.</summary>
public partial class FlowTestDriver
{
    // The plan: x east, y north of the house's middle. The street is at the south.
    private static readonly Vector2[] ToDoor = [new(-0.5f, -20.4f), new(-0.7f, -17.4f), new(-2.6f, -14.6f), new(-2.6f, -12.6f), new(0f, -10.6f), new(0f, -6.9f)];
    private static readonly Vector2[] ToGarden = [new(-0.5f, -20.4f), new(-0.7f, -17.4f), new(-2.6f, -14.6f), new(-5.5f, -9.6f), new(-8.5f, -8.2f), new(-11.5f, -9.4f), new(-14.5f, -9.4f), new(-18f, -7.2f)];
    private static readonly Vector2[] GardenToDoor = [new(-18f, -7.2f), new(-14.5f, -9.4f), new(-11.5f, -9.4f), new(-8.5f, -8.2f), new(-5.5f, -9.2f), new(-2.6f, -12.6f), new(0f, -11.4f)];

    /// <summary>Places that must stay shut, each with the way there and the point beyond it that must not be reached.</summary>
    private static readonly (string Name, Vector2[] Way, Vector2 Beyond)[] Shut =
    [
        ("the terrace's west door", [new(-18f, -7.2f), new(-20.6f, -3.2f), new(-20.6f, 17.4f), new(-20.2f, 20f), new(-15.5f, 20f), new(-5f, 20.2f)], new(-5f, 15f)),
        ("the terrace's east door", [new(-5f, 20.2f), new(0f, 21f), new(5f, 20.2f)], new(5f, 15f)),
        ("the yard's door", [new(7f, 21.6f), new(20.8f, 21.9f), new(24f, 20.6f), new(28.2f, 19.2f), new(28.8f, 16f), new(28.8f, 8f)], new(20f, 8f)),
        ("the river gate", [new(28.8f, 17.5f), new(24f, 20.6f), new(20.8f, 21.9f), new(17f, 21.9f), new(0f, 21.6f), new(0f, 46f)], new(0f, 54f)),
        ("the garden room's door", [new(0f, 36f), new(-25.2f, 36f), new(-25.2f, 22.6f), new(-22.2f, 21.8f), new(-20.6f, 17.4f), new(-20.6f, 8f)], new(-12f, 8f)),
        ("the street to the west", [new(-20.6f, -3.2f), new(-18f, -7.2f), new(-14.5f, -9.4f), new(-8.5f, -8.2f), new(-5.5f, -9.2f), new(-2.6f, -14.6f), new(-0.7f, -17.4f), new(-0.7f, -25f)], new(-62f, -25f)),
        ("the street to the east", [new(-0.7f, -25f)], new(62f, -25f)),
        ("the side street", [new(2.5f, -25f)], new(2.5f, -100f)),
    ];

    private async Task<ArrivalScene> AtGate()
    {
        await WaitFor(() => ArrivalScene.Current is { } a && a.IsNodeReady() && !SceneFader.Instance.IsBusy, 90, "the arrival did not open");
        var street = ArrivalScene.Current!;
        Require(street.Player.InputEnabled && GameFlow.Step == RunStep.Arrival, "the walk is not the player's from the start");
        await Seconds(1.6);
        Require(Line.Shown > 0.9f, "the line that names the skip key is not there");
        return street;
    }

    private async Task WalkOutside(ArrivalScene street, Vector2[] way)
    {
        var steps = street.Player.Steps.Count;
        var outcome = await _walker.WalkVia(way);
        var at = street.Player.GlobalPosition;
        Require(outcome == WalkOutcome.Arrived, $"the walk got stuck at ({at.X:0.0}, {-at.Z:0.0}), {_walker.LastShortfall:0.0} m short");
        GD.Print($"[flow-drive] walked to ({at.X:0.0}, {-at.Z:0.0}), {street.Player.Steps.Count - steps} steps, the last on {street.Player.Steps.LastSurface}");
    }

    private async Task FaceDoor(ArrivalScene street)
    {
        await _walker.LookAt(street.Player.Camera.GlobalPosition with { X = 0, Y = street.Player.Camera.GlobalPosition.Y - 0.1f, Z = 4f });
        await Seconds(0.4);
        if (street.Player.InReach is null)
        {
            var eye = street.Player.Camera;
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            var hit = eye.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(eye.GlobalPosition, eye.GlobalPosition - (eye.GlobalBasis.Z * 4), 5u, [street.Player.GetRid()]));
            GD.Print($"[flow-drive] from {eye.GlobalPosition} along {-eye.GlobalBasis.Z} the view meets {(hit.Count == 0 ? "nothing" : $"{(hit["collider"].AsGodotObject() as Node)?.GetPath()} at {hit["position"]}")}");
        }

        Require(ReferenceEquals(street.Player.Focus, street.Door) && street.Prompt.Verb == "ui.interact.enter", $"the front door does not offer itself (in reach {street.Player.InReach?.Name})");
    }

    /// <summary>At the door before the house is ready: one line, and the walk goes on.</summary>
    private async Task TooEarly(ArrivalScene street)
    {
        await WalkOutside(street, [.. ToDoor.Take(2)]);
        await _walker.LookAt(new Vector3(0, 2.4f, 6));
        await Shot("gate");
        await WalkOutside(street, [.. ToDoor.Skip(1).SkipLast(2), new(0f, -11.4f)]);
        await _walker.LookAt(new Vector3(0, 1.7f, 5));
        Require(!street.LampLit, "the lamp burns before the house is ready");
        await Shot("door_dark");
        await WalkOutside(street, [new(0f, -6.9f)]);
        await FaceDoor(street);
        await Tap(Key.E);
        await Seconds(0.4);
        Require(street.Line.Said is { } said && said.Contains(':', StringComparison.Ordinal) && !said.Contains('{', StringComparison.Ordinal), $"the door answered {street.Line.Said}");
        Require(street is { Card: null, Pause: null } && street.Player.InputEnabled && !SceneFader.Instance.IsBusy, "the door stopped the walk");
        GD.Print($"[flow-drive] the door says: {street.Line.Said}");
        await Shot("door_too_early");
        await WalkOutside(street, [new(0f, -10.6f)]);
    }

    private async Task<TopicScreen> ChangeTopicFromPause(ArrivalScene street)
    {
        await Tap(Key.Escape);
        await WaitFor(() => street.Pause is not null, 2, "Esc did not put up the pause card");
        await Seconds(0.5);
        await FocusTo("TopicButton");
        await Shot("pause");
        await Tap(Key.Enter);
        return await AtTopicAgain();
    }

    private async Task<TopicScreen> AtTopicAgain()
    {
        await WaitFor(() => TopicScreen.Current is { WaitCard: null } t && t.IsNodeReady() && !SceneFader.Instance.IsBusy, 60, "the topic did not come back");
        var screen = TopicScreen.Current!;
        Require(Cases.Job is null, "the case was not called off");
        Require(screen.Topic!.Lines == ("Simple machines", "Hana"), $"the topic came back as {screen.Topic.Lines}");
        await Seconds(0.8);
        return screen;
    }

    private async Task ThroughTheGarden(ArrivalScene street)
    {
        await WalkOutside(street, ToGarden);
        await _walker.LookAt(new Vector3(-13f, 2.2f, -4f));
        await Shot("garden");
        await WalkOutside(street, GardenToDoor);
        await _walker.LookAt(new Vector3(0, 1.7f, 5));
    }

    private async Task GoIn(ArrivalScene street)
    {
        var at = street.Player.GlobalPosition;
        await WaitFor(() => street.LampLit, 200, "the lamp was not lit");
        await Seconds(0.8);
        Require(street.Player.GlobalPosition.DistanceTo(at) < 0.05f && street.Player.InputEnabled && !SceneFader.Instance.IsBusy, "the case being ready took the walk from the player");
        Require(street.Line.Said is null, "a line is still up");
        await Shot("door_lit");
        await WalkOutside(street, [new(0f, -6.9f)]);
        await FaceDoor(street);
        await Tap(Key.E);
        await WaitFor(() => SceneFader.Instance.IsBusy, 1, "the door did not open");
    }

    private async Task<CaseWaitCard> SkipArrival(ArrivalScene street)
    {
        Hold(Key.Enter, down: true);
        await WaitFor(() => street.Skipped, 4, "the skip key held did not skip the walk");
        Hold(Key.Enter, down: false);
        await Seconds(1.0);
        Require(street.Card is { WaitTime: not null } && GameFlow.Step == RunStep.Case, "the waiting card did not follow");
        await WaitFor(() => Line.Shown <= 0, 2, "the skip line stays over the waiting card");
        return street.Card!;
    }

    private async Task FailedOnTheWalk(ArrivalScene street)
    {
        async Task Told()
        {
            await WaitFor(() => street.Line.Said == "ui.arrival.failed", 200, "the walk was not told that the case failed");
            Require(street.Card is null && street.Player.InputEnabled, "the failure stopped the walk");
        }

        await Told();
        await Seconds(0.4);
        await Shot("told");
        await Tap(Key.Escape);
        await WaitFor(() => street.Card is { ShowsFailure: true, RetryButton: not null, TopicButton: not null }, 2, "Esc did not put up the error card");
        await Seconds(1.2);
        await Shot("card");
        await Tap(Key.Escape);
        await WaitFor(() => street.Card is null && street.Player.InputEnabled, 2, "Esc did not put the error card down");
        await WalkOutside(street, ToDoor);
        await FaceDoor(street);
        await Tap(Key.E);
        await WaitFor(() => street.Card is { ShowsFailure: true }, 2, "the door did not put up the error card");
        await Seconds(1.0);
        await FocusTo("RetryButton", Key.Up, Key.Down);
        await Tap(Key.Enter);
        await WaitFor(() => street.Card is null && street.Player.InputEnabled && Cases.Job is { State: JobState.Running }, 2, "Try again did not go on with the walk");
        await Told();
        await Tap(Key.Escape);
        await WaitFor(() => street.Card is { ShowsFailure: true }, 2, "the second failure has no card");
        await Seconds(1.0);
        await FocusTo("TopicButton", Key.Up, Key.Down);
        await Tap(Key.Enter);
    }

    private async Task Early()
    {
        SaveService.Instance.MarkPrologueFinished();
        SaveService.Instance.Delete(SaveMode.Campaign);
        await SendTopic();
        var street = await AtGate();
        await WaitFor(() => street.LampLit, 15, "the house was not ready early");
        await WalkOutside(street, ToDoor);
        await GoIn(street);
        await InInvestigation();
        await LeaveByPauseCard();
        SaveService.Instance.Delete(SaveMode.Campaign);
    }

    private async Task Simple()
    {
        SaveService.Instance.MarkPrologueFinished();
        SaveService.Instance.Delete(SaveMode.Campaign);
        SettingsService.Instance.Update(s => s.WithWindowView(WindowView.Simple));
        var screen = await SendTopic();
        await WaitFor(() => screen.WaitCard is { WaitTime: not null }, 30, "the simple view has no waiting card");
        await Tap(Key.Escape);
        await WaitFor(() => screen.WaitCard is null && Cases.Job is null, 3, "Esc on the waiting card did not go back to the topic");
        await Back();
        SettingsService.Instance.Update(s => s.WithWindowView(WindowView.Full));
    }

    private async Task Grounds()
    {
        SaveService.Instance.MarkPrologueFinished();
        SaveService.Instance.Delete(SaveMode.Campaign);
        await SendTopic();
        var street = await AtGate();
        await WalkOutside(street, ToGarden);
        foreach (var (name, way, beyond) in Shut)
        {
            await WalkOutside(street, way);
            var outcome = await _walker.WalkVia([beyond], stuckSeconds: 1.5);
            var at = street.Player.GlobalPosition;
            Require(outcome == WalkOutcome.Stuck && !street.InHouse(at) && at.Y > -4f, $"{name} does not hold: at ({at.X:0.0}, {at.Y:0.0}, {-at.Z:0.0})");
            GD.Print($"[flow-drive] {name} holds at ({at.X:0.0}, {-at.Z:0.0}), {_walker.LastShortfall:0.0} m short");
        }

        if (Cases.Job is { State: JobState.Running })
        {
            await ChangeTopicFromPause(street);
            await Back();
        }
    }

    private async Task MemoryPeaks()
    {
        SaveService.Instance.MarkPrologueFinished();
        foreach (var arrival in new[] { false, true })
        {
            SaveService.Instance.Delete(SaveMode.Campaign);
            GameFlow.DebugNoArrival = !arrival;
            await SendTopic();
            var peak = (Video: 0.0, Private: 0.0);
            var watching = true;
            async void Watch()
            {
                using var process = System.Diagnostics.Process.GetCurrentProcess();
                while (watching)
                {
                    process.Refresh();
                    peak = (Math.Max(peak.Video, Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed) / 1048576), Math.Max(peak.Private, process.PrivateMemorySize64 / 1048576.0));
                    await Seconds(0.1);
                }
            }

            Watch();
            var street = await AtGate(arrival);
            if (street is not null)
            {
                await WalkOutside(street, ToDoor);
                await GoIn(street);
            }

            await InInvestigation(200);
            await Seconds(3);
            watching = false;
            GD.Print($"[flow-drive] MEMORY {(arrival ? "over the arrival" : "over the waiting card")}: at most {peak.Video:0} MB of video memory, {peak.Private:0} MB private");
            await LeaveByPauseCard();
        }

        SaveService.Instance.Delete(SaveMode.Campaign);
    }

    /// <summary>For comparing: over the waiting card, as with the arrival left out.</summary>
    private async Task<ArrivalScene?> AtGate(bool arrival)
    {
        if (arrival)
        {
            return await AtGate();
        }

        await WaitFor(() => TopicScreen.Current is { WaitCard: not null } || ArrivalScene.Current is not null, 60, "the topic was not taken");
        Require(ArrivalScene.Current is null, "the arrival came although it was left out");
        return null;
    }
}
