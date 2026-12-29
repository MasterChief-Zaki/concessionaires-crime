using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Case;

namespace Concessionaire.Core.Investigation;

/// <summary>
/// The player's side of the puzzles, kept apart from any screen: answers being judged, verdicts not yet shown, the
/// last verdict per slot, in the player's language where it is authored, and unsent drafts. An answer is judged to the end even when the puzzle is put down, and its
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
    private readonly Dictionary<string, List<string>> _hints = new(StringComparer.Ordinal);

    public PuzzleDesk(InvestigationSession session)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
    }

    /// <summary>A judged answer, or a judge failure, has come back for the slot. Raised on the main thread.</summary>
    public event Action<string, AnswerResult>? Settled;

    public bool IsJudging(string slotId) => _judging.Contains(slotId);

    /// <summary>The slot's last verdict, shown or not; null before any answer was judged.</summary>
    public Verdict? LastVerdict(string slotId) => _last.GetValueOrDefault(slotId)?.In(_session.Locale);

    /// <summary>The answer being written for the slot, kept while the puzzle is put down.</summary>
    public string Draft(string slotId) => _drafts.GetValueOrDefault(slotId, string.Empty);

    public void SaveDraft(string slotId, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        _drafts[slotId] = text;
    }

    /// <summary>The slot's hand as the player left it, kept while the puzzle is put down; null when the slot is played on paper.</summary>
    public HandPlay? Hand(string slotId) => _session.HandInPlay(slotId);

    /// <summary>Takes the easier hand once it is offered. What the player has written so far stays.</summary>
    public bool TakeEasier(string slotId) => Hand(slotId) is { OffersEasier: true } && _session.TakeEasier(slotId);

    /// <summary>What the judge is told of the slot's hand: every clue read and hint given, on either version.</summary>
    private HandReport Report(string slotId) => Hand(slotId) is { } play
        ? new HandReport(
            play.Arrangement,
            play.Settled,
            [.. _session.CluesRead(slotId), .. _hints.GetValueOrDefault(slotId, []), .. play.Mechanic.CanBeWorked ? [] : play.Written.Parts.Select(p => p.Text)])
        {
            Dealt = play.Written,
            SettledAt = play.SettledAt,
        }
        : HandReport.Untouched;

    /// <summary>The slot's verdict (or judge failure) that has not been shown yet, marking it shown; null if none.</summary>
    public AnswerResult? TakeUnseen(string slotId) =>
        _unseen.Remove(slotId, out var result) ? result with { Verdict = result.Verdict?.In(_session.Locale) } : null;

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
        var played = Hand(slotId);
        _judging.Add(slotId);
        AnswerResult result;
        try
        {
            // Not tied to a screen: closing the puzzle does not cancel it; only the session's end does.
            result = await _session.SubmitAnswerAsync(slotId, answer, Report(slotId), CancellationToken.None);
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
            if (verdict.Kind != VerdictKind.Correct)
            {
                played?.AnswerFellShort();
                if (Hand(slotId) is { } turned && turned != played)
                {
                    // The answer turned the slot to its easier puzzle: the word on what was missing goes along.
                    turned.AnswerFellShort();
                }
            }

            if (verdict.Hint is { } hint)
            {
                // In every language there is: a hint repeated back after a change of language is still repeated.
                (_hints.TryGetValue(slotId, out var given) ? given : _hints[slotId] = []).AddRange(verdict.AllHints?.Values ?? [hint]);
            }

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
