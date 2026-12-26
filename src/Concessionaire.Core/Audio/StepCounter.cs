using System;

namespace Concessionaire.Core.Audio;

/// <summary>A footfall: which foot, and how fast the walker was going, 0 (barely) to 1 (full walk).</summary>
public readonly record struct Footfall(bool Left, float Pace);

/// <summary>
/// Counts footfalls from the ground a walker really covers, so pushing against a wall is silent and the steps keep
/// time with the walk whatever its speed. The first step falls soon after setting off; standing still for a moment
/// starts the count again.
/// </summary>
public sealed class StepCounter
{
    /// <summary>Below this speed the walker is standing: settling, or pressed against something.</summary>
    public const float StandingSpeed = 0.25f;

    /// <summary>How long a stand is before the next step counts as setting off again.</summary>
    public const double RestSeconds = 0.25;

    /// <summary>A jump longer than this in one tick is a placement, not a step.</summary>
    private const float LongestTick = 0.5f;

    // Setting off, the first foot comes down after a short reach.
    private const float FirstStep = 0.35f;

    private readonly float _stride;
    private readonly float _walkSpeed;
    private float _covered;
    private double _still = RestSeconds;
    private bool _left;

    /// <param name="stride">Ground covered between footfalls, in metres.</param>
    /// <param name="walkSpeed">The walker's full speed, in metres a second.</param>
    public StepCounter(float stride, float walkSpeed)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stride);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(walkSpeed);
        _stride = stride;
        _walkSpeed = walkSpeed;
    }

    /// <summary>Takes the ground covered in one tick, across the floor; returns the footfall it completes, if any.</summary>
    public Footfall? Walk(float metres, double seconds, bool onFloor = true)
    {
        if (!(seconds > 0) || !float.IsFinite(metres) || metres < 0 || metres > LongestTick)
        {
            return null;
        }

        var speed = (float)(metres / seconds);
        if (speed < StandingSpeed)
        {
            _still += seconds;
            return null;
        }

        if (_still >= RestSeconds)
        {
            _covered = _stride * (1f - FirstStep);
        }

        _still = 0;
        _covered += metres;
        if (_covered < _stride || !onFloor)
        {
            // In the air the reach is held at one step: landing is a footfall, not several.
            _covered = Math.Min(_covered, _stride);
            return null;
        }

        _covered -= _stride;
        _left = !_left;
        return new Footfall(_left, Math.Clamp(speed / _walkSpeed, 0f, 1f));
    }
}
