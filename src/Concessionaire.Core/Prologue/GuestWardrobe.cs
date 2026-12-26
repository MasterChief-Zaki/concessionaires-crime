using System;
using System.Collections.Generic;
using System.Linq;

namespace Concessionaire.Core.Prologue;

/// <summary>The three guest bodies the party's background guests are built on.</summary>
public enum GuestBody
{
    TallMan,
    StoutMan,
    Woman,
}

/// <summary>What a guest wears on the head over (or instead of) the hair.</summary>
public enum GuestHeadwear
{
    None,

    /// <summary>A man's felt tarboush, his hair cut short beneath it.</summary>
    Tarboush,

    /// <summary>A woman's wound silk turban, her hair gathered beneath it.</summary>
    Turban,

    /// <summary>A woman's small evening hat pinned on her hair: a pillbox or a brimmed tilt hat, by her cut.</summary>
    Hat,
}

/// <summary>What a woman wears over her gown's shoulders (every woman wears one).</summary>
public enum GuestWrap
{
    None,

    /// <summary>A short capelet over the shoulders.</summary>
    Capelet,

    /// <summary>A short open jacket with sleeves to the elbow.</summary>
    Bolero,

    /// <summary>A soft stole over the shoulders and round the arms.</summary>
    Stole,
}

/// <summary>
/// How one background guest looks: body and build, face, skin, hair, what they wear and carry. Colours are display
/// (sRGB) hex, as the art direction writes them.
/// </summary>
/// <param name="Body">The guest body.</param>
/// <param name="Face">The face mostly worn (0 to <see cref="GuestWardrobe.Faces"/> - 1).</param>
/// <param name="SecondFace">Another face blended in (never <paramref name="Face"/>).</param>
/// <param name="Blend">How much of <paramref name="SecondFace"/>, 0.15 to 0.45.</param>
/// <param name="Skin">Whose painted skin the face wears (a character ID).</param>
/// <param name="Tone">The skin tone, 0 to <see cref="GuestWardrobe.Tones"/> - 1: light olive, wheat, medium tan, warm
/// brown, deeper brown.</param>
/// <param name="Hair">The cut (one of the body's <see cref="GuestWardrobe.CutsFor"/>).</param>
/// <param name="HairShade">The strand atlas: black, dark or silver.</param>
/// <param name="HairTint">A colour over silver hair, or null to leave it as it is.</param>
/// <param name="Headwear">A tarboush, turban, hat or nothing.</param>
/// <param name="HeadwearColour">The turban's or hat's colour (the tarboush keeps its own).</param>
/// <param name="Moustache">full, clipped, pencil, or null.</param>
/// <param name="Spectacles">The frames' colour, or null for none.</param>
/// <param name="Cloth">The dinner jacket's or the gown's colour.</param>
/// <param name="DoubleBreasted">A man's dinner jacket is double-breasted (four buttons, closed square across the
/// front) rather than single-breasted.</param>
/// <param name="Wrap">What a woman wears over her shoulders (a man: none).</param>
/// <param name="Cape">The colour of a woman's wrap, or null for none.</param>
/// <param name="Gloves">A woman's evening gloves, or null for bare hands.</param>
/// <param name="Pearls">A woman wears pearls.</param>
/// <param name="Bag">The colour of a woman's evening bag, carried at her side, or null.</param>
/// <param name="HandsBehind">Stands in the second pose: a man's hands behind his back; a woman's one hand at her waist,
/// the other at her side (with the bag, if she has one).</param>
/// <param name="Height">A standing guest's height, as a scale about 1.</param>
/// <param name="Width">Build across the shoulders and hips, as a scale about 1.</param>
/// <param name="Features">The weight of each of <see cref="GuestWardrobe.Features"/>, 0 to 1, in that order.</param>
public sealed record GuestLook(
    GuestBody Body,
    int Face,
    int SecondFace,
    float Blend,
    string Skin,
    int Tone,
    string Hair,
    string HairShade,
    string? HairTint,
    GuestHeadwear Headwear,
    string? HeadwearColour,
    string? Moustache,
    string? Spectacles,
    string Cloth,
    bool DoubleBreasted,
    GuestWrap Wrap,
    string? Cape,
    string? Gloves,
    bool Pearls,
    string? Bag,
    bool HandsBehind,
    float Height,
    float Width,
    IReadOnlyList<float> Features);

