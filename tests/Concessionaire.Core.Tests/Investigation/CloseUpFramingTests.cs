using System;
using System.Collections.Generic;
using System.Numerics;
using Concessionaire.Core.Investigation;
using Xunit;

namespace Concessionaire.Core.Tests.Investigation;

public class CloseUpFramingTests
{
    private const float Fov = 50f;
    private const float Aspect = 16f / 9f;
    private const float Margin = 0.1f;
    private const float Fill = 0.65f;

    private static readonly ScreenRect Screen = new(-1f, 1f, -1f, 1f);
    private static readonly Vector3 Eye = new(0f, 1.58f, 1.1f);

    /// <summary>The corners of a box from <paramref name="min"/> to <paramref name="max"/>.</summary>
    private static List<Vector3> Box(Vector3 min, Vector3 max)
    {
        var corners = new List<Vector3>();
        foreach (var x in new[] { min.X, max.X })
        {
            foreach (var y in new[] { min.Y, max.Y })
            {
                foreach (var z in new[] { min.Z, max.Z })
                {
                    corners.Add(new Vector3(x, y, z));
                }
            }
        }

        return corners;
    }

    public static TheoryData<float, float, float> Props => new()
    {
        // A flat ledger, a tall gramophone with its horn, a wide suitcase, a tiny letter.
        { 0.30f, 0.08f, 0.22f },
        { 0.40f, 0.60f, 0.55f },
        { 0.70f, 0.30f, 0.25f },
        { 0.05f, 0.01f, 0.04f },
    };

    [Theory]
    [MemberData(nameof(Props))]
    public void Every_corner_lands_inside_the_margin_and_the_prop_fills_its_share(float sx, float sy, float sz)
    {
        var corners = Box(new Vector3(-sx / 2, 0.8f, -sz / 2), new Vector3(sx / 2, 0.8f + sy, sz / 2));
        var centre = new Vector3(0f, 0.8f + (sy / 2), 0f);
        var forward = CloseUpFraming.ViewDirection(Eye, centre);

        var shot = CloseUpFraming.Fit(corners, forward, Fov, Aspect, Screen, Margin, Fill);

        var inner = Screen.Shrunk(Margin);
        var box = CloseUpFraming.Bounds(corners, shot, Fov, Aspect);
        Assert.NotNull(box);
        Assert.True(box.Value.MinX >= inner.MinX - 1e-3f && box.Value.MaxX <= inner.MaxX + 1e-3f, $"x {box.Value.MinX}..{box.Value.MaxX}");
        Assert.True(box.Value.MinY >= inner.MinY - 1e-3f && box.Value.MaxY <= inner.MaxY + 1e-3f, $"y {box.Value.MinY}..{box.Value.MaxY}");
        var share = MathF.Max(box.Value.Width / Screen.Width, box.Value.Height / Screen.Height);
        if (Vector3.Distance(shot.Position, centre) > CloseUpFraming.MinDistance + 0.01f)
        {
            Assert.InRange(share, Fill - 0.02f, Fill + 0.02f);
        }

        Assert.Equal(0f, box.Value.CentreX, 2);
        Assert.Equal(0f, box.Value.CentreY, 2);
    }

    [Fact]
    public void A_small_thing_picked_up_to_examine_may_be_framed_closer_than_a_prop()
    {
        // An earring: about two centimetres.
        var corners = Box(new Vector3(-0.01f, 0f, -0.01f), new Vector3(0.01f, 0.02f, 0.01f));
        var centre = new Vector3(0f, 0.01f, 0f);
        var forward = CloseUpFraming.ViewDirection(Eye, centre);

        var prop = CloseUpFraming.Fit(corners, forward, Fov, Aspect, Screen, Margin, Fill);
        var picked = CloseUpFraming.Fit(corners, forward, Fov, Aspect, Screen, Margin, Fill, minDistance: 0.05f);

        Assert.Equal(CloseUpFraming.MinDistance, Vector3.Distance(prop.Position, centre), 3);
        Assert.InRange(Vector3.Distance(picked.Position, centre), 0.05f, CloseUpFraming.MinDistance - 0.1f);
        Assert.Throws<ArgumentOutOfRangeException>(() => CloseUpFraming.Fit(corners, forward, Fov, Aspect, Screen, Margin, Fill, minDistance: 0f));
    }

