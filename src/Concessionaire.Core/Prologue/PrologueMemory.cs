using System;
using System.Collections.Generic;
using System.Linq;

namespace Concessionaire.Core.Prologue;

/// <summary>A required beat the player heard in full.</summary>
/// <param name="GroupId">The conversation it was said in.</param>
/// <param name="SpeakerId">Who said it.</param>
/// <param name="SpeakerNameKey">Translation key of the speaker's display name.</param>
/// <param name="LineId">Translation key of the line.</param>
public sealed record OverheardBeat(string GroupId, string SpeakerId, string SpeakerNameKey, string LineId);

/// <summary>
/// What Nadia actually overheard in the prologue, kept for the investigation: each beat once,
/// in the order she heard it. <see cref="Lines"/> reads them out in British English, the
/// language agents read static content in.
/// </summary>
public sealed class PrologueMemory
{
    /// <summary>The language the remembered lines are read in.</summary>
    public const string ReadingLocale = "en_GB";

    private readonly List<OverheardBeat> _beats = [];

    public IReadOnlyList<OverheardBeat> Beats => _beats;

    /// <summary>Remembers a heard beat. False if it was already remembered.</summary>
    public bool Record(OverheardBeat beat)
    {
        ArgumentNullException.ThrowIfNull(beat);
        if (_beats.Any(b => b.GroupId == beat.GroupId && b.LineId == beat.LineId))
        {
            return false;
        }

        _beats.Add(beat);
        return true;
    }

    public void Clear() => _beats.Clear();

    /// <summary>Each remembered beat as "Speaker: line", in British English.</summary>
    public IReadOnlyList<string> Lines(ILineText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return _beats
            .Select(b => $"{text.Resolve(b.SpeakerNameKey, ReadingLocale)}: {text.Resolve(b.LineId, ReadingLocale)}")
            .ToArray();
    }
}