/// <summary>
/// Dresses the background guests of the New Year's Eve party, the same way every run. Guests are dealt in order from
/// shuffled decks rather than drawn independently, so neighbours differ and no two guests share body, cut, hair colour
/// and clothes.
/// <list type="bullet">
/// <item>Everyone is dressed for a family audience: men in full black tie, single- or double-breasted; women in long
/// gowns with sleeves past the elbow and a high boat neck (the built bodies carry only these).</item>
/// <item>Nobody wears velvet, green or crimson (story clues: only Samir wore green velvet), and nobody wears a lounge
/// suit (only Gamal does).</item>
/// <item>No woman wears teal with a cream capelet (Nawal's look), and none wears a single earring (Nawal's lost one is
/// a clue): the guest bodies carry no earrings at all.</item>
/// </list>
/// </summary>
public static class GuestWardrobe
{
    /// <summary>Faces per body (shape keys Face0 to Face4).</summary>
    public const int Faces = 5;

    /// <summary>Skin tones per skin (materials <c>..._skin_t0</c> to <c>_t4</c>): light olive, wheat, medium tan, warm
    /// brown, deeper brown.</summary>
    public const int Tones = 5;

    // The tones dealt in turn: neighbours never share one, the first five guests cover all five, and across a hall
    // the light and medium tones outnumber the browns (three, four, four, two and one in every fourteen).
    private static readonly int[] ToneDeal = [1, 3, 0, 2, 4, 1, 0, 2, 1, 3, 0, 2, 1, 2];

    // The men's skins with dark hair painted under the hairline; Fouad's is bare on top and grey at the sides.
    private static readonly string[] DarkSkins = ["yassin", "gamal", "samir"];

    /// <summary>The face's feature shape keys on every guest body, in the order <see cref="GuestLook.Features"/> weighs
    /// them.</summary>
    public static IReadOnlyList<string> Features { get; } =
    [
        "NoseWide", "NoseNarrow", "NoseLong", "NoseBridge", "LipsFull", "LipsThin", "BrowHeavy", "CheekHigh", "JawWide",
        "JawNarrow", "ChinStrong", "ChinSoft", "FaceLong", "FaceRound", "Aged",
    ];

    // Who comes next: five women, four tall men, three stout men in every twelve.
    private static readonly GuestBody[] Pattern =
    [
        GuestBody.Woman, GuestBody.TallMan, GuestBody.Woman, GuestBody.StoutMan, GuestBody.TallMan, GuestBody.Woman,
        GuestBody.StoutMan, GuestBody.Woman, GuestBody.TallMan, GuestBody.Woman, GuestBody.TallMan, GuestBody.StoutMan,
    ];

    /// <summary>Dinner jackets: black, midnight blue, a blue-black, and a white one now and then.</summary>
    public static IReadOnlyList<string> Jackets { get; } = ["141215", "161B2A", "1B1A22", "E6E0D2"];

    /// <summary>Evening gowns: black, midnight, ivory, old gold, plum, slate, dove grey, tobacco brown.</summary>
    public static IReadOnlyList<string> Gowns { get; } = ["151215", "1B2238", "D9CFBA", "9A7A3E", "4B2440", "4D5560", "9A948C", "4A3828"];

    /// <summary>Capelets: black, midnight, a soft grey fur tone, ivory.</summary>
    public static IReadOnlyList<string> Capes { get; } = ["151215", "1B2238", "6A625C", "E4DAC6"];

    /// <summary>Gloves: black, ivory, white.</summary>
    public static IReadOnlyList<string> GloveColours { get; } = ["141112", "E4DAC6", "F2EFE8"];

    /// <summary>Turbans: ivory, black, midnight, old gold, dove grey.</summary>
    public static IReadOnlyList<string> Turbans { get; } = ["E4DAC6", "151215", "1B2238", "9A7A3E", "8E8882"];

    /// <summary>Evening hats: black, midnight, ivory, plum.</summary>
    public static IReadOnlyList<string> Hats { get; } = ["151215", "1B2238", "E4DAC6", "4B2440"];

    /// <summary>Evening bags: black, gilt, ivory.</summary>
    public static IReadOnlyList<string> Bags { get; } = ["141112", "B8964F", "E4DAC6"];

    /// <summary>Spectacle frames: black, gold.</summary>
    public static IReadOnlyList<string> Frames { get; } = ["1A1614", "B08D57"];

    /// <summary>A woman's hair: an atlas and a tint over it (silver left as it is is grey hair).</summary>
    public static IReadOnlyList<(string Shade, string? Tint)> WomensHair { get; } =
    [
        ("silver", "3A2E28"), ("dark", null), ("silver", "7A5236"), ("silver", null), ("silver", "5A4232"), ("silver", "2B2522"),
    ];

    // The men's heads dealt in turn (cut, hair colour, tarboush), shuffled once: a body's guests cycle through every
    // one before any comes round again. Half wear a tarboush, over the first cut kept short.
    private static readonly IReadOnlyList<(string Cut, string Shade, bool Tarboush)> TallHeads = Shuffled(
        [("slick", "black", true), ("slick", "dark", true), ("slick", "silver", true), ("slick", "black", false),
         ("wave", "dark", false), ("crop", "silver", false)], 11);

