using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Save;
using Concessionaire.Core.Voice;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// TEST TOOL: <c>--glasses=PART</c> checks the glasses' visits in the villa.
/// <list type="bullet">
/// <item><c>walk</c>: walks to each puzzle and looks at it for up to 40 s; they must come once beside each, touching nothing.</item>
/// <item><c>places</c>: looks at every place of the room mix and every object of this run (in <c>--rooms=ID,ID</c> only) from all round, and says from how
/// many stands there is somewhere for them to hang, and that no such spot touches anything drawn.</item>
/// <item><c>rooms</c>: stands all over the house and looks four ways; no place ahead of him touches anything drawn.</item>
/// <item><c>moments</c> and <c>later</c>: play between them each moment that has a line, and the visit after a talk.</item>
/// <item><c>confirm</c>: only the word over the accusation.</item>
/// <item><c>look</c>: pictures of visits (windowed).</item>
/// </list>
/// </summary>
public partial class InvestigationTestDriver
{
    private const float EyeMetres = 1.58f;

    private static string? GlassesPart =>
        OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--glasses=", StringComparison.Ordinal))?["--glasses=".Length..];

    private async Task CheckGlasses(string part)
    {
        switch (part)
        {
            case "walk":
                await GlassesOnAWalk();
                break;
            case "places":
                await GlassesPlaces();
                break;
            case "rooms":
                await GlassesAhead();
                break;
            case "moments":
                await GlassesMoments(later: false);
                break;
            case "later":
                await GlassesMoments(later: true);
                break;
            case "confirm":
                await SolveSlot("slot4", first: false);
                await AccuseWithGlasses();
                break;
            case "look":
                await GlassesLook();
                break;
            default:
                throw new DriveFailure($"--glasses={part}: there is no such part");
        }

        Require(AgentModels.NetworkRequests == 0, "the glasses made a network request");
    }

    private async Task GlassesOnAWalk()
    {
        var player = _scene.Player;
        var walker = new InputWalker(this, () => (player, player.Camera), "test-drive");
        var map = await walker.AddNavmesh(_scene, "GlassesNavmesh");
        await Seconds(1); // the props come to rest
        var meshes = new HouseMeshes(_scene, read: null);
        GD.Print($"[glasses-check] {meshes.Count.All} meshes are drawn in the house");
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var faults = new List<string>();
        if (_scene.GetNodeOrNull<GlassesGuide>("GlassesGuide") is { } guide)
        {
            guide.Visited += (visit, place) =>
            {
                visited.Add(visit.Subject ?? string.Empty);
                if (place is not { } at)
                {
                    return;
                }

                var touched = meshes.Touched(at, 0.09f)?.Name;
                var thing = visit.Subject is { } id && _scene.Props.TryGetValue(id, out var its) ? $", {Flat(at, InputWalker.ReachCentre(its)):0.00} m from the thing" : string.Empty;
                GD.Print($"[glasses-check] {visit.Moment} {visit.Subject}: {at.DistanceTo(player.Camera.GlobalPosition):0.00} m from the eye{thing}{(touched is null ? string.Empty : $", IN {touched}")}");
                if (touched is not null)
                {
                    faults.Add($"{visit.Moment} {visit.Subject}: they hang in {touched}");
                }
            };
        }

        var left = _scene.Props.Keys.ToList();
        while (left.Count > 0)
        {
            var slotId = left.OrderBy(k => InputWalker.PathLength(map, player.GlobalPosition, _scene.Props[k].GlobalPosition)).ThenBy(k => k, StringComparer.Ordinal).First();
            left.Remove(slotId);
            var prop = _scene.Props[slotId];
            await Seconds(5);
            try
            {
                await walker.Approach(map, prop, slotId, failWhenStuck: true, stuckSeconds: WalkStuckSeconds, aimAt: InputWalker.ReachCentre(prop));
            }
            catch (WalkFailure failure) when (failure.Message.Contains("does not focus", StringComparison.Ordinal))
            {
                // A chair's back in the way of the hand is none in the way of the eye.
                GD.Print($"[glasses-check] {failure.Message}");
            }

            // Another visit may just be over: 25 s until the next one.
            for (var waited = 0; waited < 40 && !visited.Contains(slotId); waited++)
            {
                await Seconds(1);
            }

            if (!visited.Contains(slotId))
            {
                faults.Add($"{slotId}: they did not come");
            }
        }

        GD.Print($"[glasses-check] they came beside {_scene.Props.Keys.Count(visited.Contains)} of {_scene.Props.Count} puzzles");
        foreach (var fault in faults)
        {
            GD.Print($"[glasses-check] FAULT {fault}");
        }

        Require(faults.Count == 0, $"{faults.Count} fault(s) on the walk: {faults.FirstOrDefault()}");
    }

