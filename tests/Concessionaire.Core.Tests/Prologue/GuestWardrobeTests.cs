using System;
using System.Globalization;
using System.Linq;
using Concessionaire.Core.Prologue;
using Xunit;

namespace Concessionaire.Core.Tests.Prologue;

public class GuestWardrobeTests
{
    [Fact]
    public void TheSameOrdinalDressesTheSameGuest()
    {
        for (var i = 0; i < 60; i++)
        {
            var a = GuestWardrobe.ForGuest(i, seated: false);
            var b = GuestWardrobe.ForGuest(i, seated: false);
            Assert.Equal(a.Features, b.Features);
            Assert.Equal(a with { Features = [] }, b with { Features = [] });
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
    public void NoTwoGuestsInAPartyLookAlike()
    {
        // A hall's worth and more: no two share body, face, cut, hair colour, headwear, moustache and clothes.
        var looks = Enumerable.Range(0, 48).Select(i => GuestWardrobe.ForGuest(i, seated: i % 3 == 0)).ToList();
        var keys = looks.Select(l => (l.Body, l.Face, l.Hair, l.HairShade, l.HairTint, l.Headwear, l.Moustache, l.Cloth)).ToList();
        var twins = keys.GroupBy(k => k).Where(g => g.Count() > 1).Select(g => g.Key.ToString());
        Assert.Empty(twins);

        // Within a table's reach (eight guests dealt in a row), not even body, cut and hair colour repeat.
        for (var i = 0; i + 8 <= looks.Count; i++)
        {
            var near = looks.Skip(i).Take(8).Select(l => (l.Body, l.Hair, l.HairShade, l.HairTint, l.Headwear)).ToList();
            Assert.Equal(near.Count, near.Distinct().Count());
        }

        // Neighbours (dealt one after the other, as markers sit side by side) never share body and cut.
        for (var i = 1; i < looks.Count; i++)
        {
            Assert.False(looks[i].Body == looks[i - 1].Body && looks[i].Hair == looks[i - 1].Hair, $"guests {i - 1} and {i}");
        }
    }

    [Fact]
    public void AHallOfGuestsMixesBodiesCutsAndAccessories()
    {
        var looks = Enumerable.Range(0, 27).Select(i => GuestWardrobe.ForGuest(i, seated: i % 3 == 0)).ToList();
        Assert.Equal(3, looks.Select(l => l.Body).Distinct().Count());
        Assert.Equal(GuestWardrobe.Faces, looks.Select(l => l.Face).Distinct().Count());
        foreach (var body in Enum.GetValues<GuestBody>())
        {
            Assert.Equal(GuestWardrobe.CutsFor(body).Count, looks.Where(l => l.Body == body).Select(l => l.Hair).Distinct().Count());
        }

        Assert.Contains(looks, l => l.Headwear == GuestHeadwear.Tarboush);
        Assert.Contains(looks, l => l.Headwear == GuestHeadwear.Turban);
        Assert.Contains(looks, l => l.Headwear == GuestHeadwear.Hat);
        Assert.Contains(looks, l => l.Moustache is not null);
        Assert.Contains(looks, l => l.Spectacles is not null);
        Assert.Contains(looks, l => l.Bag is not null);
        Assert.Contains(looks, l => l.Gloves is not null);
        Assert.Contains(looks, l => l.Wrap == GuestWrap.Capelet);
        Assert.Contains(looks, l => l.Wrap == GuestWrap.Bolero);
        Assert.Contains(looks, l => l.Wrap == GuestWrap.Stole);
        Assert.Contains(looks, l => l.Headwear == GuestHeadwear.Tarboush);
        Assert.Contains(looks, l => l.Cloth == GuestWardrobe.Jackets[3]);
        Assert.Contains(looks, l => l.Pearls);

        // Some grey heads among them.
        Assert.Contains(looks, l => l.HairShade == "silver" && l.HairTint is null);
        Assert.True(looks.Max(l => l.Height) - looks.Min(l => l.Height) > 0.03f);
        Assert.True(looks.Max(l => l.Width) - looks.Min(l => l.Width) > 0.05f);
    }

    [Fact]
    public void NeighboursNeverShareASkinToneAndFacesDiffer()
    {
        var looks = Enumerable.Range(0, 48).Select(i => GuestWardrobe.ForGuest(i, seated: false)).ToList();
        for (var i = 1; i < looks.Count; i++)
        {
            Assert.NotEqual(looks[i - 1].Tone, looks[i].Tone);
        }

        Assert.Equal(GuestWardrobe.Tones, looks.Take(GuestWardrobe.Tones).Select(l => l.Tone).Distinct().Count());
        foreach (var look in looks)
        {
            Assert.All(look.Features, w => Assert.InRange(w, 0f, 1f));
        }

        // No two guests of a body carry the same features.
        Assert.Equal(looks.Count, looks.Select(l => (l.Body, string.Join(",", l.Features.Select(w => w.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture))))).Distinct().Count());
    }

    [Fact]
    public void EveryLookIsOneTheBodyCanWear()
    {
        for (var i = 0; i < 120; i++)
        {
            foreach (var seated in new[] { false, true })
            {
                var look = GuestWardrobe.ForGuest(i, seated);
                Assert.InRange(look.Face, 0, GuestWardrobe.Faces - 1);
                Assert.InRange(look.SecondFace, 0, GuestWardrobe.Faces - 1);
                Assert.NotEqual(look.Face, look.SecondFace);
                Assert.InRange(look.Blend, 0.15f, 0.45f);
                Assert.InRange(look.Tone, 0, GuestWardrobe.Tones - 1);
                Assert.Equal(GuestWardrobe.Features.Count, look.Features.Count);
                Assert.Contains(look.Skin, GuestWardrobe.SkinsFor(look.Body));
                Assert.Contains(look.Hair, GuestWardrobe.CutsFor(look.Body));
                Assert.Contains(look.HairShade, new[] { "black", "dark", "silver" });
                if (seated)
                {
                    Assert.Equal(1f, look.Height);
                    Assert.False(look.HandsBehind);
                    Assert.Null(look.Bag);
                }

                if (look.Headwear is GuestHeadwear.Tarboush or GuestHeadwear.Turban)
                {
                    // Fitted headwear sits over the body's first cut, cut short beneath it.
                    Assert.Equal(GuestWardrobe.CutsFor(look.Body)[0], look.Hair);
                }

                if (look.Body == GuestBody.Woman)
                {
                    Assert.Contains(look.Cloth, GuestWardrobe.Gowns);
                    Assert.Null(look.Moustache);
                    Assert.NotEqual(GuestHeadwear.Tarboush, look.Headwear);
                    // Every woman's shoulders are covered; pearls are not worn under a capelet.
                    Assert.NotEqual(GuestWrap.None, look.Wrap);
                    Assert.NotNull(look.Cape);
                    Assert.False(look.Pearls && look.Wrap == GuestWrap.Capelet);
                    Assert.True(look.Bag is null || look.HandsBehind);
                }
                else
                {
                    Assert.Contains(look.Cloth, GuestWardrobe.Jackets);
                    Assert.Null(look.HairTint);
                    Assert.True(look.Headwear is GuestHeadwear.None or GuestHeadwear.Tarboush);
                    Assert.Null(look.Gloves);
                    Assert.Null(look.Cape);
                    Assert.Equal(GuestWrap.None, look.Wrap);
                    Assert.Null(look.Bag);
                    Assert.False(look.Pearls);
                }
            }
        }
    }

    [Fact]
    public void AHallReadsLightAndMediumMoreThanBrown()
    {
        // Under the villa's amber lamps every skin reads a step darker: most guests are dealt the lighter tones.
        var tones = Enumerable.Range(0, 28).Select(i => GuestWardrobe.ForGuest(i, seated: false).Tone).ToList();
        Assert.True(tones.Count(t => t <= 2) >= 20, "fewer than 20 of 28 guests in the light and medium tones");
        Assert.True(tones.Count(t => t <= 1) >= 12, "fewer than 12 of 28 guests in the two lightest tones");
        Assert.Equal(GuestWardrobe.Tones, tones.Distinct().Count());
    }

    [Fact]
    public void SkinsSuitTheHairWornOverThem()
    {
        for (var i = 0; i < 120; i++)
        {
            var look = GuestWardrobe.ForGuest(i, seated: i % 2 == 0);
            if (look.Body == GuestBody.Woman)
            {
                // Nawal's skin is painted silver under the hairline; Nadia's dark.
                if (look.HairShade == "silver" && look.HairTint is null)
                {
                    Assert.Equal("nawal", look.Skin);
                }

                continue;
            }

            // Fouad's skin is bare on top with grey sides; the other three have dark hair painted on.
            var bare = look.Hair == "fringe" || (look.HairShade == "silver" && look.Headwear == GuestHeadwear.None);
            Assert.Equal(bare, look.Skin == "fouad");
            // Fouad's and Samir's skins have a moustache painted on: a real one is worn over it.
            if (look.Skin is "fouad" or "samir")
            {
                Assert.NotNull(look.Moustache);
            }
        }
    }

    [Fact]
    public void EachWrapAppearsInEveryColour()
    {
        var guests = Enumerable.Range(0, 48).Select(i => GuestWardrobe.ForGuest(i, seated: false)).ToList();
        foreach (var wrap in new[] { GuestWrap.Capelet, GuestWrap.Bolero, GuestWrap.Stole })
        {
            var colours = guests.Where(look => look.Wrap == wrap).Select(look => look.Cape).ToList();
            Assert.All(GuestWardrobe.Capes, colour => Assert.Contains(colour, colours));
        }
    }

    [Fact]
    public void HatsSitOnlyOnCutsThatHaveRoomForThem()
    {
        var hats = 0;
        for (var i = 0; i < 120; i++)
        {
            var look = GuestWardrobe.ForGuest(i, seated: false);
            if (look.Headwear == GuestHeadwear.Hat)
            {
                hats++;
                Assert.Contains(look.Hair, new[] { "chignon", "waves" });
            }
        }

        Assert.True(hats > 0);
    }

    [Fact]
    public void DinnerJacketsComeSingleAndDoubleBreasted()
    {
        var men = Enumerable.Range(0, 27).Select(i => GuestWardrobe.ForGuest(i, seated: false)).Where(l => l.Body != GuestBody.Woman).ToList();
        Assert.Contains(men, l => l.DoubleBreasted);
        Assert.Contains(men, l => !l.DoubleBreasted);
        Assert.Contains(men, l => l.DoubleBreasted && l.Body == GuestBody.TallMan);
        Assert.Contains(men, l => l.DoubleBreasted && l.Body == GuestBody.StoutMan);
        Assert.DoesNotContain(
            Enumerable.Range(0, 120).Select(i => GuestWardrobe.ForGuest(i, seated: false)), l => l.Body == GuestBody.Woman && l.DoubleBreasted);
    }

    [Fact]
    public void NoGuestWearsAClueColour()
    {
        // Green is Samir's and teal is Nawal's; a red, even a dark one, reads crimson under the hall's amber lamps.
        var all = GuestWardrobe.Jackets.Concat(GuestWardrobe.Gowns).Concat(GuestWardrobe.Capes).Concat(GuestWardrobe.Turbans)
            .Concat(GuestWardrobe.Hats).Concat(GuestWardrobe.Bags);
        foreach (var hex in all)
        {
            var r = int.Parse(hex[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            var g = int.Parse(hex[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            var b = int.Parse(hex[4..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            Assert.False(g > r + 20 && g > b + 20, $"{hex} reads green");
            Assert.False(r > 120 && r > (g * 2) && r > (b * 2), $"{hex} reads crimson");
            Assert.False(r > 60 && (r * 5) > (g * 8) && (r * 5) > (b * 8), $"{hex} reads red under the hall's lamps");
            Assert.False(g - r > 30 && b - r > 30, $"{hex} reads teal");
        }
    }
}
