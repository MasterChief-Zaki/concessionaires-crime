using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Concessionaire.Game.Investigation;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>TEST TOOL, not gameplay. One place where what stops a walker and what is seen do not agree.</summary>
/// <param name="Kind">What is wrong there.</param>
/// <param name="Size">By how many centimetres.</param>
/// <param name="Area">Over how many square metres one can stand and meet it.</param>
/// <param name="Room">The room it is in.</param>
/// <param name="What">The path of the object, or of the body.</param>
/// <param name="At">Where it is worst.</param>
/// <param name="Stand">Where the walker's foot is then.</param>
/// <param name="Note">What else helps to find it.</param>
public sealed record Finding(string Kind, float Size, float Area, string Room, string What, Vector3 At, Vector3 Stand, string Note)
{
    public static string Text(Vector3 p) => string.Create(CultureInfo.InvariantCulture, $"({p.X:0.00}, {p.Y:0.00}, {p.Z:0.00})");

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Kind}\t{Size:0.0} cm\t{Area:0.00} m2\t{Room}\t{What}\tat {Text(At)}\tfrom {Text(Stand)}\t{Note}");
}

/// <summary>TEST TOOL, not gameplay. Compares where a walker got to with what is seen there.</summary>
public sealed class CollisionFindings(Node3D scene, WalkerFlood flood, VisibleTriangles seen)
{
    /// <summary>The heights over the floor between which something is walked into, and the lower mark on a ramp, where steps are seen.</summary>
    private const float Low = 0.15f;
    private const float High = 1.65f;
    private const float LowOnRamp = 0.3f;

    /// <summary>A stair's lowest riser is a little higher than the lower mark.</summary>
    private const float Riser = 0.2f;

    /// <summary>What is let pass: a moulding that stands out from its wall, a box a little wider than its table, a garden that is not level.</summary>
    private const float WalksIn = 0.08f;
    private const float StopsEarly = 0.12f;
    private const float FloorOff = 0.08f;

    /// <summary>Nearer than this to the capsule's middle line, a thing is cut open by the camera.</summary>
    private const float Through = 0.05f;

    /// <summary>How far beyond the floor reached a gap is followed, and the least floor that counts, in square metres.</summary>
    private const float GapDepth = 2f;
    private const float GapArea = 0.2f;

    private readonly float _radius = flood.Capsule.Radius;
    private readonly float _height = flood.Capsule.Height;
    private readonly float _cell = flood.Step * flood.Step;

    /// <summary>What the capsule goes into: hard things between a hand's breadth over the floor and the top of the head.</summary>
    public List<Finding> WalkedInto()
    {
        var ends = flood.Ends;
        var met = new List<(VisibleTriangles.Meeting Meeting, Vector3 Stand)>[ends.Count];
        Parallel.For(0, ends.Count, () => new Dictionary<int, VisibleTriangles.Meeting>(), (i, _, near) =>
        {
            var place = ends[i];
            var body = new VisibleTriangles.Body(place.At, place.Floor, _radius, _height, Flat(place) ? Low : LowOnRamp, High);
            seen.Near(body, _radius - WalksIn, near);
            met[i] = [.. near.Values.Where(m => !seen.Things[m.Thing].Soft && !IsRiser(m, place.At)).Select(m => (m, place.At))];
            return near;
        }, _ => { });

        return [.. met.SelectMany(m => m).GroupBy(m => seen.Things[m.Meeting.Thing].Object)
            .SelectMany(thing => Clusters(thing, m => m.Meeting.At, 0.5f))
            .Select(cluster =>
            {
                var (worst, stand) = cluster.MinBy(m => m.Meeting.Distance);
                var thing = seen.Things[worst.Thing];
                var cells = cluster.Select(m => (Mathf.FloorToInt(m.Stand.X / flood.Step), Mathf.FloorToInt(m.Stand.Z / flood.Step))).Distinct().Count();
                return new Finding("walks into", (_radius - worst.Distance) * 100, cells * _cell, thing.Room, thing.Object, worst.At, stand,
                    $"{(worst.Distance < Through ? "right through" : "partly")}, {thing.Mesh}, {thing.Material}, {BodyOf(thing.Owner)}");
            })];
    }

    /// <summary>Bodies that stop the capsule though it could go on before it touched anything seen.</summary>
    public List<Finding> StoppedEarly()
    {
        var free = new float[flood.Stops.Count];
        Parallel.For(0, free.Length, i => free[i] = Free(flood.Stops[i]));
        var solids = new SolidParts(scene);
        return [.. flood.Stops.Select((stop, i) => (Stop: stop, Free: free[i])).Where(s => s.Free > StopsEarly)
            .GroupBy(s => PartOf(solids, s.Stop))
            .SelectMany(part => Clusters(part, s => s.Stop.Touch, 0.5f).Select(cluster =>
            {
                var worst = cluster.MaxBy(s => s.Free);
                return new Finding("stopped early", worst.Free * 100, cluster.Count * _cell, part.Key?.Room ?? "", part.Key?.Body ?? "",
                    worst.Stop.Touch, worst.Stop.Place.At, Describe(part.Key));
            }))];
    }