    private async Task GlassesPlaces()
    {
        var guide = _scene.GetNode<GlassesGuide>("GlassesGuide");
        var player = _scene.Player;
        var walker = new InputWalker(this, () => (player, player.Camera), "test-drive");
        var map = await walker.AddNavmesh(_scene, "GlassesNavmesh");
        var meshes = new HouseMeshes(_scene, read: null);
        var faults = new List<string>();
        var slowest = 0.0;
        var touching = new Dictionary<string, (int Times, Vector3 Last)>(StringComparer.Ordinal);
        await Seconds(1);
        var only = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--rooms=", StringComparison.Ordinal))?["--rooms=".Length..].Split(',');
        guide.IsFreeAt(Vector3.Up, Vector3.Up); // the house is read before the clock runs
        foreach (var (name, middle, prop) in GlassesTargets())
        {
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            var room = _scene.Rooms.LocateThing(middle);
            if (only is not null && !only.Contains(room))
            {
                continue;
            }

            var (floor, stands, tried, free, touched) = (0, 0, 0, 0, 0);
            foreach (var distance in new[] { 2.9f, 2.3f, 1.7f })
            {
                for (var i = 0; i < 24; i++)
                {
                    var angle = Mathf.Tau * i / 24;
                    var flat = middle + (new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * distance);
                    var feet = NavigationServer3D.MapGetClosestPoint(map, flat with { Y = middle.Y - 0.9f });
                    var eye = feet + (Vector3.Up * EyeMetres);
                    if (Flat(feet, flat) > 0.15f || Mathf.Abs(feet.Y - middle.Y) > GlassesTuning.SameFloorMetres)
                    {
                        continue;
                    }

                    floor++;
                    if (_scene.Rooms.Locate(feet) != room || !SeesThing(eye, middle, prop))
                    {
                        continue;
                    }

                    stands++;
                    for (var turn = 0; turn < 4; turn++)
                    {
                        tried++;
                        var begun = Time.GetTicksUsec();
                        var place = GlassesSpot.FirstFree(
                            GlassesSpot.Beside(new(eye.X, eye.Y, eye.Z), new(middle.X, middle.Y, middle.Z), 0, feet.Y, turn),
                            p => guide.IsFreeAt(eye, new Vector3(p.X, p.Y, p.Z)));
                        slowest = Math.Max(slowest, (Time.GetTicksUsec() - begun) / 1000.0);
                        if (place is not { } spot)
                        {
                            continue;
                        }

                        free++;
                        if (meshes.Touched(new Vector3(spot.X, spot.Y, spot.Z), 0.1f) is { } node)
                        {
                            var what = _scene.GetPathTo(node).ToString();
                            touched++;
                            touching[what] = (touching.GetValueOrDefault(what).Times + 1, new Vector3(spot.X, spot.Y, spot.Z));
                        }
                    }
                }
            }

            GD.Print($"[glasses-check] {room}/{name}: {stands} stands of {floor} on the floor, a place in {(tried == 0 ? 0 : 100 * free / tried)}%{(touched > 0 ? $", {touched} TOUCHING" : string.Empty)}");
            if (free == 0)
            {
                faults.Add($"{room}/{name}: nowhere to hang, from {stands} stands");
            }
        }

        GD.Print($"[glasses-check] the longest search took {slowest:0.0} ms");
        foreach (var (what, (times, last)) in touching.OrderByDescending(t => t.Value.Times))
        {
            GD.Print($"[glasses-check] touched {times}x {what}, at {last:0.00}");
            faults.Add($"a place touches {what}");
        }

        foreach (var fault in faults)
        {
            GD.Print($"[glasses-check] FAULT {fault}");
        }

        Require(faults.Count == 0, $"{faults.Count} fault(s) among the places: {faults.FirstOrDefault()}");
    }

