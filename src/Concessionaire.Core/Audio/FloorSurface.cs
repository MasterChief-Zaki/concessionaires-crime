using System;

namespace Concessionaire.Core.Audio;

/// <summary>What a foot lands on, as far as its sound goes.</summary>
public enum FloorSurface
{
    Stone,
    Parquet,
    Carpet,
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
