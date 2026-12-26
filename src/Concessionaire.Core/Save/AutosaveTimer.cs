namespace Concessionaire.Core.Save;

/// <summary>
/// When the timed autosave is due: every <see cref="IntervalSeconds"/> of play since the last save, or
/// <see cref="RetrySeconds"/> after a save that failed. A run of failures lasts until a save succeeds.
/// </summary>
public sealed class AutosaveTimer
{
    public const double IntervalSeconds = 120;
    public const double RetrySeconds = 30;

    private double _left = IntervalSeconds;

    /// <summary>Whether the last save failed: the case as it stands is not kept.</summary>
    public bool Failing { get; private set; }

    /// <summary>Counts <paramref name="seconds"/> of play. True once a save is due, until one succeeds or fails.</summary>
    public bool Tick(double seconds)
    {
        _left -= seconds;
        return _left <= 0;
    }

    /// <summary>A save was written, on the timer or not, or another case began: the next is due a whole interval from now.</summary>
    public void Restart()
    {
        Failing = false;
        _left = IntervalSeconds;
    }

    /// <summary>
    /// A save failed, on the timer or not. True when it is worth reporting: the first of a run, then no more than one
    /// every <see cref="RetrySeconds"/>. A failure within the wait does not put the next try off.
    /// </summary>
    public bool Fail()
    {
        if (Failing && _left > 0)
        {
            return false;
        }

        Failing = true;
        _left = RetrySeconds;
        return true;
    }
}
