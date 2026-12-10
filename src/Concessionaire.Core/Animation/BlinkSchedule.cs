using System;

namespace Concessionaire.Core.Animation;

/// <summary>When a character blinks: every 2–6 s, with a 15% chance of a second blink 0.25 s after the first.</summary>
public sealed class BlinkSchedule(int seed)
{
    public const double MinInterval = 2.0;
    public const double MaxInterval = 6.0;
    public const double DoubleBlinkChance = 0.15;
    public const double DoubleBlinkGap = 0.25;
    public const double CloseSeconds = 0.06;
    public const double OpenSeconds = 0.09;
    public const double BlinkSeconds = CloseSeconds + OpenSeconds;

    private readonly Random _random = new(seed);
    private bool _doublePending;

    /// <summary>Seconds from this blink's start to the next blink's start.</summary>
    public double NextInterval()
    {
        if (_doublePending)
        {
            _doublePending = false;
            return DoubleBlinkGap;
        }

        _doublePending = _random.NextDouble() < DoubleBlinkChance;
        return MinInterval + (_random.NextDouble() * (MaxInterval - MinInterval));
    }

    /// <summary>Eyelid closure, 0 open to 1 shut, <paramref name="sinceStart"/> seconds into a blink: shut by 0.06 s, open by 0.15 s.</summary>
    public static float Closure(double sinceStart)
    {
        if (sinceStart <= 0 || sinceStart >= BlinkSeconds)
        {
            return 0f;
        }

        return sinceStart < CloseSeconds
            ? (float)(sinceStart / CloseSeconds)
            : (float)(1.0 - ((sinceStart - CloseSeconds) / OpenSeconds));
    }
}
