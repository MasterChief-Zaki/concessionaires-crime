using System;
using System.Linq;
using System.Numerics;
using Concessionaire.Core.Prologue;
using Xunit;

namespace Concessionaire.Core.Tests.Prologue;

public class GlassFallTests
{
    private const float Floor = 5.4f;
    private const float TrayRadius = 0.186f;

    private static readonly FallPose InHand = new(new Vector3(-8.5f, 6.5f, -9.4f), Quaternion.CreateFromYawPitchRoll(0.2f, 0.05f, 0));

    private static GlassFall Fall(int seed = 7, params (Vector3 Centre, float Radius)[] keepClear) => new(
        [
            new GlassDrop(InHand with { Position = new Vector3(-8.57f, 6.52f, -9.4f) }, new Vector3(-8.75f, Floor, -9.85f), -0.2f),
            new GlassDrop(InHand with { Position = new Vector3(-8.43f, 6.52f, -9.44f) }, new Vector3(-8.2f, Floor, -9.75f), 0.35f),
        ],
        new TrayDrop(InHand, new Vector3(-8.5f, Floor, -9.7f), 0.1f, TrayRadius, 0.5f),
        seed,
        keepClear);

    private static double[] Times(GlassFall fall) => [.. Enumerable.Range(0, 400).Select(i => i * (fall.Settled + 0.3) / 399)];

    [Fact]
    public void Everything_starts_where_it_was_on_the_tray()
    {
        var fall = Fall();

        Assert.Equal(InHand.Position, fall.Tray(0).Position);
        Assert.Equal(1f, MathF.Abs(Quaternion.Dot(InHand.Rotation, fall.Tray(0).Rotation)), 4);
        Assert.Equal(new Vector3(-8.57f, 6.52f, -9.4f), fall.Glass(0, 0)!.Value.Position);
        Assert.Equal(1f, MathF.Abs(Quaternion.Dot(InHand.Rotation, fall.Glass(0, 0)!.Value.Rotation)), 4);
        Assert.All(Enumerable.Range(0, fall.Pieces.Count), p => Assert.Null(fall.Piece(p, 0)));
    }

    [Fact]
    public void Nothing_goes_below_the_floor()
    {
        var fall = Fall();
        foreach (var t in Times(fall))
        {
            var tray = fall.Tray(t);
            for (var a = 0; a < 24; a++)
            {
                // The lowest point of the rim, not only the middle.
                var rim = new Vector3(MathF.Cos(a * MathF.Tau / 24), 0, MathF.Sin(a * MathF.Tau / 24)) * TrayRadius;
                Assert.True((tray.Position + Vector3.Transform(rim, tray.Rotation)).Y >= Floor - 1e-3f, $"the tray's rim is in the floor at {t:0.000} s");
            }

            Assert.All(Enumerable.Range(0, fall.GlassCount), g => Assert.True(fall.Glass(g, t) is not { } glass || glass.Position.Y >= Floor));
            Assert.All(Enumerable.Range(0, fall.Pieces.Count), p => Assert.True(fall.Piece(p, t) is not { } piece || piece.Position.Y >= Floor - 1e-4f));
        }
    }

    [Fact]
    public void A_glass_falls_under_gravity_and_breaks_when_it_lands()
    {
        var fall = Fall();
        for (var g = 0; g < fall.GlassCount; g++)
        {
            var lands = fall.GlassLandsAt(g);
            var toss = g == 0 ? -0.2 : 0.35;
            Assert.Equal(6.52 - Floor, (GlassFall.Gravity / 2 * lands * lands) - (toss * lands), 3);

            var last = fall.Glass(g, lands - 1e-4)!.Value.Position;
            Assert.True(Vector3.Distance(last, fall.BreaksAt(g)) < 0.01f);
            Assert.Null(fall.Glass(g, lands));
            Assert.Equal(0f, fall.Spread(g, lands));
            Assert.All(
                Enumerable.Range(0, fall.Pieces.Count).Where(p => fall.Pieces[p].Glass == g),
                p => Assert.True(Vector3.Distance(fall.Piece(p, lands)!.Value.Position, fall.BreaksAt(g)) < 0.001f));
        }
    }

    [Fact]
    public void The_glasses_do_not_break_at_once()
    {
        var fall = Fall();

        Assert.True(Math.Abs(fall.GlassLandsAt(0) - fall.GlassLandsAt(1)) > 0.04);
        Assert.True(fall.TrayLandsAt < fall.GlassLandsAt(1) + 0.3);
    }

