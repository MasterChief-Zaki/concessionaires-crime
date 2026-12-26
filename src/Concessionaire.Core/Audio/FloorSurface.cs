using System;

namespace Concessionaire.Core.Audio;

/// <summary>What a foot lands on, as far as its sound goes.</summary>
public enum FloorSurface
{
    Stone,
    Parquet,
    Carpet,

    /// <summary>Paving in the rain: the street, the flags, the porch steps.</summary>
    WetStone,

    Gravel,

    /// <summary>Lawn and beds, soaked.</summary>
    WetGrass,
}

/// <summary>Names the surfaces of the house by its shared materials.</summary>
public static class FloorSurfaces
{
    private static readonly string[] Carpets = ["Runner", "Rug", "Carpet", "Kilim"];
    private static readonly string[] Boards = ["Parquet", "Boards", "Plank", "Wood"];
    private static readonly string[] Stones = ["Mosaic", "Marble", "Stone", "Terrazzo", "Tile", "Zinc", "Flag"];

    /// <summary>The surface of a material by its name (<c>M_Parquet</c>), or null if it is nothing one walks on.</summary>
    public static FloorSurface? FromMaterial(string? material)
    {
        if (string.IsNullOrEmpty(material))
        {
            return null;
        }

        return Names(material, Carpets) ? FloorSurface.Carpet
            : Names(material, Boards) ? FloorSurface.Parquet
            : Names(material, Stones) ? FloorSurface.Stone
            : null;
    }

    /// <summary>
    /// The surface of a material out in the rain, or null if it is nothing one walks on. The street's paving is painted
    /// by shaders with no name. The garden's ground is one material: what grows or lies there is
    /// <see cref="GardenAt"/>'s to say.
    /// </summary>
    public static FloorSurface? FromOutdoorMaterial(string? material) =>
        string.IsNullOrEmpty(material) || Names(material, ["Flags", "Setts", "Stone", "Kerb", "Tile"]) ? FloorSurface.WetStone
        : Names(material, ["Garden"]) ? FloorSurface.Gravel
        : null;

    /// <summary>The garden's ground by how much of it is gravel there, 0 to 1, as its mesh is painted.</summary>
    public static FloorSurface GardenAt(float gravel) => gravel >= 0.5f ? FloorSurface.Gravel : FloorSurface.WetGrass;

    private static bool Names(string material, string[] words)
    {
        foreach (var word in words)
        {
            if (material.Contains(word, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
