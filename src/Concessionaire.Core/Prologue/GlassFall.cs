using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Concessionaire.Core.Prologue;

/// <summary>Where something is and how it is turned.</summary>
public readonly record struct FallPose(Vector3 Position, Quaternion Rotation);

/// <summary>What a glass breaks into, from the largest piece to the smallest, and the wine it held.</summary>
public enum GlassPieceKind
{
    /// <summary>The foot with its stem, whole.</summary>
    Foot,

    /// <summary>The bottom of the bowl, its edge jagged.</summary>
    Bowl,

    /// <summary>A curved piece of the bowl's wall.</summary>
    Shard,

    /// <summary>A long thin sliver.</summary>
    Splinter,

    /// <summary>A crumb of glass.</summary>
    Chip,

    /// <summary>A drop of the wine.</summary>
    Drop,
}

/// <summary>One piece of a broken glass.</summary>
/// <param name="Glass">The glass it came from.</param>
/// <param name="Kind">What it is.</param>
/// <param name="Variant">Which of its kind's shapes it has (any non-negative number; the shapes repeat).</param>
/// <param name="Scale">Its size against that shape.</param>
/// <param name="Rest">Where it ends up lying.</param>
public sealed record GlassPiece(int Glass, GlassPieceKind Kind, int Variant, float Scale, FallPose Rest);

/// <summary>A glass on the tray: where it leaves from, and the spot on the floor where it breaks.</summary>
/// <param name="From">Its foot, as the tray goes.</param>
/// <param name="To">Where it lands, at floor height.</param>
/// <param name="Toss">How fast it is thrown up as the tray goes, in metres a second (negative: down).</param>
public sealed record GlassDrop(FallPose From, Vector3 To, float Toss);

/// <summary>The tray: where it leaves from, where it comes to rest on the floor, and which way round it lies then.</summary>
/// <param name="From">The middle of its underside, as she lets go.</param>
/// <param name="To">Where its middle comes to rest, at floor height.</param>
/// <param name="Toss">How fast it is thrown up as she lets go, in metres a second.</param>
/// <param name="Radius">From its middle to its rim.</param>
/// <param name="RestYaw">Its heading at rest, in radians.</param>
public sealed record TrayDrop(FallPose From, Vector3 To, float Toss, float Radius, float RestYaw);

/// <summary>
/// The fall of Nadia's tray, worked out rather than simulated: where the tray, the glasses and every piece of them
/// are is a function of the time since she let go, and of nothing else. The glasses fall under gravity and break
/// where they land; their pieces hop, slide and lie still; the wine spreads; the tray lands on its rim and rattles
/// flat, with none of the pieces in it. After <see cref="Settled"/> nothing moves, so the end of the fall can be shown without it (reduced motion,
/// the card that ends the prologue, the office the investigator finds). The same seed gives the same pieces.
/// </summary>
public sealed class GlassFall
{
    public const float Gravity = 9.81f;

    /// <summary>How long the tray rattles on the floor before it lies still, in seconds.</summary>
    public const float RattleSeconds = 0.95f;

    /// <summary>How long a glass's wine takes to spread to its full pool, in seconds.</summary>
    public const float SpreadSeconds = 0.7f;

    /// <summary>What a piece keeps of its upward speed at its one small bounce.</summary>
    private const float Bounce = 0.28f;

    /// <summary>What a piece keeps of its speed along the floor after each contact.</summary>
    private const float AfterBounce = 0.45f;

    private const float AfterSlide = 0.3f;
    private const float SlideSeconds = 0.35f;
    private const float TrayTilt = 0.62f;

    /// <summary>Each kind: how many a glass breaks into, how far they lie from where it broke, how high they hop, their size.</summary>
    private static readonly Recipe[] Recipes =
    [
        new(GlassPieceKind.Foot, 1, 0.05f, 0.13f, 0.5f, 0.8f, 1f, 1f),
        new(GlassPieceKind.Bowl, 1, 0.03f, 0.1f, 0.35f, 0.6f, 1f, 1f),
        new(GlassPieceKind.Shard, 11, 0.05f, 0.32f, 0.6f, 1.5f, 0.8f, 1.35f),
        new(GlassPieceKind.Splinter, 18, 0.04f, 0.46f, 0.7f, 2.1f, 0.8f, 1.5f),
        new(GlassPieceKind.Chip, 30, 0.02f, 0.62f, 0.6f, 2.3f, 0.7f, 1.7f),
        new(GlassPieceKind.Drop, 12, 0.07f, 0.36f, 0.6f, 1.8f, 0.5f, 1.2f),
    ];

