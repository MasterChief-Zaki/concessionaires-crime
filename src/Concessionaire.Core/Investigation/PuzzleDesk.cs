using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Case;

namespace Concessionaire.Core.Investigation;

/// <summary>
/// The player's side of the puzzles, kept apart from any screen: answers being judged, verdicts not yet shown, the
/// last verdict per slot and unsent drafts. An answer is judged to the end even when the puzzle is put down, and its
/// verdict waits here to be shown the next time the puzzle is picked up.
/// <para>Main thread only, like the <see cref="InvestigationSession"/> it submits to.</para>
/// </summary>
public sealed class PuzzleDesk
{
    private readonly InvestigationSession _session;
    private readonly HashSet<string> _judging = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AnswerResult> _unseen = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Verdict> _last = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _drafts = new(StringComparer.Ordinal);

    public PuzzleDesk(InvestigationSession session)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
    }

    /// <summary>A judged answer, or a judge failure, has come back for the slot. Raised on the main thread.</summary>
    public event Action<string, AnswerResult>? Settled;

    public bool IsJudging(string slotId) => _judging.Contains(slotId);

    /// <summary>The slot's last verdict, shown or not; null before any answer was judged.</summary>
    public Verdict? LastVerdict(string slotId) => _last.GetValueOrDefault(slotId);

    /// <summary>The answer being written for the slot, kept while the puzzle is put down.</summary>
    public string Draft(string slotId) => _drafts.GetValueOrDefault(slotId, string.Empty);

    public void SaveDraft(string slotId, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        _drafts[slotId] = text;
    }

    /// <summary>The slot's verdict (or judge failure) that has not been shown yet, marking it shown; null if none.</summary>
    public AnswerResult? TakeUnseen(string slotId) => _unseen.Remove(slotId, out var result) ? result : null;

    /// <summary>
    /// Submits an answer to the slot's current puzzle. A blank or overlong answer, or a second answer while one is
    /// judged, comes back at once and is not kept. A judged answer or a judge failure is kept as unseen until
    /// <see cref="TakeUnseen"/>, and <see cref="Settled"/> is raised. Returns null when the session ended first.
    /// </summary>
    public async Task<AnswerResult?> SubmitAsync(string slotId, string answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        if (_judging.Contains(slotId))
        {
            return new AnswerResult(AnswerStatus.Busy, Error: "The last answer here is still being weighed.");
        }

        var version = _session.Progress(slotId).Version;
        _judging.Add(slotId);
        AnswerResult result;
        try
        {
            // Not tied to a screen: closing the puzzle does not cancel it; only the session's end does.
            result = await _session.SubmitAnswerAsync(slotId, answer, CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        finally
        {
            _judging.Remove(slotId);
        }

        if (result.Status is not (AnswerStatus.Judged or AnswerStatus.JudgeFailed))
        {
            return result;
        }

        if (result.Verdict is { } verdict)
        {
            _last[slotId] = verdict;
            if (verdict.Kind == VerdictKind.Correct || _session.Progress(slotId).Version != version)
            {
                _drafts.Remove(slotId);
            }
        }

        _unseen[slotId] = result;
        Settled?.Invoke(slotId, result);
        return result;
    }
}
