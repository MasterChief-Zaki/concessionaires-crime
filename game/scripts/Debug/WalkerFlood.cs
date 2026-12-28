using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Game.Player;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// TEST TOOL, not gameplay. Finds everywhere a player can really walk from a place: a body with the walker's own capsule,
/// floor angle, snap and collision mask is pushed a step in eight directions from every place it has reached, with the
/// engine's own <c>MoveAndSlide</c>, until nothing new is reached. Must be run in a physics step.
/// </summary>
public sealed class WalkerFlood : IDisposable
{
    /// <summary>Two floors closer in height than this are one.</summary>
    private const float SameFloor = 0.3f;

    /// <summary>A drop longer than this is a fall: the walker's snap no longer holds it to the floor.</summary>
    private const float FallsFrom = 0.45f;

    /// <summary>Up a stair a push goes less far than a cell is wide: it is repeated until the next cell is reached.</summary>
    private const int MostPushes = 4;

    /// <summary>A place that looks shut in is tried again at this pace, for a second in twice as many directions.</summary>
    private const float EasyPace = 2f;

    private static readonly Vector3[] Ways = Around(8);

    private readonly CharacterBody3D _probe;
    private readonly Aabb _within;
    private readonly float _speed;
    private readonly Dictionary<(int X, int Z), List<int>> _cells = [];
    private readonly List<Place> _places = [];
    private readonly HashSet<(int, int, int)> _ended = [];
    private readonly List<Place> _ends = [];
    private readonly List<(int From, int To)> _steps = [];
    private readonly HashSet<(int, int, int, int, int, ulong)> _stopped = [];
    private readonly List<Stop> _stops = [];
    private readonly List<Fall> _falls = [];
    private readonly List<Vector3> _stuck = [];
    private int _starts;