    private static readonly IReadOnlyList<(string Cut, string Shade, bool Tarboush)> StoutHeads = Shuffled(
        [("slick", "dark", true), ("slick", "black", true), ("slick", "silver", true), ("receding", "dark", false),
         ("fringe", "silver", false), ("receding", "silver", false)], 12);

    private static readonly IReadOnlyList<(string Cut, int Hair)> WomensHeads = Shuffled(
        [.. from cut in new[] { "chignon", "victory", "waves" } from hair in Enumerable.Range(0, 6) select (cut, hair)], 13);

    // The cuts a small hat can be pinned on (victory rolls leave it no room).
    private static readonly string[] HatCuts = ["chignon", "waves"];

    /// <summary>The cuts a body is built with (FillerGuest shows one; the first can go under a hat).</summary>
    public static IReadOnlyList<string> CutsFor(GuestBody body) => body switch
    {
        GuestBody.TallMan => ["slick", "wave", "crop"],
        GuestBody.StoutMan => ["slick", "receding", "fringe"],
        _ => ["chignon", "victory", "waves"],
    };

    /// <summary>Whose painted skins a body's faces can wear.</summary>
    public static IReadOnlyList<string> SkinsFor(GuestBody body) => body switch
    {
        GuestBody.Woman => ["nadia", "nawal"],
        _ => ["yassin", "gamal", "samir", "fouad"],
    };

    /// <summary>The look for the guest dealt <paramref name="ordinal"/>th: the same ordinal gives the same guest.</summary>
    public static GuestLook ForGuest(int ordinal, bool seated)
    {
        ordinal = Math.Abs(ordinal % 100_000);
        var slot = ordinal % Pattern.Length;
        var body = Pattern[slot];
        var j = Index(ordinal, body);
        var random = new Random(unchecked((ordinal * 7919) + 17));
        var face = (j * 2) % Faces;
        var second = (face + 1 + (j % (Faces - 1))) % Faces;
        var blend = 0.15f + (0.3f * (float)random.NextDouble());
        var tone = ToneDeal[ordinal % ToneDeal.Length];
        // Women from 1.54 to 1.68 m (the body is 1.60 m); men a little either side of theirs.
        var height = seated ? 1f : body == GuestBody.Woman
            ? 0.9625f + (0.0875f * (float)random.NextDouble())
            : 0.955f + (0.085f * (float)random.NextDouble());
        var width = body switch
        {
            GuestBody.StoutMan => 1.0f + (0.1f * (float)random.NextDouble()),
            GuestBody.TallMan => 0.94f + (0.1f * (float)random.NextDouble()),
            _ => 0.94f + (0.13f * (float)random.NextDouble()),
        };
        if (seated)
        {
            width = Math.Min(width, 1.05f);
        }

        return body == GuestBody.Woman
            ? Woman(j, seated, random, face, second, blend, tone, height, width)
            : Man(body, j, seated, random, face, second, blend, tone, height, width);
    }

    /// <summary>A seed from a speaker ID that is the same every run (string.GetHashCode is not).</summary>
    public static int SeedOf(string speakerId)
    {
        ArgumentNullException.ThrowIfNull(speakerId);
        unchecked
        {
            var hash = (int)2166136261;
            foreach (var ch in speakerId)
            {
                hash = (hash ^ ch) * 16777619;
            }

            return hash;
        }
    }

    private static GuestLook Man(
        GuestBody body, int j, bool seated, Random random, int face, int second, float blend, int tone, float height, float width)
    {
        var deck = body == GuestBody.TallMan ? TallHeads : StoutHeads;
        var (cut, shade, tarboush) = deck[j % deck.Count];
        var headwear = tarboush ? GuestHeadwear.Tarboush : GuestHeadwear.None;
        var older = cut is "crop" or "receding" or "fringe" || shade == "silver";
        // A bare crown, or silver hair worn open, needs the one skin with no dark hair painted on it.
        var bare = cut == "fringe" || (shade == "silver" && !tarboush);
        var skin = bare ? "fouad" : DarkSkins[(j + (j / DarkSkins.Length)) % DarkSkins.Length];
        var moustache = ((j + (body == GuestBody.StoutMan ? 2 : 0)) % 5) switch
        {
            1 => "full",
            2 => "pencil",
            4 => "clipped",
            _ => null,
        };
        // Two of the skins have a moustache painted on: a real one goes over it.
        moustache ??= skin switch
        {
            "samir" => "pencil",
            "fouad" => "clipped",
            _ => null,
        };
        // The balding stout man keeps his eyes bare: with spectacles he would be Fouad's double.
        var spectacles = cut != "fringe" && random.NextDouble() < (older ? 0.55 : 0.12) ? Frames[j % Frames.Count] : null;
        // One dinner jacket in three is double-breasted.
        var breasted = j % 3 == 1;
        // One man in four or so in a white dinner jacket; the rest in the dark ones.
        var jacket = (j % 4) == 3 ? Jackets[3] : Jackets[((j * 2) + (body == GuestBody.StoutMan ? 1 : 0)) % 3];
        var behind = !seated && j % 3 == 2;
        return new GuestLook(
            body, face, second, blend, skin, tone, cut, shade, null, headwear, null, moustache, spectacles, jacket, breasted,
            GuestWrap.None, null, null, false, null, behind, height, width, FeaturesFor(random, older));
    }