    [Fact]
    public void The_tray_lands_without_a_jump_and_lies_flat()
    {
        var fall = Fall();
        var before = fall.Tray(fall.TrayLandsAt - 1e-4);
        var after = fall.Tray(fall.TrayLandsAt + 1e-4);

        Assert.True(Vector3.Distance(before.Position, after.Position) < 0.005f);
        Assert.True(MathF.Abs(Quaternion.Dot(before.Rotation, after.Rotation)) > 0.9999f);

        var rest = fall.Tray(fall.Settled);
        Assert.Equal(new Vector3(-8.5f, Floor, -9.7f), rest.Position);
        Assert.True(Vector3.Distance(Vector3.UnitY, Vector3.Transform(Vector3.UnitY, rest.Rotation)) < 1e-4f);
    }

    [Fact]
    public void Pieces_come_to_rest_without_a_jump()
    {
        var fall = Fall();
        for (var p = 0; p < fall.Pieces.Count; p++)
        {
            var previous = fall.Piece(p, fall.GlassLandsAt(fall.Pieces[p].Glass))!.Value.Position;
            for (var t = fall.GlassLandsAt(fall.Pieces[p].Glass); t < fall.Settled + 0.05; t += 0.005)
            {
                var now = fall.Piece(p, t)!.Value.Position;
                Assert.True(Vector3.Distance(previous, now) < 0.03f, $"piece {p} jumped at {t:0.000} s");
                previous = now;
            }

            Assert.Equal(fall.Pieces[p].Rest, fall.Piece(p, fall.Settled)!.Value);
        }
    }

    [Fact]
    public void The_same_seed_gives_the_same_pieces_and_another_seed_others()
    {
        Assert.Equal(Fall(7).Pieces, Fall(7).Pieces);
        Assert.NotEqual(Fall(7).Pieces, Fall(8).Pieces);
    }

    [Fact]
    public void Reduced_motion_shows_the_very_end_of_the_fall()
    {
        // Shown at once at Settled, or watched all the way: the same picture, and it stays.
        var (shown, watched) = (Fall(), Fall());
        foreach (var t in Times(watched))
        {
            watched.Tray(t);
        }

        foreach (var later in new[] { 0, 0.5, 60 })
        {
            Assert.Equal(shown.Tray(shown.Settled), watched.Tray(watched.Settled + later));
            Assert.All(Enumerable.Range(0, shown.Pieces.Count), p => Assert.Equal(shown.Piece(p, shown.Settled), watched.Piece(p, watched.Settled + later)));
            Assert.All(Enumerable.Range(0, shown.GlassCount), g => Assert.Equal(1f, watched.Spread(g, watched.Settled + later)));
        }
    }

    [Fact]
    public void Each_glass_breaks_into_a_foot_a_bowl_and_many_smaller_pieces()
    {
        var fall = Fall();
        for (var g = 0; g < fall.GlassCount; g++)
        {
            var kinds = fall.Pieces.Where(p => p.Glass == g).CountBy(p => p.Kind).ToDictionary();
            Assert.Equal(1, kinds[GlassPieceKind.Foot]);
            Assert.Equal(1, kinds[GlassPieceKind.Bowl]);
            Assert.True(kinds[GlassPieceKind.Shard] < kinds[GlassPieceKind.Splinter] && kinds[GlassPieceKind.Splinter] < kinds[GlassPieceKind.Chip]);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(31)]
    public void Pieces_do_not_heap_up(int seed)
    {
        var fall = Fall(seed);
        foreach (var glass in fall.Pieces.Where(p => p.Kind != GlassPieceKind.Drop).GroupBy(p => p.Glass))
        {
            var at = glass.Select(p => p.Rest.Position).ToArray();
            var nearest = at.Select((a, i) => at.Where((_, j) => j != i).Min(b => Vector3.Distance(a, b))).ToArray();
            Assert.True(nearest.Average() > 0.03f, $"on average {nearest.Average():0.000} m apart");
        }
    }

    [Fact]
    public void No_piece_comes_to_rest_where_the_floor_must_stay_clear()
    {
        var earring = new Vector3(-8.62f, Floor, -10.05f);
        var fall = Fall(7, (earring, 0.16f));

        Assert.All(fall.Pieces, p => Assert.True(Vector3.Distance(p.Rest.Position, earring) >= 0.16f - 1e-4f));
        Assert.Contains(Fall().Pieces, p => Vector3.Distance(p.Rest.Position, earring) < 0.16f);
    }

    [Theory]
    [InlineData(7)]
    [InlineData(11)]
    [InlineData(23)]
    public void No_piece_comes_to_rest_in_the_tray(int seed)
    {
        var fall = Fall(seed);
        var tray = fall.Tray(fall.Settled).Position;

        Assert.All(fall.Pieces, p => Assert.True(Vector3.Distance(p.Rest.Position, tray) >= TrayRadius));
    }
}
