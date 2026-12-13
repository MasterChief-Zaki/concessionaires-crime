using System;
using System.Collections.Generic;
using System.Numerics;

namespace Concessionaire.Core.Investigation;

/// <summary>Where the close-up camera stands and which way it looks: along <see cref="Forward"/>, with no roll.</summary>
public readonly record struct CloseUpShot(Vector3 Position, Vector3 Forward);

/// <summary>A rectangle of the screen, in normalised device coordinates: x from -1 (left) to 1, y from -1 (bottom) to 1.</summary>
public readonly record struct ScreenRect(float MinX, float MaxX, float MinY, float MaxY)
{
    public float Width => MaxX - MinX;

    public float Height => MaxY - MinY;

    public float CentreX => (MinX + MaxX) * 0.5f;

    public float CentreY => (MinY + MaxY) * 0.5f;

    /// <summary>The rectangle with <paramref name="fraction"/> of its width (height) taken off each side.</summary>
    public ScreenRect Shrunk(float fraction) =>
        new(MinX + (Width * fraction), MaxX - (Width * fraction), MinY + (Height * fraction), MaxY - (Height * fraction));
}

/// <summary>
/// The examine close-up's framing, in a Y-up, right-handed world (Godot's), with a vertical field of view (Godot's
/// <c>Camera3D</c> keeps the height by default). The camera looks at the prop from the investigator's side, a little
/// from above (a three-quarter view, <see cref="PitchDownMin"/> to <see cref="PitchDownMax"/> degrees down), and stands
/// where every corner of the prop's bounds lands inside a strip of the screen (the part the puzzle cards leave clear),
/// a margin in from its edges, the prop filling a set share of the strip's tighter dimension.
/// </summary>
public static class CloseUpFraming
{
    /// <summary>How far down the close-up looks, in degrees: a three-quarter view, never top-down or level.</summary>
    public const float PitchDownMin = 25f;
    public const float PitchDownMax = 35f;

    /// <summary>The nearest the camera comes to the prop's centre, in metres.</summary>
    public const float MinDistance = 0.3f;

    private const int Iterations = 40;

    /// <summary>
    /// The direction to look from <paramref name="eye"/> at <paramref name="target"/>: the same heading, its pitch
    /// brought between the three-quarter limits (or set to <paramref name="pitchDown"/> degrees down when given).
    /// Straight down looks north.
    /// </summary>
    public static Vector3 ViewDirection(Vector3 eye, Vector3 target, float? pitchDown = null)
    {
        var toward = target - eye;
        var flat = new Vector3(toward.X, 0f, toward.Z);
        var flatLength = flat.Length();
        if (flatLength < 1e-4f)
        {
            flat = -Vector3.UnitZ;
            flatLength = 1f;
            toward = new Vector3(0f, -1f, 0f);
        }

        var down = pitchDown ?? -MathF.Atan2(toward.Y, flatLength) * 180f / MathF.PI;
        var pitch = -Math.Clamp(down, PitchDownMin, PitchDownMax) * MathF.PI / 180f;
        var heading = flat / flatLength;
        return Vector3.Normalize((heading * MathF.Cos(pitch)) + (Vector3.UnitY * MathF.Sin(pitch)));
    }