    private static GuestLook Woman(
        int j, bool seated, Random random, int face, int second, float blend, int tone, float height, float width)
    {
        var (cut, hair) = WomensHeads[j % WomensHeads.Count];
        var headwear = (j % 5) switch
        {
            2 => GuestHeadwear.Turban,
            4 => GuestHeadwear.Hat,
            _ => GuestHeadwear.None,
        };
        if (headwear == GuestHeadwear.Turban)
        {
            cut = CutsFor(GuestBody.Woman)[0];
        }
        else if (headwear == GuestHeadwear.Hat && !HatCuts.Contains(cut))
        {
            cut = HatCuts[(j / 5) % HatCuts.Length];
        }

        var colour = headwear switch
        {
            GuestHeadwear.Turban => Turbans[(j / 5) % Turbans.Count],
            GuestHeadwear.Hat => Hats[(j / 5) % Hats.Count],
            _ => null,
        };
        var (shade, tint) = WomensHair[hair];
        var grey = shade == "silver" && tint is null;
        // Grey heads wear the older woman's skin; of the rest, one in three does (lined, under hair kept dark).
        var skin = grey || j % 3 == 2 ? "nawal" : "nadia";
        var gown = Gowns[((j * 3) + 2) % Gowns.Count];
        // Every woman covers her shoulders: a capelet, a bolero or a stole, in turn.
        var wrap = (j % 3) switch
        {
            0 => GuestWrap.Capelet,
            1 => GuestWrap.Bolero,
            _ => GuestWrap.Stole,
        };
        // Three cuts and four colours cycle independently, so every cut gets all four colours.
        var cape = Capes[j % Capes.Count];
        var pearls = wrap != GuestWrap.Capelet && j % 2 == 1;
        var gloves = j % 4 is 1 or 2 ? GloveColours[(j / 2) % GloveColours.Count] : null;
        var behind = !seated && j % 3 == 1;
        var bag = behind ? Bags[(j / 3) % Bags.Count] : null;
        var spectacles = grey && random.NextDouble() < 0.5 ? Frames[j % Frames.Count] : null;
        return new GuestLook(
            GuestBody.Woman, face, second, blend, skin, tone, cut, shade, tint, headwear, colour, null, spectacles, gown, false, wrap, cape,
            gloves, pearls, bag, behind, height, width, FeaturesFor(random, grey));
    }

    /// <summary>
    /// A face's features: each of nose width, lips, jaw and chin leans one way or the other, never the middle; the
    /// nose's length and bridge, the brow, cheekbones, the face's length and roundness vary from none to full; age
    /// shows in the older.
    /// </summary>
    private static float[] FeaturesFor(Random random, bool older)
    {
        float Either() => (random.NextDouble() < 0.5 ? -1f : 1f) * (0.35f + (0.65f * (float)random.NextDouble()));
        float Some() => (float)random.NextDouble();
        var w = new float[Features.Count];
        void Pair(int plus, float v)
        {
            w[plus] = Math.Max(v, 0);
            w[plus + 1] = Math.Max(-v, 0);
        }

        Pair(0, Either());
        w[2] = Some();
        w[3] = Some();
        Pair(4, Either());
        w[6] = Some();
        w[7] = Some();
        Pair(8, Either());
        Pair(10, Either());
        w[12] = Some();
        w[13] = Some();
        w[14] = older ? 0.55f + (0.45f * Some()) : 0.15f * Some();
        return w;
    }

    private static List<T> Shuffled<T>(List<T> items, int seed)
    {
        var random = new Random(seed);
        for (var i = items.Count - 1; i > 0; i--)
        {
            var k = random.Next(i + 1);
            (items[i], items[k]) = (items[k], items[i]);
        }

        return items;
    }

    /// <summary>How many guests of <paramref name="body"/> were dealt before <paramref name="ordinal"/>.</summary>
    private static int Index(int ordinal, GuestBody body)
    {
        var perRound = 0;
        var before = 0;
        for (var i = 0; i < Pattern.Length; i++)
        {
            if (Pattern[i] != body)
            {
                continue;
            }

            perRound++;
            if (i < ordinal % Pattern.Length)
            {
                before++;
            }
        }

        return ((ordinal / Pattern.Length) * perRound) + before;
    }
}