    private readonly GlassDrop[] _glasses;
    private readonly TrayDrop _tray;
    private readonly float[] _landsAt;
    private readonly Quaternion[] _tumble;
    private readonly float _trayLandsAt;
    private readonly List<GlassPiece> _pieces = [];
    private readonly List<Flight> _flights = [];

    /// <param name="glasses">The glasses on the tray.</param>
    /// <param name="tray">The tray.</param>
    /// <param name="seed">Picks how the glasses break.</param>
    /// <param name="keepClear">Spots on the floor no piece comes to rest on, and how far around them stays clear.</param>
    public GlassFall(IReadOnlyList<GlassDrop> glasses, TrayDrop tray, int seed, IReadOnlyList<(Vector3 Centre, float Radius)>? keepClear = null)
    {
        ArgumentNullException.ThrowIfNull(glasses);
        ArgumentNullException.ThrowIfNull(tray);
        _glasses = [.. glasses];
        _tray = tray;
        _trayLandsAt = FallSeconds(tray.From.Position.Y - TrayLandingHeight, tray.Toss);
        _landsAt = [.. _glasses.Select(g => FallSeconds(g.From.Position.Y - g.To.Y, g.Toss))];

        // The tray keeps its own place clear too, a finger's breadth round it.
        (Vector3 Centre, float Radius)[] clear = [.. keepClear ?? [], (tray.To, tray.Radius + 0.01f)];
        var random = new Random(seed);
        _tumble = [.. _glasses.Select(g => Tumble(g, random))];
        for (var i = 0; i < _glasses.Length; i++)
        {
            Break(i, random, clear);
        }

        Settled = Math.Max(
            _trayLandsAt + RattleSeconds,
            _landsAt.Select((at, i) => at + Math.Max(SpreadSeconds, _flights.Where((_, p) => _pieces[p].Glass == i).Max(f => f.Seconds))).DefaultIfEmpty(0).Max());
    }

    /// <summary>Every piece the glasses break into; <see cref="Piece"/> says where one is.</summary>
    public IReadOnlyList<GlassPiece> Pieces => _pieces;

    public int GlassCount => _glasses.Length;

    /// <summary>When the tray's rim meets the floor, in seconds after she let go.</summary>
    public double TrayLandsAt => _trayLandsAt;

    /// <summary>When everything has come to rest.</summary>
    public double Settled { get; }

    private float TrayLandingHeight => _tray.To.Y + (_tray.Radius * MathF.Sin(TrayTilt));

    /// <summary>When a glass meets the floor and breaks.</summary>
    public double GlassLandsAt(int glass) => _landsAt[glass];

    /// <summary>Where a glass breaks.</summary>
    public Vector3 BreaksAt(int glass) => _glasses[glass].To;

    /// <summary>A glass still whole, or null once it has broken.</summary>
    public FallPose? Glass(int glass, double time)
    {
        var t = Math.Max(0f, (float)time);
        if (t >= _landsAt[glass])
        {
            return null;
        }

        var drop = _glasses[glass];
        var share = t / _landsAt[glass];
        return new FallPose(
            Ballistic(drop.From.Position, drop.To, drop.Toss, t, share),
            Quaternion.Normalize(Quaternion.Slerp(Quaternion.Identity, _tumble[glass], share) * drop.From.Rotation));
    }

