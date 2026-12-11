using System;
using System.Collections.Generic;

namespace Concessionaire.Core.Animation;

/// <summary>
/// Picks talking gestures (in-place, upper body): only while speaking, at least 2.5 s apart (2.5–4.5 s, seeded), and
/// never the same gesture twice running. Seated characters use the seated set. <c>gapScale</c> stretches (above 1) or
/// shortens (below 1) the gaps, for a persona's manner (<see cref="ActingStyle"/>).
/// </summary>
public sealed class GestureScheduler(int seed, IReadOnlyList<string> standing, IReadOnlyList<string> seated, double gapScale = 1.0)
{
    public const double MinGap = 2.5;
    public const double ExtraGap = 2.0;

    private readonly Random _random = new(seed);
    private readonly IReadOnlyList<string> _standing = standing ?? throw new ArgumentNullException(nameof(standing));
    private readonly IReadOnlyList<string> _seated = seated ?? throw new ArgumentNullException(nameof(seated));
    private double _nextAt = double.NegativeInfinity;
    private readonly double _gapScale = double.IsFinite(gapScale) && gapScale > 0 ? gapScale : throw new ArgumentOutOfRangeException(nameof(gapScale));
    private string? _last;

    /// <summary>The gesture to start at <paramref name="now"/> seconds, or null for none.</summary>
    public string? Next(double now, bool speaking, Posture posture)
    {
        if (!speaking || now < _nextAt)
        {
            return null;
        }

        var pick = ActingSets.PickOther(_random, posture == Posture.Seated ? _seated : _standing, _last);
        if (pick is not null)
        {
            _last = pick;
            _nextAt = now + ((MinGap + (_random.NextDouble() * ExtraGap)) * _gapScale);
        }

        return pick;
    }
}

internal static class ActingSets
{
    /// <summary>A random entry other than <paramref name="last"/>, or null when there is none.</summary>
    public static string? PickOther(Random random, IReadOnlyList<string> set, string? last)
    {
        var candidates = 0;
        for (var i = 0; i < set.Count; i++)
        {
            candidates += set[i] != last ? 1 : 0;
        }

        if (candidates == 0)
        {
            return null;
        }

        var pick = random.Next(candidates);
        for (var i = 0; i < set.Count; i++)
        {
            if (set[i] != last && pick-- == 0)
            {
                return set[i];
            }
        }

        return null;
    }
}
