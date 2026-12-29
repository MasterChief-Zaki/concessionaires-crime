using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Game.Investigation;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// TEST TOOL, not gameplay. Finds what does not touch what it stands on. A puzzle or a piece of evidence settles on the
/// first body under its marker, so where a body is higher or lower than what is seen there, the object hangs in the air or
/// is sunk.
/// </summary>
public sealed class RestCheck(Node3D scene, VisibleTriangles seen)
{
    /// <summary>What is let pass, and how far off a surface still counts as the one the object is meant to stand on.</summary>
    private const float Off = 0.008f;
    private const float Reach = 0.06f;

    /// <summary>Every prop, person and puzzle as it stands in the scene.</summary>
    public IEnumerable<Finding> Objects()
    {
        var lowest = new Dictionary<Node3D, float>();
        foreach (var (thing, corner) in seen.Corners())
        {
            var owner = seen.Things[thing].Owner;
            lowest[owner] = Mathf.Min(corner.Y, lowest.GetValueOrDefault(owner, float.MaxValue));
        }

        var feet = lowest.Keys.ToDictionary(o => o, _ => new List<Vector3>());
        foreach (var (thing, corner) in seen.Corners())
        {
            var owner = seen.Things[thing].Owner;
            if (corner.Y < lowest[owner] + 0.004f)
            {
                feet[owner].Add(corner);
            }
        }

        // A mesh that is no prop is part of its room.
        return feet.Where(o => o.Key is not MeshInstance3D and not MultiMeshInstance3D)
            .Select(o => One(scene.GetPathTo(o.Key), o.Value, t => seen.Things[t].Owner == o.Key)).OfType<Finding>();
    }

    /// <summary>
    /// Each kind of puzzle at each place it may be laid, and each piece of evidence that is not fixed where its marker is,
    /// set down there as the game does. The scene must hold none of its own.
    /// </summary>
    public async Task<List<Finding>> Settled(CaseTemplate template, RoomMix mix, IEnumerable<Inspectable> evidence)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(mix);
        ArgumentNullException.ThrowIfNull(evidence);
        var props = template.Slots.Select(s => (s.Marker, Named: $"{s.Type} at {s.Marker}", New: (Func<Interactable>)(() => new PuzzleProp("collision_check", s.Type)), Turn: Mathf.Pi))
            .Concat(mix.Rooms.SelectMany(r => r.Spots).SelectMany(s => s.Types.Select(t => (s.Marker, $"{t} at {s.Marker}", (Func<Interactable>)(() => new PuzzleProp("collision_check", t, s.Prop)), Mathf.Pi))))
            .Concat(evidence.Select(e => (e.Marker, $"{e.Id} at {e.Marker}", (Func<Interactable>)(() => new InspectableProp(e)), 0f)));
        var findings = new List<Finding>();
        var tried = 0;
        foreach (var (name, title, create, turn) in props)
        {
            if (scene.FindChild(name, true, false) is not Marker3D marker)
            {
                findings.Add(new Finding("no marker", 0, 0, "", title, default, default, ""));
                continue;
            }

            if (marker.GetMeta("fixed_pose", false).AsBool())
            {
                continue;
            }

            var prop = create();
            scene.AddChild(prop);
            prop.GlobalPosition = marker.GlobalPosition;
            var forward = -marker.GlobalBasis.Z;
            prop.Rotation = new Vector3(0, Mathf.Atan2(-forward.X, -forward.Z) + turn, 0);
            for (var i = 0; i < 5; i++)
            {
                await scene.ToSignal(scene.GetTree(), SceneTree.SignalName.PhysicsFrame);
            }

            var corners = VisibleTriangles.Of(prop, new Aabb(prop.GlobalPosition - (Vector3.One * 2), Vector3.One * 4)).Corners().Select(c => c.At).ToList();
            var low = corners.Min(c => c.Y);
            if (One(title, [.. corners.Where(c => c.Y < low + 0.004f)], _ => false) is { } finding)
            {
                findings.Add(finding);
            }

            scene.RemoveChild(prop);
            prop.QueueFree();
            tried++;
        }

        GD.Print($"[collision] {tried} puzzles and pieces of evidence set down");
        return findings;
    }

    /// <summary>
    /// Bodies with the flat top of a table or a chest, whose top is a little higher or lower than it is seen: things set down
    /// there hang or sink. A chair's body is as high as its back, which is far over its seat, and is left out.
    /// </summary>
    public IEnumerable<Finding> Tops(uint mask)
    {
        foreach (var part in new SolidParts(scene).All(mask))
        {
            var (low, high) = (part.Bounds.Position, part.Bounds.End);
            var size = part.Bounds.Size;
            if (part.Kind.StartsWith("slope", StringComparison.Ordinal) || size.X is < 0.2f or > 4 || size.Z is < 0.2f or > 4 || size.Y is < 0.25f or > 1.6f)
            {
                continue;
            }

            var heights = new List<float>();
            for (var x = low.X + 0.03f; x < high.X; x += 0.05f)
            {
                for (var z = low.Z + 0.03f; z < high.Z; z += 0.05f)
                {
                    if (seen.Under(x, z, high.Y + 0.15f, Mathf.Max(low.Y, high.Y - 0.6f)) is { } top)
                    {
                        heights.Add(top.At.Y);
                    }
                }
            }

            // The height most of the top is seen at, to the centimetre.
            if (heights.GroupBy(h => Mathf.RoundToInt(h * 100)).MaxBy(g => g.Count()) is not { } most || most.Count() < heights.Count * 0.4f)
            {
                continue;
            }

            var over = high.Y - most.Average();
            if (Mathf.Abs(over) is > 0.02f and < 0.25f)
            {
                var middle = part.Bounds.GetCenter() with { Y = high.Y };
                yield return new Finding(over > 0 ? "body over the top" : "body under the top", Mathf.Abs(over) * 100, size.X * size.Z, part.Room, part.Body, middle, middle,
                    string.Create(CultureInfo.InvariantCulture, $"{part.Kind} {Finding.Text(low)} to {Finding.Text(high)}, top seen at {most.Average():0.00}"));
            }
        }
    }

    /// <summary>How an object stands, by its lowest corners: null if one of them touches a surface, or none has a surface near.</summary>
    private Finding? One(string name, List<Vector3> feet, Func<int, bool> own)
    {
        var gaps = feet.DistinctBy(f => (Mathf.RoundToInt(f.X * 100), Mathf.RoundToInt(f.Z * 100)))
            .SelectMany(f => seen.Surfaces(f.X, f.Z, f.Y + Reach, f.Y - Reach).Where(m => !own(m.Thing)).Select(m => (Gap: f.Y - m.At.Y, On: m))).ToList();
        if (gaps.Count == 0)
        {
            return null;
        }

        var (gap, on) = gaps.MinBy(g => Mathf.Abs(g.Gap));
        var thing = seen.Things[on.Thing];
        return Mathf.Abs(gap) < Off ? null
            : new Finding(gap > 0 ? "floats" : "is sunk", Mathf.Abs(gap) * 100, 0, thing.Room, name, on.At, on.At, $"over {thing.Object}, {thing.Mesh}, {thing.Material}");
    }
}
