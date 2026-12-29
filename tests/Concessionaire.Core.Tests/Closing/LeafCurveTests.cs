using System;
using System.Linq;
using Concessionaire.Core.Closing;
using Xunit;

namespace Concessionaire.Core.Tests.Closing;

public class LeafCurveTests
{
    private const double Width = 0.246;

    [Fact]
    public void A_leaf_at_rest_lies_as_the_page_under_it_and_ends_as_the_mirror_of_it()
    {
        var right = Lay(0);
        var left = Lay(1);

        Assert.True(right[^1].X > Width * 0.96);
        for (var i = 0; i < right.Length; i++)
        {
            Assert.Equal(-right[i].X, left[i].X, 9);
            Assert.Equal(right[i].Y, left[i].Y, 9);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.12)]
    [InlineData(-0.12)]
    public void The_paper_keeps_its_length_and_never_goes_through_the_pages(double corner)
    {
        var rest = Lay(0);
        for (var turned = 0.0; turned <= 1.0; turned += 0.02)
        {
            var leaf = Lay(turned, corner);
            var length = leaf.Zip(leaf.Skip(1), (a, b) => Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2))).Sum();
            Assert.Equal(Width, length, 6);
            Assert.All(leaf, p => Assert.True(p.Y >= Under(Math.Abs(p.X)) - 0.0004, $"{p} at {turned}"));
        }

        double Under(double x) => rest.LastOrDefault(p => p.X <= x) is { } point ? point.Y : 0;
    }

    [Fact]
    public void Halfway_over_it_stands_up()
    {
        var leaf = Lay(0.5);

        Assert.True(leaf[^1].Y > Width * 0.8);
        Assert.True(Math.Abs(leaf[^1].X) < Width * 0.4);
    }

    [Fact]
    public void Pressed_flat_it_is_flat() => Assert.All(Lay(0, 0, 1), p => Assert.Equal(0, p.Y, 9));

    private static LeafPoint[] Lay(double turned, double corner = 0, double flat = 0)
    {
        var points = new LeafPoint[65];
        LeafCurve.Lay(points, Width, turned, corner, flat);
        return points;
    }
}