    private async Task GlassesAhead()
    {
        var guide = _scene.GetNode<GlassesGuide>("GlassesGuide");
        var player = _scene.Player;
        var map = await new InputWalker(this, () => (player, player.Camera), "test-drive").AddNavmesh(_scene, "GlassesNavmesh");
        await Seconds(1);
        var meshes = new HouseMeshes(_scene, read: null);
        var rooms = new SortedDictionary<string, (int Views, int Free)>(StringComparer.Ordinal);
        var touching = new Dictionary<string, (int Times, Vector3 Last)>(StringComparer.Ordinal);
        foreach (var floor in new[] { 0f, 5.4f })
        {
            for (var x = -24f; x <= 24; x += 0.8f)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                for (var z = -24f; z <= 24; z += 0.8f)
                {
                    var spot = new Vector3(x, floor, z);
                    var feet = NavigationServer3D.MapGetClosestPoint(map, spot);
                    if (feet.DistanceTo(spot) > 0.4f || _scene.Rooms.Locate(feet) is not { Length: > 0 } room)
                    {
                        continue;
                    }

                    var eye = feet + (Vector3.Up * EyeMetres);
                    for (var turn = 0; turn < 4; turn++)
                    {
                        var forward = Vector3.Forward.Rotated(Vector3.Up, Mathf.Tau * turn / 4);
                        var place = GlassesSpot.FirstFree(
                            GlassesSpot.Ahead(new(eye.X, eye.Y, eye.Z), new(forward.X, 0, forward.Z), 0, feet.Y, turn),
                            p => guide.IsFreeAt(eye, new Vector3(p.X, p.Y, p.Z)));
                        var (views, free) = rooms.GetValueOrDefault(room);
                        rooms[room] = (views + 1, place is null ? free : free + 1);
                        if (place is { } p && meshes.Touched(new Vector3(p.X, p.Y, p.Z), 0.1f) is { } node)
                        {
                            var what = _scene.GetPathTo(node).ToString();
                            touching[what] = (touching.GetValueOrDefault(what).Times + 1, new Vector3(p.X, p.Y, p.Z));
                        }
                    }
                }
            }
        }

        foreach (var (room, (views, free)) in rooms)
        {
            GD.Print($"[glasses-check] {room}: a place ahead in {free} of {views} views");
        }

        foreach (var (what, (times, last)) in touching.OrderByDescending(t => t.Value.Times))
        {
            GD.Print($"[glasses-check] touched {times}x {what}, at {last:0.00}");
        }