    /// <summary>
    /// The camera looking along <paramref name="forward"/> that puts every one of <paramref name="points"/> (the
    /// corners of the prop's bounds) inside <paramref name="strip"/> shrunk by <paramref name="margin"/> of its size on
    /// each side, centred in it, the points' extent filling <paramref name="fill"/> of the strip's width or height,
    /// whichever binds. <paramref name="verticalFov"/> is in degrees; <paramref name="aspect"/> is width over height.
    /// The camera keeps at least <paramref name="minDistance"/> (by default <see cref="MinDistance"/>) from the points'
    /// middle; a small thing picked up to examine may be framed closer.
    /// </summary>
    public static CloseUpShot Fit(
        IReadOnlyList<Vector3> points, Vector3 forward, float verticalFov, float aspect, ScreenRect strip, float margin, float fill,
        float minDistance = MinDistance)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count == 0)
        {
            throw new ArgumentException("There is nothing to frame.", nameof(points));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(aspect);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fill);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(minDistance);
        if (verticalFov is <= 0f or >= 180f)
        {
            throw new ArgumentOutOfRangeException(nameof(verticalFov), verticalFov, "The field of view must be between 0 and 180 degrees.");
        }

        if (strip.Width <= 0f || strip.Height <= 0f || fill > 1f - (2f * margin))
        {
            throw new ArgumentOutOfRangeException(nameof(strip), strip, "The strip is empty, or the fill does not fit inside its margins.");
        }

        forward = Vector3.Normalize(forward);
        var (right, up) = Axes(forward);
        var tanV = MathF.Tan(verticalFov * MathF.PI / 360f);
        var tanH = tanV * aspect;

        var min = points[0];
        var max = points[0];
        foreach (var p in points)
        {
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }

        var centre = (min + max) * 0.5f;
        var radius = MathF.Max((max - min).Length() * 0.5f, 0.01f);
        var distance = MathF.Max(minDistance, radius / (fill * MathF.Min(tanV * strip.Height, tanH * strip.Width) * 0.5f));
        var aside = 0f;
        var lift = 0f;
        for (var i = 0; i < Iterations; i++)
        {
            var position = centre - (forward * distance) + (right * aside) + (up * lift);
            if (Bounds(points, new CloseUpShot(position, forward), right, up, tanV, tanH) is not { } box)
            {
                distance *= 1.5f;
                continue;
            }

            // Too big or too small: stand back or come in, keeping the same place on the screen.
            var ratio = MathF.Max(box.Width / (strip.Width * fill), box.Height / (strip.Height * fill));
            var next = MathF.Max(minDistance, distance * ratio);
            aside *= next / distance;
            lift *= next / distance;
            distance = next;

            // Off centre: step aside (or up) so the points' middle lands on the strip's.
            aside -= (strip.CentreX - box.CentreX) * distance * tanH * 0.5f;
            lift -= (strip.CentreY - box.CentreY) * distance * tanV * 0.5f;
        }

        return new CloseUpShot(centre - (forward * distance) + (right * aside) + (up * lift), forward);
    }

    /// <summary>
    /// Where <paramref name="point"/> lands on the screen of a camera at <paramref name="shot"/>, or null when it is
    /// behind the camera.
    /// </summary>
    public static Vector2? Project(CloseUpShot shot, Vector3 point, float verticalFov, float aspect)
    {
        var (right, up) = Axes(shot.Forward);
        var tanV = MathF.Tan(verticalFov * MathF.PI / 360f);
        return ProjectOne(shot, point, right, up, tanV, tanV * aspect);
    }

    /// <summary>The smallest screen rectangle holding every one of <paramref name="points"/>, or null if any is behind the camera.</summary>
    public static ScreenRect? Bounds(IReadOnlyList<Vector3> points, CloseUpShot shot, float verticalFov, float aspect)
    {
        ArgumentNullException.ThrowIfNull(points);
        var (right, up) = Axes(shot.Forward);
        var tanV = MathF.Tan(verticalFov * MathF.PI / 360f);
        return Bounds(points, shot, right, up, tanV, tanV * aspect);
    }

    private static ScreenRect? Bounds(IReadOnlyList<Vector3> points, CloseUpShot shot, Vector3 right, Vector3 up, float tanV, float tanH)
    {
        var minX = float.MaxValue;
        var maxX = float.MinValue;
        var minY = float.MaxValue;
        var maxY = float.MinValue;
        foreach (var p in points)
        {
            if (ProjectOne(shot, p, right, up, tanV, tanH) is not { } s)
            {
                return null;
            }

            minX = MathF.Min(minX, s.X);
            maxX = MathF.Max(maxX, s.X);
            minY = MathF.Min(minY, s.Y);
            maxY = MathF.Max(maxY, s.Y);
        }

        return new ScreenRect(minX, maxX, minY, maxY);
    }

    private static Vector2? ProjectOne(CloseUpShot shot, Vector3 point, Vector3 right, Vector3 up, float tanV, float tanH)
    {
        var offset = point - shot.Position;
        var depth = Vector3.Dot(offset, shot.Forward);
        if (depth <= 1e-3f)
        {
            return null;
        }

        return new Vector2(Vector3.Dot(offset, right) / depth / tanH, Vector3.Dot(offset, up) / depth / tanV);
    }

    private static (Vector3 Right, Vector3 Up) Axes(Vector3 forward)
    {
        var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        return (right, Vector3.Cross(right, forward));
    }
}
