namespace Concessionaire.Core.Animation;

/// <summary>The mouth at one moment: how far the jaw is open, and how wide or rounded the lips are, each 0 to 1.</summary>
public readonly record struct MouthShape(float Open, float Wide, float Round);

/// <summary>
/// The mouth over one spoken line. The game drives a face from it without knowing where it came from: the text
/// estimate (<see cref="VisemeTrack"/>) today, recorded audio (<see cref="JawTrack.FromPcm"/>) once voices exist.
/// </summary>
public interface IMouthTrack
{
    /// <summary>The line's length in seconds; the mouth is shut outside it.</summary>
    double Seconds { get; }

    /// <summary>The mouth <paramref name="t"/> seconds into the line. Never allocates.</summary>
    MouthShape At(double t);
}
