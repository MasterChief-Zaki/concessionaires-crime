using System;

namespace Concessionaire.Core.Audio;

/// <summary>
/// A loop inside a track that has its own intro and ending: the first pass plays from the top, and at
/// <see cref="To"/> a second player takes over from <see cref="From"/> while the first fades out over
/// <see cref="Crossfade"/>. The two points must be the same moment of the same phrase, a whole number of bars
/// apart. All times are positions in the track, in seconds.
/// </summary>
public sealed record MusicLoop
{
    public MusicLoop(double from, double to, double crossfade)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(from);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(crossfade);
        if (!(to - from > crossfade))
        {
            throw new ArgumentOutOfRangeException(nameof(to), to, "The loop must be longer than its crossfade.");
        }

        From = from;
        To = to;
        Crossfade = crossfade;
    }

    public double From { get; }

    public double To { get; }

    public double Crossfade { get; }

    /// <summary>Whether the playing pass has reached the point where the next one takes over.</summary>
    public bool IsDue(double position) => position >= To;

    /// <summary>
    /// Where the next pass starts when the hand-over is noticed at <paramref name="position"/>, a frame or more
    /// after <see cref="To"/>: as far past <see cref="From"/>, so the beat carries on in step.
    /// </summary>
    public double NextStart(double position) => From + (Math.Max(position - To, 0) % (To - From));

    /// <summary>
    /// The linear gains of the two passes, <paramref name="seconds"/> after the hand-over. They sum to 1: both
    /// play the same phrase in step, so their waveforms add, and an equal-power fade would swell.
    /// </summary>
    public (float Outgoing, float Incoming) Gains(double seconds)
    {
        var incoming = (float)Math.Clamp(seconds / Crossfade, 0, 1);
        return (1f - incoming, incoming);
    }
}
