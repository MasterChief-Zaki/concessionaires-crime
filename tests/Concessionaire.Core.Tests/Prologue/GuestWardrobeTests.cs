using System;
using System.Globalization;
using System.Linq;
using Concessionaire.Core.Prologue;
using Xunit;

namespace Concessionaire.Core.Tests.Prologue;

public class GuestWardrobeTests
{
    [Fact]
    public void TheSameSeedDressesTheSameGuest()
    {
        for (var seed = 0; seed < 50; seed++)
        {
            Assert.Equal(GuestWardrobe.For(seed, seated: false), GuestWardrobe.For(seed, seated: false));
        }
    }

    [Fact]
    public void SeedsFromSpeakerIdsAreStable()
    {
        // FNV-1a over the characters: a fixed value, unlike string.GetHashCode.
        Assert.Equal(GuestWardrobe.SeedOf("filler:g1_guest"), GuestWardrobe.SeedOf("filler:g1_guest"));
        Assert.NotEqual(GuestWardrobe.SeedOf("filler:g1_guest"), GuestWardrobe.SeedOf("filler:g2_guest"));
        Assert.Equal(unchecked((int)2166136261), GuestWardrobe.SeedOf(string.Empty));
    }

    [Fact]
    public void AHallOfGuestsMixesBodiesFacesAndHats()
    {
        var looks = Enumerable.Range(0, 24).Select(i => GuestWardrobe.For(i, seated: i % 3 == 0)).ToList();
        Assert.All(Enum.GetValues<GuestBody>(), b => Assert.Contains(looks, l => l.Body == b));
        Assert.Equal(GuestWardrobe.Faces, looks.Select(l => l.Face).Distinct().Count());
        Assert.Contains(looks, l => l.Tarboush);
        Assert.Contains(looks, l => l.Body != GuestBody.Woman && !l.Tarboush);
    }

    [Fact]
    public void LooksStayInsideWhatTheBodiesCarry()
    {
        for (var seed = -200; seed < 200; seed++)
        {
            foreach (var seated in new[] { true, false })
            {
                var look = GuestWardrobe.For(seed, seated);
                Assert.InRange(look.Face, 0, GuestWardrobe.Faces - 1);
                Assert.InRange(look.SkinTone, 0.86f, 1f);
                if (seated)
                {
                    // A seated guest's hips are on the seat: never rescaled, never posed standing.
                    Assert.Equal(1f, look.Scale);
                    Assert.False(look.HandsBehind);
                }

                if (look.Body == GuestBody.Woman)
                {
                    Assert.False(look.Tarboush);
                    Assert.False(look.Moustache);
                    Assert.False(look.Pearls && look.Cape is not null);
                }
                else
                {
                    Assert.Null(look.Gloves);
                    Assert.Null(look.Cape);
                    Assert.False(look.Pearls);
                    Assert.Contains(look.Cloth, GuestWardrobe.Jackets);
                }
            }
        }
    }

    [Fact]
    public void NoGuestWearsAClueColour()
    {
        // Only Samir wore green velvet; his jacket is crimson velvet; Nawal's gown is peacock teal.
        var all = GuestWardrobe.Jackets.Concat(GuestWardrobe.Gowns).Concat(GuestWardrobe.Capes);
        Assert.All(all, hex =>
        {
            var (r, g, b) = Rgb(hex);
            Assert.False(g > r && g > b, $"{hex} reads as green");
            Assert.False(g - r > 30 && b - r > 30 && Math.Abs(g - b) < 40, $"{hex} reads as teal");
            Assert.False(r > 110 && r > 2 * g && r > 2 * b, $"{hex} reads as crimson");
        });
    }

    private static (int R, int G, int B) Rgb(string hex) =>
        (int.Parse(hex[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
         int.Parse(hex[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
         int.Parse(hex[4..], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
}
