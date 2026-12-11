using System;
using System.Collections.Generic;

namespace Concessionaire.Core.Prologue;

/// <summary>The three guest bodies the party's background guests are built on.</summary>
public enum GuestBody
{
    TallMan,
    StoutMan,
    Woman,
}

/// <summary>
/// How one background guest is dressed: which body and face, what they wear and in what colours. Colours are display
/// (sRGB) hex, as the art direction writes them.
/// </summary>
/// <param name="Body">The guest body.</param>
/// <param name="Face">Which of the body's faces (0 to <see cref="GuestWardrobe.Faces"/> - 1).</param>
/// <param name="Tarboush">A man wears a tarboush (his hair cut short beneath it).</param>
/// <param name="Moustache">A man wears a full moustache.</param>
/// <param name="Cloth">The dinner jacket's or the gown's colour.</param>
/// <param name="Hair">A tint over the hair (white leaves it as built).</param>
/// <param name="Gloves">A woman's evening gloves, or null for bare hands.</param>
/// <param name="Pearls">A woman wears pearls.</param>
/// <param name="Cape">A woman's capelet, or null for none.</param>
/// <param name="SkinTone">A multiplier on the skin, 0.86 to 1.</param>
/// <param name="HandsBehind">Stands with the hands behind the back (or, for a woman, one hand at the waist).</param>
/// <param name="Scale">A standing guest's height, as a scale about 1.</param>
public sealed record GuestLook(
    GuestBody Body,
    int Face,
    bool Tarboush,
    bool Moustache,
    string Cloth,
    string Hair,
    string? Gloves,
    bool Pearls,
    string? Cape,
    float SkinTone,
    bool HandsBehind,
    float Scale);

/// <summary>
/// Dresses the background guests of the New Year's Eve party, the same way every run for the same seed.
/// <list type="bullet">
/// <item>Men are in black tie: black or midnight dinner jackets. Nobody wears velvet, green or crimson (story clues:
/// only Samir wore green velvet), and nobody wears a lounge suit (only Gamal does).</item>
/// <item>No woman wears teal with a cream capelet (Nawal's look), and none wears a single earring (Nawal's lost one is
/// a clue): the guest bodies carry no earrings at all.</item>
/// </list>
/// </summary>
public static class GuestWardrobe
{
    public const int Faces = 3;

    /// <summary>Dinner jackets: black, midnight blue, a blue-black.</summary>
    public static IReadOnlyList<string> Jackets { get; } = ["141215", "161B2A", "1B1A22"];

    /// <summary>Evening gowns: black, midnight, ivory, old gold, plum, slate, dove grey, burgundy-brown.</summary>
    public static IReadOnlyList<string> Gowns { get; } = ["151215", "1B2238", "D9CFBA", "9A7A3E", "4B2440", "4D5560", "9A948C", "4A2A24"];

    /// <summary>Capelets and stoles: black, midnight, a soft grey fur tone.</summary>
    public static IReadOnlyList<string> Capes { get; } = ["151215", "1B2238", "6A625C"];

    /// <summary>Gloves: black, ivory, white.</summary>
    public static IReadOnlyList<string> GloveColours { get; } = ["141112", "E4DAC6", "F2EFE8"];

    /// <summary>Hair tints over the built hair: as built, black, dark brown, chestnut.</summary>
    public static IReadOnlyList<string> HairTints { get; } = ["FFFFFF", "3A2E28", "5A4232", "7A5236"];

    /// <summary>The look for one guest: the same <paramref name="seed"/> gives the same guest.</summary>
    public static GuestLook For(int seed, bool seated)
    {
        var random = new Random(seed);
        var roll = random.NextDouble();
        var body = roll < 0.45 ? GuestBody.Woman : roll < 0.75 ? GuestBody.TallMan : GuestBody.StoutMan;
        var face = random.Next(Faces);
        var tone = 0.86f + (0.14f * (float)random.NextDouble());
        var scale = seated ? 1f : 0.97f + (0.06f * (float)random.NextDouble());
        var behind = !seated && random.NextDouble() < 0.35;
        if (body == GuestBody.Woman)
        {
            var gown = Gowns[random.Next(Gowns.Count)];
            var cape = random.NextDouble() < 0.35 ? Capes[random.Next(Capes.Count)] : null;
            var pearls = cape is null && random.NextDouble() < 0.5;
            var gloves = random.NextDouble() < 0.5 ? GloveColours[random.Next(GloveColours.Count)] : null;

            // The built hair is silver: most guests wear it tinted dark.
            var hair = random.NextDouble() < 0.15 ? HairTints[0] : HairTints[1 + random.Next(HairTints.Count - 1)];
            return new GuestLook(body, face, false, false, gown, hair, gloves, pearls, cape, tone, behind, scale);
        }

        var tarboush = random.NextDouble() < 0.45;
        var moustache = random.NextDouble() < 0.5;
        var jacket = Jackets[random.Next(Jackets.Count)];
        var tint = random.NextDouble() < 0.6 ? HairTints[0] : HairTints[1 + random.Next(2)];
        return new GuestLook(body, face, tarboush, moustache, jacket, tint, null, false, null, tone, behind, scale);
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
}
