using System;

namespace Concessionaire.Core.Audio;

/// <summary>
/// An eased fade in or out over a fixed time (see <see cref="AudioMath.FadeDb"/>). Starting a
/// fade the other way part-way through picks up from the current level, so there is no jump.
/// </summary>
public sealed class Fade
{
    private double _seconds;
    private double _elapsed;

    /// <summary>Starts silent (or at full level when <paramref name="fadingIn"/> is false) and fades over <paramref name="seconds"/>.</summary>
    public Fade(double seconds, bool fadingIn)
    {
        _seconds = Math.Max(seconds, 0);
        FadingIn = fadingIn;
    }

    public bool FadingIn { get; private set; }

    /// <summary>Where the fade is, 0 to 1.</summary>
    public float Progress => _seconds <= 0 ? 1f : (float)Math.Clamp(_elapsed / _seconds, 0, 1);

    public bool Done => Progress >= 1f;

    /// <summary>The level now, relative to full: 0 dB down to <see cref="AudioMath.SilenceDb"/>.</summary>
    public float Db => AudioMath.FadeDb(Progress, FadingIn);

    /// <summary>Advances the fade and returns the new level.</summary>
    public float Step(double deltaSeconds)
    {
        _elapsed += Math.Max(deltaSeconds, 0);
        return Db;
    }

    /// <summary>Turns the fade around to <paramref name="fadingIn"/> over <paramref name="seconds"/>, starting from the current level.</summary>
    public void Restart(double seconds, bool fadingIn)
    {
        // The eased curve is symmetric, so the opposite fade at 1 − p is at the same level as this one at p.
        var from = FadingIn == fadingIn ? Progress : 1f - Progress;
        FadingIn = fadingIn;
        _seconds = Math.Max(seconds, 0);
        _elapsed = from * _seconds;
    }
}