    /// <summary>Floor that looks as if one could walk on over it, where one is stopped all the same.</summary>
    public List<Finding> LooksOpen()
    {
        var known = new Dictionary<(int X, int Z), List<float>>();
        bool Mark(Vector3 at)
        {
            var cell = (Mathf.FloorToInt(at.X / flood.Step), Mathf.FloorToInt(at.Z / flood.Step));
            var heights = known.TryGetValue(cell, out var there) ? there : known[cell] = [];
            var isNew = heights.TrueForAll(h => Mathf.Abs(h - at.Y) > 0.3f);
            if (isNew)
            {
                heights.Add(at.Y);
            }

            return isNew;
        }

        foreach (var place in flood.Places)
        {
            Mark(place.At);
        }

        var open = new Queue<(Vector3 At, int Steps)>(flood.Places.Where(Flat).Select(p => (p.At, 0)));
        var gaps = new List<Vector3>();
        while (open.TryDequeue(out var here))
        {
            foreach (var way in (ReadOnlySpan<Vector3>)[Vector3.Left, Vector3.Right, Vector3.Forward, Vector3.Back])
            {
                var next = here.At + (way * flood.Step);
                if ((here.Steps + 1) * flood.Step > GapDepth || !Mark(next) || seen.Under(next.X, next.Z, next.Y + 0.2f, next.Y - 0.2f) is not { } floor)
                {
                    continue;
                }

                if (seen.Nearest(new VisibleTriangles.Body(floor.At, Vector3.Up, _radius - 0.02f, _height, 0.1f, _height), _radius - 0.02f) is null)
                {
                    open.Enqueue((floor.At, here.Steps + 1));

                    // The first step beyond is only the margin a body keeps.
                    if (here.Steps > 0)
                    {
                        gaps.Add(floor.At);
                    }
                }
            }
        }

        var solids = new SolidParts(scene);
        return [.. Clusters(gaps, g => g, flood.Step * 1.5f).Where(c => c.Count * _cell >= GapArea).Select(cluster =>
        {
            var stop = flood.Stops.MinBy(s => cluster.Min(g => g.DistanceSquaredTo(s.Place.At)));
            var part = PartOf(solids, stop);
            var middle = cluster.Aggregate(Vector3.Zero, (sum, g) => sum + g) / cluster.Count;
            return new Finding("looks open", 0, cluster.Count * _cell, part?.Room ?? "", part?.Body ?? "", middle, stop.Place.At, Describe(part));
        })];
    }

    /// <summary>Level floor that is seen higher or lower than one stands, or not at all, but for what is walked into.</summary>
    public List<Finding> Floors(IEnumerable<Finding> walkedInto)
    {
        var walked = walkedInto.Select(f => f.What).ToHashSet(StringComparer.Ordinal);
        var off = new List<(Vector3 At, float Over, VisibleTriangles.Thing? On)>();
        foreach (var place in flood.Places.Where(Flat))
        {
            var under = seen.Under(place.At.X, place.At.Z, place.At.Y + 0.35f, place.At.Y - 0.6f);
            var thing = under is { } met ? seen.Things[met.Thing] : null;
            var over = under is { } floor ? place.At.Y - floor.At.Y : 0;
            if (thing is null || (Mathf.Abs(over) > FloorOff && !thing.Soft && !walked.Contains(thing.Object)))
            {
                off.Add((place.At, over, thing));
            }
        }

        return [.. off.GroupBy(o => (o.On, Higher: o.Over > 0)).SelectMany(on => Clusters(on, o => o.At, flood.Step * 2).Select(cluster =>
        {
            var worst = cluster.MaxBy(o => Mathf.Abs(o.Over));
            var kind = on.Key.On is null ? "no floor seen" : on.Key.Higher ? "stands over the floor" : "stands in the floor";
            return new Finding(kind, Mathf.Abs(worst.Over) * 100, cluster.Count * _cell, on.Key.On?.Room ?? "", on.Key.On?.Object ?? "", worst.At, worst.At, on.Key.On?.Material ?? "");
        }))];
    }