    [Fact]
    public void A_strip_off_to_one_side_is_respected()
    {
        var corners = Box(new Vector3(-0.2f, 0.8f, -0.2f), new Vector3(0.2f, 1.2f, 0.2f));
        var strip = new ScreenRect(-1f, -0.5f, -1f, 1f);
        var forward = CloseUpFraming.ViewDirection(Eye, new Vector3(0, 1f, 0));

        var shot = CloseUpFraming.Fit(corners, forward, Fov, Aspect, strip, Margin, Fill);

        var box = CloseUpFraming.Bounds(corners, shot, Fov, Aspect)!.Value;
        Assert.True(box.MinX >= strip.Shrunk(Margin).MinX - 1e-3f && box.MaxX <= strip.Shrunk(Margin).MaxX + 1e-3f);
        Assert.Equal(strip.CentreX, box.CentreX, 2);
    }

    [Theory]
    [InlineData(1.58f, 25f)]
    [InlineData(5f, 35f)]
    [InlineData(0.9f, 25f)]
    public void The_view_is_a_three_quarter_view_from_above(float eyeHeight, float expectedDown)
    {
        var forward = CloseUpFraming.ViewDirection(new Vector3(0f, eyeHeight, 1.1f), new Vector3(0f, 0.9f, 0f));

        var down = -MathF.Asin(forward.Y) * 180f / MathF.PI;
        Assert.InRange(down, CloseUpFraming.PitchDownMin - 0.01f, CloseUpFraming.PitchDownMax + 0.01f);
        if (eyeHeight is 5f or 0.9f)
        {
            Assert.Equal(expectedDown, down, 2);
        }
    }

    [Fact]
    public void A_set_pitch_is_used_and_the_heading_kept()
    {
        var eye = new Vector3(2f, 1.58f, 0.5f);
        var target = new Vector3(0f, 0.9f, 0f);

        var forward = CloseUpFraming.ViewDirection(eye, target, 30f);

        Assert.Equal(30f, -MathF.Asin(forward.Y) * 180f / MathF.PI, 2);
        var heading = Vector3.Normalize(new Vector3(target.X - eye.X, 0, target.Z - eye.Z));
        Assert.True(Vector3.Dot(heading, Vector3.Normalize(forward with { Y = 0 })) > 0.9999f);
    }

    [Fact]
    public void Straight_down_still_gives_a_view()
    {
        var forward = CloseUpFraming.ViewDirection(new Vector3(0f, 3f, 0f), new Vector3(0f, 0.9f, 0f));
        var corners = Box(new Vector3(-0.1f, 0.8f, -0.1f), new Vector3(0.1f, 1f, 0.1f));

        var shot = CloseUpFraming.Fit(corners, forward, Fov, Aspect, Screen, Margin, Fill);

        Assert.False(float.IsNaN(shot.Position.X) || float.IsNaN(forward.X));
        Assert.NotNull(CloseUpFraming.Bounds(corners, shot, Fov, Aspect));
    }

    [Fact]
    public void Project_and_bounds_agree_on_a_point_ahead_and_refuse_one_behind()
    {
        var shot = new CloseUpShot(Vector3.Zero, -Vector3.UnitZ);

        Assert.Equal(Vector2.Zero, CloseUpFraming.Project(shot, new Vector3(0, 0, -2f), Fov, Aspect));
        Assert.Null(CloseUpFraming.Project(shot, new Vector3(0, 0, 2f), Fov, Aspect));
        Assert.Null(CloseUpFraming.Bounds([new Vector3(0, 0, -2f), new Vector3(0, 0, 2f)], shot, Fov, Aspect));
    }

    [Fact]
    public void Bad_arguments_are_refused()
    {
        var corners = Box(-Vector3.One, Vector3.One);
        Assert.Throws<ArgumentException>(() => CloseUpFraming.Fit([], -Vector3.UnitZ, Fov, Aspect, Screen, Margin, Fill));
        Assert.Throws<ArgumentOutOfRangeException>(() => CloseUpFraming.Fit(corners, -Vector3.UnitZ, 180f, Aspect, Screen, Margin, Fill));
        Assert.Throws<ArgumentOutOfRangeException>(() => CloseUpFraming.Fit(corners, -Vector3.UnitZ, Fov, Aspect, Screen, 0.3f, 0.65f));
        Assert.Throws<ArgumentOutOfRangeException>(() => CloseUpFraming.Fit(corners, -Vector3.UnitZ, Fov, Aspect, new ScreenRect(0, 0, -1, 1), Margin, Fill));
    }
}
