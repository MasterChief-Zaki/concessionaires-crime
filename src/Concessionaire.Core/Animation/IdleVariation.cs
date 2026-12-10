using System;
using System.Collections.Generic;

namespace Concessionaire.Core.Animation;

/// <summary>
/// Occasional in-place idle variations (a weight shift, a sip): one every 8–20 s, seeded, never the same twice running.
/// Seated characters use the seated set. The first variation comes 8–20 s after the first call.
/// </summary>
public sealed class IdleVariation(int seed, IReadOnlyList<string> standing, IReadOnlyList<string> seated)
{
    public const double MinInterval = 8.0;
    public const double MaxInterval = 20.0;

    private readonly Random _random = new(seed);
    private readonly IReadOnlyList<string> _standing = standing ?? throw new ArgumentNullException(nameof(standing));
    private readonly IReadOnlyList<string> _seated = seated ?? throw new ArgumentNullException(nameof(seated));
    private double? _nextAt;
    private string? _last;

    /// <summary>The variation to start at <paramref name="now"/> seconds, or null for none.</summary>
    public string? Next(double now, Posture posture)
    {
        if (_nextAt is null)
        {
            _nextAt = now + Interval();
            return null;
        }

        if (now < _nextAt)
        {
            return null;
        }

        _nextAt = now + Interval();
        var pick = ActingSets.PickOther(_random, posture == Posture.Seated ? _seated : _standing, _last);
        _last = pick ?? _last;
        return pick;
    }

    private double Interval() => MinInterval + (_random.NextDouble() * (MaxInterval - MinInterval));
}
