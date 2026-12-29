using System;
using System.Collections.Generic;
using System.Numerics;

namespace Concessionaire.Core.Investigation;

/// <summary>
/// The places the glasses may hang in, best first, in the game's world (Y up). Whether one is free is asked of the game:
/// this knows no walls. <c>turn</c> counts the visits, so that no two in a row hang at the same side and height.
/// </summary>
public static class GlassesSpot
{
    /// <summary>
    /// Between the eye and the thing, to one side of the line, then to the other, then nearer to him. At a walk
    /// (<paramref name="pace"/>, towards the thing) they hang farther on, where he will be near them. None when he stands so
    /// close to it that nothing fits between.
    /// </summary>
    public static IEnumerable<Vector3> Beside(Vector3 eye, Vector3 thing, float pace, float floor, int turn)
    {
        var flat = new Vector3(thing.X - eye.X, 0, thing.Z - eye.Z);
        var length = flat.Length();
        if (length < 1e-3f)
        {
            yield break;
        }

        var ahead = flat / length;
        var height = Height(floor, turn);
        var rise = height - eye.Y;
        var reach = GlassesTuning.FarthestFromEye;
        var farthest = MathF.Sqrt((reach * reach) - (GlassesTuning.SideMetres * GlassesTuning.SideMetres) - (rise * rise))
            + (MathF.Max(0, pace) * GlassesTuning.LeadSeconds);
        for (var along = MathF.Min(farthest, length - GlassesTuning.ShortOfThing); along > 0; along -= GlassesTuning.StepNearer)
        {
            foreach (var side in Sides(turn))
            {
                var place = new Vector3(eye.X, height, eye.Z) + (ahead * along) + (Right(ahead) * side * GlassesTuning.SideMetres);
                if (Vector3.Distance(place, eye) >= GlassesTuning.NearestToEye)
                {
                    yield return place;
                }
            }
        }
    }

    /// <summary>
    /// Ahead of him, a little to the right, then to the left, then nearer. At a walk they hang farther on, by his pace.
    /// </summary>
    public static IEnumerable<Vector3> Ahead(Vector3 eye, Vector3 forward, float pace, float floor, int turn)
    {
        var flat = new Vector3(forward.X, 0, forward.Z);
        if (flat.Length() < 1e-3f)
        {
            yield break;
        }

        var ahead = Vector3.Normalize(flat);
        var height = Height(floor, turn);
        var start = GlassesTuning.AheadMetres + (MathF.Max(0, pace) * GlassesTuning.LeadSeconds);
        for (var along = start; along >= GlassesTuning.NearestToEye; along -= GlassesTuning.StepNearer)
        {
            foreach (var side in new[] { 1f, -1f })
            {
                yield return new Vector3(eye.X, height, eye.Z) + (ahead * along) + (Right(ahead) * side * GlassesTuning.AheadSideMetres);
            }
        }
    }

    /// <summary>
    /// Beside a person's shoulder, on either side as he sees them, level with it or a little above; never in front of
    /// their face, and never nearer to him than they are.
    /// </summary>
    public static IEnumerable<Vector3> AtShoulder(Vector3 eye, Vector3 face, int turn)
    {
        var flat = new Vector3(face.X - eye.X, 0, face.Z - eye.Z);
        if (flat.Length() < 1e-3f)
        {
            yield break;
        }

        var ahead = Vector3.Normalize(flat);
        var reach = GlassesTuning.ShoulderHalfWidth + GlassesTuning.ShoulderMetres;
        foreach (var drop in new[] { 0.24f, 0.08f })
        {
            foreach (var side in Sides(turn))
            {
                yield return face + (Right(ahead) * side * reach) + (Vector3.UnitY * -drop) + (ahead * 0.05f);
            }
        }
    }

    /// <summary>
    /// The same place as low as they ever hang: whoever bends over a thing sees no more of what is before him than that.
    /// </summary>
    public static Vector3 Low(Vector3 place, float floor) => place with { Y = floor + GlassesTuning.LowestMetres };

    /// <summary>The first of <paramref name="places"/> that is free, or null: then they do not come.</summary>
    public static Vector3? FirstFree(IEnumerable<Vector3> places, Func<Vector3, bool> isFree)
    {
        ArgumentNullException.ThrowIfNull(places);
        ArgumentNullException.ThrowIfNull(isFree);
        foreach (var place in places)
        {
            if (isFree(place))
            {
                return place;
            }
        }

        return null;
    }

    private static float Height(float floor, int turn)
    {
        // The golden ratio's steps: spread over the whole band, and never the same twice running.
        var part = (turn * 0.618034f) % 1f;
        return floor + GlassesTuning.LowestMetres + ((GlassesTuning.HighestMetres - GlassesTuning.LowestMetres) * part);
    }

    private static float[] Sides(int turn) => turn % 2 == 0 ? [1f, -1f] : [-1f, 1f];

    private static Vector3 Right(Vector3 ahead) => new(-ahead.Z, 0, ahead.X);
}
