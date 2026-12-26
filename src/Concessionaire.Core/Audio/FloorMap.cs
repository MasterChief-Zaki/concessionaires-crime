using System;
using System.Collections.Generic;

namespace Concessionaire.Core.Audio;

/// <summary>
/// The walkable tops of a level, by surface: triangles seen from above, kept in a grid so a footfall finds the one
/// under it at once. The house's collision is one mesh a room and does not know marble from carpet; its floors do.
/// Lengths are in metres, with Y up.
/// </summary>
public sealed class FloorMap
{
    /// <summary>A floor is under a foot from this far above it (a carpet the collision ignores) to this far below.</summary>
    public const float ReachUp = 0.25f;
    public const float ReachDown = 0.45f;

    private const float CellSize = 1f;

    private readonly Dictionary<(int X, int Z), List<Triangle>> _cells = [];

    /// <summary>How many triangles are in the map.</summary>
    public int Count { get; private set; }

    /// <summary>Adds a triangle; one that is steep, or has no area from above, is left out.</summary>
    public void Add((float X, float Y, float Z) a, (float X, float Y, float Z) b, (float X, float Y, float Z) c, FloorSurface surface)
    {
        var (ux, uy, uz) = (b.X - a.X, b.Y - a.Y, b.Z - a.Z);
        var (vx, vy, vz) = (c.X - a.X, c.Y - a.Y, c.Z - a.Z);
        var ny = (uz * vx) - (ux * vz);
        var nx = (uy * vz) - (uz * vy);
        var nz = (ux * vy) - (uy * vx);
        var length = MathF.Sqrt((nx * nx) + (ny * ny) + (nz * nz));

        // Either winding is a floor; a face within 45 degrees of level is one that can be stood on.
        if (!(length > 1e-9f) || MathF.Abs(ny) < length * 0.7f)
        {
            return;
        }

        var triangle = new Triangle(a, b, c, surface);
        Count++;
        for (var x = Cell(Min(a.X, b.X, c.X)); x <= Cell(Max(a.X, b.X, c.X)); x++)
        {
            for (var z = Cell(Min(a.Z, b.Z, c.Z)); z <= Cell(Max(a.Z, b.Z, c.Z)); z++)
            {
                if (!_cells.TryGetValue((x, z), out var cell))
                {
                    _cells[(x, z)] = cell = [];
                }

                cell.Add(triangle);
            }
        }
    }

    /// <summary>The surface under a foot at this point: the highest within reach, or null where the map has none.</summary>
    public FloorSurface? At(float x, float y, float z)
    {
        if (!_cells.TryGetValue((Cell(x), Cell(z)), out var cell))
        {
            return null;
        }

        FloorSurface? found = null;
        var highest = float.NegativeInfinity;
        foreach (var triangle in cell)
        {
            if (triangle.HeightAt(x, z) is { } height && height <= y + ReachUp && height >= y - ReachDown && height > highest)
            {
                highest = height;
                found = triangle.Surface;
            }
        }

        return found;
    }

    private static int Cell(float value) => (int)MathF.Floor(value / CellSize);

    private static float Min(float a, float b, float c) => MathF.Min(a, MathF.Min(b, c));

    private static float Max(float a, float b, float c) => MathF.Max(a, MathF.Max(b, c));

    private readonly record struct Triangle(
        (float X, float Y, float Z) A, (float X, float Y, float Z) B, (float X, float Y, float Z) C, FloorSurface Surface)
    {
        /// <summary>The triangle's height over a point, or null if the point is outside it (a hair's breadth is allowed at the edges).</summary>
        public float? HeightAt(float x, float z)
        {
            var d = ((B.Z - C.Z) * (A.X - C.X)) + ((C.X - B.X) * (A.Z - C.Z));
            if (MathF.Abs(d) < 1e-9f)
            {
                return null;
            }

            var u = (((B.Z - C.Z) * (x - C.X)) + ((C.X - B.X) * (z - C.Z))) / d;
            var v = (((C.Z - A.Z) * (x - C.X)) + ((A.X - C.X) * (z - C.Z))) / d;
            var w = 1f - u - v;
            const float Edge = -1e-4f;
            return u >= Edge && v >= Edge && w >= Edge ? (u * A.Y) + (v * B.Y) + (w * C.Y) : null;
        }
    }
}