        Require(touching.Count == 0, $"places ahead touch {touching.Count} mesh(es): {touching.Keys.FirstOrDefault()}");
    }

    private async Task GlassesMoments(bool later)
    {
        var guide = _scene.GetNode<GlassesGuide>("GlassesGuide");
        var session = _scene.Session!;
        var player = _scene.Player;
        var heard = new List<string>();
        var visits = new List<string>();
        guide.Visited += (visit, place) =>
        {
            visits.Add(visit.Moment.ToString());
            if (place is { } at)
            {
                Require(guide.IsFreeAt(player.Camera.GlobalPosition, at) || visit.Moment == GlassesMoment.WalkingOn, $"{visit.Moment}: the place is not free");
            }
        };

        // Keeps the whole drive to the rules: silent under the coach, no line over another, nothing seen under a panel.
        var watching = true;
        string? broken = null;
        async Task Watch()
        {
            string? last = null;
            while (watching)
            {
                var line = guide.Voice.Line;
                if (line is not null && line != last)
                {
                    heard.Add(line);
                    GD.Print($"[glasses-check] {line}, {(guide.Glasses.IsPresent ? $"{guide.Glasses.GlobalPosition.DistanceTo(player.Camera.GlobalPosition):0.00} m off, {(player.Camera.IsPositionInFrustum(guide.Glasses.GlobalPosition) ? "in" : "OUT OF")} the picture" : "unseen")}");
                    if (_scene.Coach?.Showing is { } card && !_scene.PanelOpen)
                    {
                        broken ??= $"{line} was said while the coach showed {card}";
                    }
                }

                last = line;
                if (_scene.PanelOpen && !guide.Glasses.IsGone)
                {
                    broken ??= "they were still there under a panel";
                }

                // Twice over, so that the guide has had its turn after a panel opened.
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            }
        }

        var watch = Watch();
        await WaitFor(() => _scene.Coach!.Showing == OfflineCoach.Examine, 6, "the coach did not begin");
        await Step(0.6);
        await WaitFor(() => _scene.Coach!.Showing is null, 14, "the coach's card did not go");
        await Hear(GlassesLines.Hello, 5);
        Require(guide.Glasses.IsPresent, "nobody is there at the first meeting");
        await Quiet();
        await Step(0.6);
        await Hear(GlassesLines.Look, 2);
        await Quiet();

        await (later ? Later() : Early());
        watching = false;
        await watch;
        if (later)
        {
            await Resume();
        }

        string[] expected = later
            ? [GlassesLines.Hello, GlassesLines.Look, GlassesLines.Time, GlassesLines.Lost, GlassesLines.Wait, GlassesLines.Remember]
            : [GlassesLines.Hello, GlassesLines.Look, GlassesLines.Focus, GlassesLines.Proof, GlassesLines.Curious, GlassesLines.Win];
        GD.Print($"[glasses-check] visits: {string.Join(", ", visits)}");
        Require(broken is null, broken!);
        Require(expected.All(heard.Contains) && heard.Distinct().Count() == heard.Count, $"heard {string.Join(", ", heard)}");

        async Task Early()
        {
            await Seconds(27);
            await Stand(_scene.Inspectables["earring"], "the earring");
            await KeyPresses.Send(this, "e");
            await WaitFor(() => _scene.Inspection.IsOpen, 5, "E did not pick up the earring");
            await Seconds(2);
            await KeyPresses.Send(this, "esc");
            await Hear(GlassesLines.Focus, 6);
            await Quiet();

            // The first piece of the case names a suspect; the first of all brings the coach's cards as well.
            await Seconds(27);
            await SolveSlot("slot1", first: false);
            await Hear(GlassesLines.Proof, 40);
            await Quiet();

            await Seconds(27);
            await Stand(_scene.Props["slot2"], "slot2");
            await OpenSlot("slot2");
            for (var i = 1; i <= GlassesTuning.MissesToReturn; i++)
            {
                var before = session.Progress("slot2").Attempts;
                _scene.PuzzlePanel.DebugAnswer("I do not know.");
                await WaitFor(() => session.Progress("slot2").Attempts > before, Patience, "the wrong answer was not judged");
                await Seconds(1);
            }

            await KeyPresses.Send(this, "esc");
            await Hear(GlassesLines.Curious, 6);
            await Quiet();

            await Seconds(27);
            await OpenSlot("slot2");
            _scene.PuzzlePanel.DebugAnswer(session.CurrentHand("slot2")?.TurnAnswer ?? session.CurrentPuzzle("slot2").ReferenceAnswer);
            await WaitFor(() => session.Progress("slot2").Solved, Patience, "slot2 was not solved");
            await Seconds(1);
            await KeyPresses.Send(this, "esc");
            await Hear(GlassesLines.Win, 40);
            await Quiet();

        }

        async Task Later()
        {
            await Seconds(27);
            await SolveSlot("slot4", first: false);
            await Hear(GlassesLines.Time, 40);
            await Quiet();

            foreach (var npcId in new[] { "nawal", "fouad" })
            {
                await Seconds(27);
                var npc = _scene.Npcs[npcId];
                TalkCheck.Aim(player, await InFrontOf(new TalkCheck(this, _scene), npc), npc.FacePoint);
                await PhysicsFrames(3);
                await KeyPresses.Send(this, "e");
                await WaitFor(() => _scene.ConversationPanel.OpenNpc == npcId, 5, $"E did not start talking to {npcId}");
                await Seconds(1);
                await KeyPresses.Send(this, "esc");
                await PhysicsFrames(4);
            }

            Require(visits[^1] == nameof(GlassesMoment.AfterTalk), $"after the second talk came {visits[^1]}");
            var at = guide.Glasses.GlobalPosition;
            GD.Print($"[glasses-check] after the talk: {at.DistanceTo(_scene.Npcs["fouad"].FacePoint):0.00} m from the face, {(guide.Glasses.HasArrived ? "there at once" : "arriving")}, {player.Camera.UnprojectPosition(at)} on a screen of {GetViewport().GetVisibleRect().Size}");
            await Shot("after_talk");

            await Hear(GlassesLines.Lost, 110);
            await Quiet();

            await AccuseWithGlasses();
        }

        async Task Resume()
        {
            // A saved case, taken up behind the loading card.
            Require(SaveService.Instance.SaveNow("check"), "the case was not saved");
            var problem = SaveService.Instance.Continue(SaveService.Instance.Load(SaveMode.Tutorial, _offlineCase));
            Require(problem is null, $"the save cannot be continued: {problem}");
            SceneFader.Instance.ChangeScene(InvestigationScene.ScenePath);
            await WaitFor(() => InvestigationScene.Current is { Session: not null } s && s != _scene && s.IsNodeReady(), 60, "Continue did not open the case");
            _scene = InvestigationScene.Current!;
            guide = _scene.GetNode<GlassesGuide>("GlassesGuide");
            var warmed = guide.Glasses.IsPresent;
            while (SceneFader.Instance.IsBusy)
            {
                await Frames(1);
            }

            Require(warmed, "they were not drawn once behind the loading card");
            Require(guide.Glasses.IsGone, "they are still there when the card goes");
            var since = Time.GetTicksMsec();
            await WaitFor(() => guide.Voice.Line == GlassesLines.Remember, 12, "the saved case began without its line");
            heard.Add(GlassesLines.Remember);
            GD.Print($"[glasses-check] {GlassesLines.Remember} after {(Time.GetTicksMsec() - since) / 1000.0:0.0} s of clock");
        }

        async Task Hear(string line, double patience)
        {
            await WaitFor(() => guide.Voice.Line == line, patience, $"{line} was not said (visits so far: {string.Join(", ", visits)})");
            await Seconds(1);
            await Shot(line.Replace('.', '_'));
        }

        async Task Quiet() => await WaitFor(() => guide.Voice.Line is null, 12, "the line did not end");

        async Task Step(double seconds)
        {
            Input.ActionPress("move_forward");
            await Seconds(seconds);
            Input.ActionRelease("move_forward");
        }

        async Task OpenSlot(string slotId)
        {
            await KeyPresses.Send(this, "e");
            await WaitFor(() => _scene.PuzzlePanel.OpenSlot == slotId, 8, $"the cards of {slotId} did not come up");
            await Seconds(0.6);
        }
    }

    /// <summary>The confirm step, twice: a word over it the first time only.</summary>
    private async Task AccuseWithGlasses()
    {
        var guide = _scene.GetNode<GlassesGuide>("GlassesGuide");

        // Enough against somebody to accuse him.
        await SolveSlot("slot3", first: false);
        await SolveSlot("slot5", first: false);
        for (var round = 0; round < 2; round++)
        {
            _scene.OpenBoard();
            await Seconds(0.5);
            _scene.Board.EmitAccuse();
            await WaitFor(() => _scene.AccusationPanel.IsOpen, 5, "the accusation did not open");
            await Seconds(0.5);
            _scene.AccusationPanel.DebugChoose("gamal", "The register and the slate point to him.");
            _scene.AccusationPanel.DebugConfirm(make: false);
            await Seconds(0.8);
            Require(round == 0 ? guide.Voice.Line == GlassesLines.Wait && !guide.Glasses.IsPresent : guide.Voice.Line is null, $"on the confirm step, time {round + 1}, the line is {guide.Voice.Line}");
            Require(guide.Voice.Layer > ((CanvasLayer)_scene.GetNode("Hud")).Layer, "the caption lies under the accusation");
            await Shot($"confirm_{round}");
            await KeyPresses.Send(this, "esc");
            await Seconds(3);
            await KeyPresses.Send(this, "esc");
            await WaitFor(() => !_scene.PanelOpen, 5, "the board did not go");
        }
    }

    /// <summary>
    /// Pictures: at each place of <c>--at=NAME,NAME</c> (a puzzle's slot, an object, or a marker of the room mix) he
    /// stands a few steps off, looks at the thing, and they come. One picture while they take shape, one when they are there.
    /// </summary>
    private async Task GlassesLook()
    {
        var names = OS.GetCmdlineUserArgs().First(a => a.StartsWith("--at=", StringComparison.Ordinal))["--at=".Length..].Split(',');
        var player = _scene.Player;
        var guide = _scene.GetNode<GlassesGuide>("GlassesGuide");
        var walker = new InputWalker(this, () => (player, player.Camera), "test-drive");
        var map = await walker.AddNavmesh(_scene, "GlassesNavmesh");
        await Seconds(1);
        var targets = GlassesTargets().ToDictionary(t => t.Name.Replace(" (here)", string.Empty, StringComparison.Ordinal), t => t.Middle, StringComparer.Ordinal);
        for (var n = 0; n < names.Length; n++)
        {
            var middle = targets[names[n]];
            var room = _scene.Rooms.LocateThing(middle);
            (Vector3 Feet, Vector3 Place)? best = null;
            for (var i = 0; i < 24 * 3 && best is null; i++)
            {
                await PhysicsFrames(1);
                var angle = Mathf.Tau * ((i * 7) % 24) / 24;
                var flat = middle + (new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * (2.4f - (0.4f * (i / 24))));
                var feet = NavigationServer3D.MapGetClosestPoint(map, flat with { Y = middle.Y - 0.9f });
                var eye = feet + (Vector3.Up * EyeMetres);
                if (Flat(feet, flat) < 0.15f && SeesThing(eye, middle, null) && _scene.Rooms.Locate(feet) == room
                    && GlassesSpot.FirstFree(GlassesSpot.Beside(new(eye.X, eye.Y, eye.Z), new(middle.X, middle.Y, middle.Z), 0, feet.Y, n), p => guide.IsFreeAt(eye, new(p.X, p.Y, p.Z))) is { } p)
                {
                    best = (feet, new Vector3(p.X, p.Y, p.Z));
                }
            }

            if (best is not { } stand)
            {
                throw new DriveFailure($"{names[n]}: nowhere to stand");
            }

            TalkCheck.Aim(player, stand.Feet, middle);
            guide.ProcessMode = ProcessModeEnum.Disabled;
            var ghost = guide.Glasses;
            ghost.ProcessMode = ProcessModeEnum.Always;
            ghost.GlobalPosition = stand.Place;
            var to = player.Camera.GlobalPosition - stand.Place;
            ghost.Rotation = new Vector3(0, Mathf.Atan2(-to.X, -to.Z), 0);
            ghost.LookAhead();
            await Seconds(1.5);
            await Shot($"{names[n]}_without");
            ghost.Appear();
            await Seconds(0.45);
            await Shot($"{names[n]}_lights");
            await Seconds(1.75);
            await Shot($"{names[n]}_come");
            ghost.LookAtPoint(middle);
            await Seconds(1.2);
            await Shot($"{names[n]}_there");
            ghost.Snap(false);
        }
    }

    /// <summary>Every place a puzzle may lie in, by the room mix, and the puzzles and objects of this run.</summary>
    private IEnumerable<(string Name, Vector3 Middle, Interactable? Prop)> GlassesTargets()
    {
        foreach (var (slot, prop) in _scene.Props)
        {
            yield return ($"{slot} (here)", InputWalker.ReachCentre(prop), prop);
        }

        foreach (var (id, prop) in _scene.Inspectables)
        {
            yield return ($"{id} (here)", InputWalker.ReachCentre(prop), prop);
        }

        foreach (var marker in _scene.FindChildren("*", nameof(Marker3D), recursive: true, owned: false).Cast<Marker3D>())
        {
            var name = marker.Name.ToString();
            if ((name.StartsWith("PuzzleRest_", StringComparison.Ordinal) || name.StartsWith("marker_slot", StringComparison.Ordinal))
                && !_scene.Props.Values.Any(p => Flat(p.GlobalPosition, marker.GlobalPosition) < 0.3f))
            {
                var from = marker.GlobalPosition + (Vector3.Up * 0.35f);
                var hit = marker.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(from, from + (Vector3.Down * 2.5f), Interactable.WorldLayer));
                yield return (name, (hit.Count > 0 ? hit["position"].AsVector3() : marker.GlobalPosition) + (Vector3.Up * 0.08f), null);
            }
        }
    }

    private bool SeesThing(Vector3 eye, Vector3 middle, Interactable? prop)
    {
        var mask = prop is null ? Interactable.WorldLayer : Interactable.WorldLayer | Interactable.ReachLayer;
        var hit = _scene.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(eye, middle, mask, [_scene.Player.GetRid()]));
        return hit.Count == 0 || prop?.IsAncestorOf((Node)hit["collider"].AsGodotObject()) == true || hit["position"].AsVector3().DistanceTo(middle) < 0.25f;
    }

    private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();
}