    /// <param name="scene">The scene to walk in.</param>
    /// <param name="walker">The player's own body, whose capsule and settings are used. It is taken out of the way.</param>
    /// <param name="within">The part of the scene to stay in.</param>
    /// <param name="step">The length of a step and the size of a cell of the floor, in metres.</param>
    public WalkerFlood(Node scene, FirstPersonWalker walker, Aabb within, float step = 0.1f)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(walker);
        _within = within;
        Step = step;
        _speed = step * Engine.PhysicsTicksPerSecond;
        var body = walker.GetNode<CollisionShape3D>("Body");
        Capsule = (CapsuleShape3D)body.Shape;
        _probe = new CharacterBody3D
        {
            Name = "CollisionProbe",
            CollisionLayer = 0,
            CollisionMask = walker.CollisionMask,
            FloorMaxAngle = walker.FloorMaxAngle,
            FloorSnapLength = walker.FloorSnapLength,
            FloorStopOnSlope = walker.FloorStopOnSlope,
            FloorBlockOnWall = walker.FloorBlockOnWall,
            FloorConstantSpeed = walker.FloorConstantSpeed,
            MaxSlides = walker.MaxSlides,
            SafeMargin = walker.SafeMargin,
        };
        _probe.AddChild(new CollisionShape3D { Shape = Capsule, Position = body.Position });
        walker.SetPhysicsProcess(false);
        walker.CollisionLayer = 0;
        scene.AddChild(_probe);
    }

    /// <summary>A place the walker stands at: its foot, and the way the floor faces.</summary>
    public readonly record struct Place(Vector3 At, Vector3 Floor);

    /// <summary>Where the walker was stopped: standing at, by which body and shape, which way that faces and where they touch.</summary>
    public readonly record struct Stop(Place Place, Vector3 Way, Vector3 Normal, Vector3 Touch, ulong Body, ulong Shape);

    /// <summary>A step that ended in a fall. Lost: nothing was below.</summary>
    public readonly record struct Fall(Vector3 From, Vector3 To, bool Lost);

    public CapsuleShape3D Capsule { get; }

    /// <summary>The length of a step and the size of a cell of the floor, in metres.</summary>
    public float Step { get; }

    /// <summary>One place for each cell of floor reached.</summary>
    public IReadOnlyList<Place> Places => _places;

    /// <summary>Every place a step ended at, to about two centimetres: closer to what stops the walker than <see cref="Places"/>.</summary>
    public IReadOnlyList<Place> Ends => _ends;

    public IReadOnlyList<Stop> Stops => _stops;

    public IReadOnlyList<Fall> Falls => _falls;

    /// <summary>Places reached that cannot be left again in any direction.</summary>
    public IReadOnlyList<Vector3> Stuck() => [.. _stuck.Where(at => !WalksOut(at, to => to.DistanceTo(at) > 0.3f))];

    /// <summary>Walks everywhere that can be reached from the places given.</summary>
    public void Run(IEnumerable<Vector3> from)
    {
        ArgumentNullException.ThrowIfNull(from);
        foreach (var start in from)
        {
            _probe.GlobalPosition = start + (Vector3.Up * 0.05f);
            if (Settle(Vector3.Zero))
            {
                Reach(new Place(_probe.GlobalPosition, _probe.GetFloorNormal()), -1);
            }
            else
            {
                GD.PushError($"[collision] nothing to stand on at {start}");
            }
        }

        _starts = _places.Count;
        for (var i = 0; i < _places.Count; i++)
        {
            Spread(i);
        }
    }

    /// <summary>The places from which no way leads back to where the walk began.</summary>
    public IReadOnlyList<Vector3> NoWayBack()
    {
        var into = _steps.ToLookup(s => s.To, s => s.From);
        var back = new bool[_places.Count];
        Array.Fill(back, true, 0, _starts);
        var open = new Stack<int>(Enumerable.Range(0, _starts));
        while (open.TryPop(out var at))
        {
            foreach (var from in into[at].Where(f => !back[f]))
            {
                back[from] = true;
                open.Push(from);
            }
        }

        // A long step can catch on a slope overhead that an easy walk slides along.
        bool HasWayBack(Vector3 to) =>
            _cells.TryGetValue(CellOf(to), out var here) && here.Exists(i => back[i] && Mathf.Abs(_places[i].At.Y - to.Y) < SameFloor);

        return [.. _places.Where((_, i) => !back[i]).Select(p => p.At).Where(at => !WalksOut(at, HasWayBack))];
    }

    public void Dispose() => _probe.QueueFree();

    private static Vector3[] Around(int count) =>
        [.. Enumerable.Range(0, count).Select(i => new Vector3(Mathf.Cos(i * Mathf.Tau / count), 0, Mathf.Sin(i * Mathf.Tau / count)))];

    /// <summary>Whether a second's walk straight on, in any direction, gets the body out of a place.</summary>
    private bool WalksOut(Vector3 from, Func<Vector3, bool> isOut)
    {
        foreach (var way in Around(Ways.Length * 2))
        {
            _probe.GlobalPosition = from;
            for (var i = 0; i < Engine.PhysicsTicksPerSecond && Settle(way * EasyPace); i++)
            {
                if (isOut(_probe.GlobalPosition))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private void Spread(int index)
    {
        var place = _places[index];
        var farthest = 0f;
        foreach (var way in Ways)
        {
            _probe.GlobalPosition = place.At;
            if (!_probe.IsOnFloor())
            {
                Settle(Vector3.Zero);
            }

            var to = place.At;
            for (var push = 0; push < MostPushes && CellOf(to) == CellOf(place.At); push++)
            {
                var from = to;
                _probe.Velocity = way * _speed;
                _probe.MoveAndSlide();
                to = _probe.GlobalPosition;
                if ((to - from).Dot(way) < Step * 0.5f)
                {
                    NoteStop(way);
                    break;
                }

                if (!_probe.IsOnFloor())
                {
                    break;
                }
            }

            farthest = Mathf.Max(farthest, new Vector2(to.X - place.At.X, to.Z - place.At.Z).Length());

            if (!_probe.IsOnFloor())
            {
                var landed = Settle(way * 0.5f);
                to = _probe.GlobalPosition;
                if (!landed || place.At.Y - to.Y > FallsFrom)
                {
                    _falls.Add(new Fall(place.At, to, !landed));
                }

                if (!landed)
                {
                    continue;
                }
            }

            Reach(new Place(to, _probe.GetFloorNormal()), index);
        }

        if (farthest < 0.02f)
        {
            _stuck.Add(place.At);
        }
    }

    /// <summary>Lets the body fall until it stands. False if it falls out of the part of the scene it is kept to.</summary>
    private bool Settle(Vector3 drift)
    {
        for (var i = 0; i < 600; i++)
        {
            _probe.Velocity = drift + (Vector3.Down * _speed);
            _probe.MoveAndSlide();
            if (_probe.IsOnFloor())
            {
                return true;
            }

            if (_probe.GlobalPosition.Y < _within.Position.Y - 2f)
            {
                return false;
            }
        }

        return false;
    }

    private (int X, int Z) CellOf(Vector3 at) => (Mathf.FloorToInt(at.X / Step), Mathf.FloorToInt(at.Z / Step));

    private void Reach(Place place, int from)
    {
        var at = place.At;
        if (!_within.HasPoint(at))
        {
            return;
        }

        if (_ended.Add((Mathf.RoundToInt(at.X * 50), Mathf.RoundToInt(at.Y * 20), Mathf.RoundToInt(at.Z * 50))))
        {
            _ends.Add(place);
        }

        var cell = CellOf(at);
        if (!_cells.TryGetValue(cell, out var here))
        {
            _cells[cell] = here = [];
        }

        var index = here.FindIndex(i => Mathf.Abs(_places[i].At.Y - at.Y) < SameFloor);
        if (index >= 0)
        {
            index = here[index];
        }
        else
        {
            index = _places.Count;
            here.Add(index);
            _places.Add(place);
        }

        if (from >= 0 && from != index)
        {
            _steps.Add((from, index));
        }
    }

    /// <summary>Notes the body that stands most squarely in the way, once for each spot and side of it.</summary>
    private void NoteStop(Vector3 way)
    {
        var best = 0.2f;
        Stop? stop = null;
        var place = new Place(_probe.GlobalPosition, _probe.IsOnFloor() ? _probe.GetFloorNormal() : Vector3.Up);
        for (var i = 0; i < _probe.GetSlideCollisionCount(); i++)
        {
            using var hit = _probe.GetSlideCollision(i);
            for (var k = 0; k < hit.GetCollisionCount(); k++)
            {
                var normal = hit.GetNormal(k);
                var against = -normal.Dot(way);
                if (against > best && normal.Y < Mathf.Cos(_probe.FloorMaxAngle) && hit.GetCollider(k) is { } body)
                {
                    best = against;
                    stop = new Stop(place, way, normal, hit.GetPosition(k), body.GetInstanceId(), hit.GetColliderShape(k)?.GetInstanceId() ?? 0);
                }
            }
        }

        if (stop is { } s)
        {
            var at = s.Place.At;
            var side = Mathf.RoundToInt(Mathf.Atan2(s.Normal.Z, s.Normal.X) * 8 / Mathf.Tau);
            if (_stopped.Add((Mathf.RoundToInt(at.X * 20), Mathf.RoundToInt(at.Y * 4), Mathf.RoundToInt(at.Z * 20), side, 0, s.Shape)))
            {
                _stops.Add(s);
            }
        }
    }
}
