using System;
using System.Collections.Generic;
using System.Linq;

namespace Concessionaire.Core.Voice;

/// <summary>One line to render with a voice into a file relative to <c>game/audio/voice/</c>.</summary>
public sealed record RenderJob(VoiceLine Line, VoiceSpec Voice, string File);

/// <summary>The jobs still to render and their total character count, which is what providers bill.</summary>
public sealed record RenderPlan(IReadOnlyList<RenderJob> Jobs, int Characters);

public static class VoiceRenderPlan
{
    /// <summary>The stale lines as jobs writing <c>&lt;locale&gt;/&lt;lineId&gt;.wav</c>; up-to-date lines are skipped.</summary>
    /// <exception cref="InvalidOperationException">A stale line's speaker has no voice in the cast.</exception>
    public static RenderPlan Build(IReadOnlyList<VoiceLine> lines, VoiceManifest manifest, VoiceCast cast)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(cast);
        var jobs = manifest.Stale(lines, cast)
            .Select(line => new RenderJob(
                line,
                cast.Find(line.SpeakerId, line.Locale)
                    ?? throw new InvalidOperationException($"Speaker '{line.SpeakerId}' has no voice for {line.Locale} (line '{line.LineId}')."),
                FileFor(line)))
            .ToList();
        return new RenderPlan(jobs, jobs.Sum(job => job.Line.Text.Length));
    }

    public static string FileFor(VoiceLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return $"{line.Locale}/{line.LineId}.wav";
    }
}