    /// <summary>Falls, places one cannot move from, and places with no way back.</summary>
    public List<Finding> Traps() =>
    [
        .. Clusters(flood.Falls, f => f.From, 0.5f).Select(c => c.MaxBy(f => f.From.Y - f.To.Y))
            .Select(f => new Finding(f.Lost ? "falls out of the world" : "falls", (f.From.Y - f.To.Y) * 100, 0, "", "", f.To, f.From, "")),
        .. Clusters(flood.Stuck(), s => s, 0.5f).Select(c => new Finding("stuck", 0, c.Count * _cell, "", "", c[0], c[0], "")),
        .. Clusters(flood.NoWayBack(), s => s, 0.5f).Select(c => new Finding("no way back", 0, c.Count * _cell, "", "", c[0], c[0], "")),
    ];

    /// <summary>How much floor was reached in each room.</summary>
    public IEnumerable<string> Rooms() =>
        flood.Places.GroupBy(p => seen.Under(p.At.X, p.At.Z, p.At.Y + 0.35f, p.At.Y - 0.6f) is { } u ? seen.Things[u.Thing].Room : "nothing seen")
            .OrderByDescending(r => r.Count()).Select(r => string.Create(CultureInfo.InvariantCulture, $"{r.Key} {r.Count() * _cell:0.0} m2"));

    private static bool Flat(WalkerFlood.Place place) => place.Floor.Y > 0.99f;

    private bool IsRiser(VisibleTriangles.Meeting met, Vector3 foot) =>
        met.At.Y - foot.Y < Riser && (seen.Things[met.Thing].Mesh.Contains("Stair", StringComparison.Ordinal) || seen.Things[met.Thing].Mesh.Contains("Steps", StringComparison.Ordinal));

    /// <summary>How much further the capsule could go against a stop before it met anything visible, up to a metre.</summary>
    private float Free(WalkerFlood.Stop stop)
    {
        var way = -new Vector3(stop.Normal.X, 0, stop.Normal.Z).Normalized();
        var gone = 0f;
        while (gone < 1f)
        {
            var body = new VisibleTriangles.Body(stop.Place.At + (way * gone), stop.Place.Floor, _radius, _height, 0.05f, _height);
            var gap = (seen.Nearest(body, _radius + 0.3f, way)?.Distance ?? (_radius + 0.3f)) - _radius;
            if (gap < 0.003f)
            {
                return gone;
            }

            gone += Mathf.Max(gap, 0.005f);
        }

        return 1f;
    }

    private static SolidParts.Part? PartOf(SolidParts solids, WalkerFlood.Stop stop) =>
        GodotObject.InstanceFromId(stop.Shape) is CollisionShape3D shape ? solids.At(shape, stop.Touch) : null;

    private static string Describe(SolidParts.Part? part) =>
        part is null ? "" : $"{part.Kind} {Finding.Text(part.Bounds.Position)} to {Finding.Text(part.Bounds.End)}";

    /// <summary>The object's own body, if it has one that stops a walker.</summary>
    private static string BodyOf(Node3D owner)
    {
        var bodies = owner.FindChildren("*", nameof(CollisionShape3D), true, false).OfType<CollisionShape3D>()
            .Where(s => !s.Disabled && s.GetParent() is PhysicsBody3D { CollisionLayer: var layer } && (layer & Interactable.WorldLayer) != 0)
            .Select(s => s.Shape switch
            {
                BoxShape3D b => string.Create(CultureInfo.InvariantCulture, $"box {b.Size.X:0.00} x {b.Size.Y:0.00} x {b.Size.Z:0.00}"),
                CylinderShape3D c => string.Create(CultureInfo.InvariantCulture, $"cylinder of radius {c.Radius:0.00}, height {c.Height:0.00}"),
                _ => s.Shape?.GetType().Name ?? "",
            }).ToList();
        return bodies.Count == 0 ? "no body of its own" : "its body: " + string.Join(" + ", bodies);
    }

    /// <summary>Splits things into groups that lie together: in the same or neighbouring cells of this size.</summary>
    private static List<List<T>> Clusters<T>(IEnumerable<T> items, Func<T, Vector3> at, float size)
    {
        var cells = items.GroupBy(i => (Vector3I)(at(i) / size).Floor()).ToDictionary(g => g.Key, g => g.ToList());
        var clusters = new List<List<T>>();
        while (cells.Count > 0)
        {
            var open = new Stack<Vector3I>([cells.Keys.First()]);
            var cluster = new List<T>();
            while (open.TryPop(out var cell))
            {
                if (!cells.Remove(cell, out var here))
                {
                    continue;
                }

                cluster.AddRange(here);
                for (var i = 0; i < 27; i++)
                {
                    open.Push(cell + new Vector3I((i % 3) - 1, (i / 3 % 3) - 1, (i / 9) - 1));
                }
            }

            clusters.Add(cluster);
        }

        return clusters;
    }
}