    /// <summary>The tray: falling, then rattling round on its rim, each time flatter, then still.</summary>
    public FallPose Tray(double time)
    {
        var t = Math.Max(0f, (float)time);
        var drift = _tray.To - _tray.From.Position;
        var across = new Vector3(drift.Z, 0, -drift.X);
        var axis = across.LengthSquared() > 1e-8f ? Vector3.Normalize(across) : Vector3.UnitX;
        var heading = Quaternion.CreateFromAxisAngle(Vector3.UnitY, _tray.RestYaw);
        if (t < _trayLandsAt)
        {
            var share = t / _trayLandsAt;
            var landing = _tray.To with { Y = TrayLandingHeight };
            var landed = Quaternion.CreateFromAxisAngle(axis, TrayTilt) * heading;
            return new FallPose(
                Ballistic(_tray.From.Position, landing, _tray.Toss, t, share),
                Quaternion.Normalize(Quaternion.Slerp(_tray.From.Rotation, landed, share)));
        }

        var since = t - _trayLandsAt;
        if (since >= RattleSeconds || time >= Settled)
        {
            return new FallPose(_tray.To, heading);
        }

        // Like a dropped coin: it rolls round its rim, faster and flatter.
        var left = 1f - (since / RattleSeconds);
        var tilt = TrayTilt * left * left * MathF.Abs(MathF.Cos(since * 13f));
        var round = Quaternion.CreateFromAxisAngle(Vector3.UnitY, since * 7f);
        return new FallPose(
            _tray.To + new Vector3(0, _tray.Radius * MathF.Sin(tilt), 0),
            Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.Transform(axis, round), tilt) * heading));
    }

    /// <summary>A piece of a broken glass, or null while its glass is whole.</summary>
    public FallPose? Piece(int piece, double time)
    {
        var made = _pieces[piece];
        var flight = _flights[piece];
        var since = (float)time - _landsAt[made.Glass];
        if (since < 0)
        {
            return null;
        }

        if (since >= flight.Seconds || time >= Settled)
        {
            return made.Rest;
        }

        var from = _glasses[made.Glass].To;
        var second = flight.Up * Bounce;
        var (first, last) = (2 * flight.Up / Gravity, 2 * second / Gravity);
        float height, travelled;
        if (since < first)
        {
            height = Hop(flight.Up, since);
            travelled = since;
        }
        else if (since < first + last)
        {
            height = Hop(second, since - first);
            travelled = first + (AfterBounce * (since - first));
        }
        else
        {
            var slid = (since - first - last) / SlideSeconds;
            height = 0;
            travelled = first + (AfterBounce * last) + (AfterSlide * SlideSeconds * (slid - (slid * slid / 2)));
        }

        // It turns in the air and has done turning when it lies still.
        var turning = 1f - (since / flight.Seconds);
        return new FallPose(
            new Vector3(from.X + (flight.Along.X * travelled), made.Rest.Position.Y + height, from.Z + (flight.Along.Y * travelled)),
            Quaternion.Normalize(Quaternion.CreateFromAxisAngle(flight.Axis, flight.Turns * turning * turning) * made.Rest.Rotation));
    }

    /// <summary>How far a glass's wine has spread, 0 before it breaks to 1.</summary>
    public float Spread(int glass, double time)
    {
        var share = Math.Clamp(((float)time - _landsAt[glass]) / SpreadSeconds, 0f, 1f);
        return 1f - ((1f - share) * (1f - share));
    }

    private static float Hop(float up, float t) => MathF.Max(0, (up * t) - (Gravity / 2 * t * t));

    /// <summary>How long a fall from this height takes, thrown up at <paramref name="toss"/>.</summary>
    private static float FallSeconds(float height, float toss)
    {
        if (height <= 0)
        {
            throw new ArgumentException("The tray falls from above the floor.", nameof(height));
        }

        return (toss + MathF.Sqrt((toss * toss) + (2 * Gravity * height))) / Gravity;
    }

    private static Vector3 Ballistic(Vector3 from, Vector3 to, float toss, float t, float share)
    {
        var at = Vector3.Lerp(from, to, share);
        at.Y = from.Y + (toss * t) - (Gravity / 2 * t * t);
        return at;
    }

    /// <summary>How far round a glass has turned by the time it lands: forwards the way it goes, and a little askew.</summary>
    private static Quaternion Tumble(GlassDrop drop, Random random)
    {
        var way = drop.To - drop.From.Position;
        var axis = Vector3.Normalize(new Vector3(way.Z, 0.001f, -way.X) + new Vector3(Between(random, -0.12f, 0.12f), 0, Between(random, -0.12f, 0.12f)));
        return Quaternion.CreateFromAxisAngle(axis, Between(random, 1.7f, 2.5f));
    }

    private static float Between(Random random, float low, float high) => low + ((high - low) * (float)random.NextDouble());

    private void Break(int glass, Random random, IReadOnlyList<(Vector3 Centre, float Radius)> keepClear)
    {
        var drop = _glasses[glass];
        var way = new Vector2(drop.To.X - drop.From.Position.X, drop.To.Z - drop.From.Position.Z);
        way = way.LengthSquared() > 1e-8f ? Vector2.Normalize(way) : Vector2.Zero;
        var broke = new Vector2(drop.To.X, drop.To.Z);
        var lying = new List<Vector2>();
        foreach (var recipe in Recipes)
        {
            for (var i = 0; i < recipe.Count; i++)
            {
                var rest = Vector2.Zero;
                var room = float.MinValue;

                // Of a few places it might lie, the one with the most room, so the pieces never heap up.
                for (var tried = 0; tried < 7; tried++)
                {
                    var angle = Between(random, 0, MathF.Tau);
                    var share = MathF.Pow((float)random.NextDouble(), 0.75f);
                    var far = recipe.Near + ((recipe.Far - recipe.Near) * share);
                    var place = StepAside(broke + (new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * far) + (way * far * 0.35f), keepClear);
                    var nearest = lying.Count == 0 ? float.MaxValue : lying.Min(l => Vector2.Distance(l, place));
                    if (nearest > room)
                    {
                        (rest, room) = (place, nearest);
                    }
                }

                lying.Add(rest);
                var up = Between(random, recipe.Low, recipe.High);
                var hops = 2 * up / Gravity;
                var travel = hops + (AfterBounce * Bounce * hops) + (AfterSlide * SlideSeconds / 2);
                var axis = Vector3.Normalize(new Vector3(Between(random, -1, 1), Between(random, -0.4f, 0.4f), Between(random, -1, 1)) + new Vector3(0.001f, 0, 0));
                _flights.Add(new Flight((rest - broke) / travel, up, axis, Between(random, 5f, 16f) * (random.Next(2) == 0 ? 1 : -1), hops + (Bounce * hops) + SlideSeconds));
                _pieces.Add(new GlassPiece(
                    glass,
                    recipe.Kind,
                    random.Next(1000),
                    Between(random, recipe.Small, recipe.Large),
                    new FallPose(new Vector3(rest.X, drop.To.Y, rest.Y), Quaternion.CreateFromAxisAngle(Vector3.UnitY, Between(random, 0, MathF.Tau)))));
            }
        }
    }

    /// <summary>A place moved out of the spots that stay clear: straight outwards, or round the spot if another lies there.</summary>
    private static Vector2 StepAside(Vector2 place, IReadOnlyList<(Vector3 Centre, float Radius)> keepClear)
    {
        const int Turns = 24;
        foreach (var (centre, radius) in keepClear)
        {
            var middle = new Vector2(centre.X, centre.Z);
            var off = place - middle;
            var far = off.Length();
            if (far >= radius)
            {
                continue;
            }

            var outwards = (far > 1e-4f ? off / far : Vector2.UnitX) * (radius + (0.3f * (radius - far)));
            place = Enumerable.Range(0, Turns)
                .Select(turn => middle + Vector2.Transform(outwards, Matrix3x2.CreateRotation(MathF.Tau / Turns * (turn % 2 == 0 ? turn / 2 : -(turn + 1) / 2))))
                .Where(p => keepClear.All(k => Vector2.Distance(p, new Vector2(k.Centre.X, k.Centre.Z)) >= k.Radius))
                .FirstOrDefault(middle + outwards);
        }

        return place;
    }

    private sealed record Recipe(GlassPieceKind Kind, int Count, float Near, float Far, float Low, float High, float Small, float Large);

    /// <summary>How a piece leaves the break: its speed along the floor and upwards, its spin, and when it lies still.</summary>
    private sealed record Flight(Vector2 Along, float Up, Vector3 Axis, float Turns, float Seconds);
}
