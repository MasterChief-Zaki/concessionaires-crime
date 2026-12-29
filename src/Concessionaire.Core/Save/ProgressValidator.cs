using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;

namespace Concessionaire.Core.Save;

/// <summary>
/// The one set of rules a saved <see cref="InvestigationProgress"/> must meet to continue a case. Both
/// <see cref="Investigation.InvestigationSession"/> resumes (which throw on the first problem) and
/// <see cref="SaveValidator"/> (which lists them all) use it, so they cannot disagree.
/// </summary>
public static class ProgressValidator
{
    /// <param name="progress">The saved progress.</param>
    /// <param name="c">The case it claims to continue.</param>
    /// <param name="t">The case's template.</param>
    /// <param name="offline">Whether the case is played offline (the Tutorial): it has no agents, so no agent memory.</param>
    public static IReadOnlyList<string> Validate(InvestigationProgress progress, GeneratedCase c, CaseTemplate t, bool offline)
    {
        ArgumentNullException.ThrowIfNull(progress);
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(t);
        if (progress.Slots is null || progress.SolvedOrder is null || progress.EvidenceFound is null || progress.World is null
            || progress.AgentMemory is null || progress.UnlockedSecrets is null || progress.PrologueMemory is null
            || progress.Slots.Any(s => s?.SlotId is null) || progress.SolvedOrder.Any(id => id is null)
            || progress.EvidenceFound.Any(id => id is null) || progress.PrologueMemory.Any(line => line is null)
            || progress.AgentMemory.Values.Any(m => m is null) || progress.DetailsFound is null || progress.DetailsFound.Any(id => id is null)
            || progress.Hands is null || progress.Hands.Any(h => h?.SlotId is null || h.Places is null || h.Failures is null || h.Read is null || h.Lines is null || h.Runs is null))
        {
            return ["The saved progress is missing a section."];
        }

        var problems = new List<string>();
        var caseSlots = c.Slots.Select(slot => slot.SlotId).ToHashSet(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var slot in progress.Slots)
        {
            if (!caseSlots.Contains(slot.SlotId))
            {
                problems.Add($"Slot '{slot.SlotId}' is not in this case.");
            }
            else if (!seen.Add(slot.SlotId))
            {
                problems.Add($"Slot '{slot.SlotId}' is saved twice.");
            }

            if (slot.HintLevel is < 0 or > SlotProgress.MaxHintLevel)
            {
                problems.Add($"Slot '{slot.SlotId}' has hint level {slot.HintLevel}; hints run from 0 to {SlotProgress.MaxHintLevel}.");
                continue;
            }

            try
            {
                SlotProgress.Restore(slot.Version, slot.HintLevel, slot.Solved, slot.Attempts, slot.Answer, slot.First, slot.HandTries);
            }
            catch (ArgumentOutOfRangeException exception)
            {
                problems.Add($"Slot '{slot.SlotId}' progress is out of range: {exception.Message}");
            }
        }

        foreach (var hand in progress.Hands.GroupBy(h => (h.SlotId, h.Version)))
        {
            if (!caseSlots.Contains(hand.Key.SlotId) || !Enum.IsDefined(hand.Key.Version))
            {
                problems.Add($"The hand of '{hand.Key.SlotId}' is not in this case.");
            }
            else if (hand.Count() > 1)
            {
                problems.Add($"The hand of '{hand.Key.SlotId}' is saved twice.");
            }
        }

        var solved = progress.Slots.Where(slot => slot.Solved).Select(slot => slot.SlotId).ToHashSet(StringComparer.Ordinal);
        if (progress.SolvedOrder.Count != solved.Count || !solved.SetEquals(progress.SolvedOrder))
        {
            problems.Add("The solve order does not match the solved slots.");
        }

        // The run's evidence: its puzzles' and the scene's lying in the house this run.
        var evidence = t.Evidence.TryGetValue(c.KillerId, out var pieces)
            ? pieces.Select(p => p.Id).ToHashSet(StringComparer.Ordinal)
            : [];
        evidence.UnionWith(t.SceneEvidenceFor(c.KillerId).Select(p => p.Id));
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in progress.EvidenceFound)
        {
            if (!evidence.Contains(id))
            {
                problems.Add($"Evidence '{id}' is not in this case.");
            }
            else if (!found.Add(id))
            {
                problems.Add($"Evidence '{id}' is found twice.");
            }
        }

        foreach (var agentId in progress.AgentMemory.Keys)
        {
            if (offline)
            {
                problems.Add($"An offline case has no agents, but the save holds memory for '{agentId}'.");
            }
            else if (!t.Agents.Contains(agentId, StringComparer.Ordinal))
            {
                problems.Add($"'{agentId}' is not an agent in this case.");
            }
        }

        var details = new HashSet<string>(StringComparer.Ordinal);
        foreach (var detail in progress.DetailsFound)
        {
            if (!IsDetailId(detail))
            {
                problems.Add($"Inspection detail '{detail}' is not an object.detail id.");
            }
            else if (!details.Add(detail))
            {
                problems.Add($"Inspection detail '{detail}' is found twice.");
            }
        }

        if (progress.UnlockedSecrets.Any(string.IsNullOrWhiteSpace))
        {
            problems.Add("A saved secret id is blank.");
        }

        if (offline && progress.PrologueMemory.Count > 0)
        {
            problems.Add("An offline case has no agents to remember the prologue.");
        }

        return problems.AsReadOnly();
    }

    /// <summary>Whether <paramref name="id"/> reads <c>object.detail</c>: two non-blank parts around one dot.</summary>
    public static bool IsDetailId(string? id) =>
        id is not null && id.Split('.') is [{ } owner, { } detail] && !string.IsNullOrWhiteSpace(owner) && !string.IsNullOrWhiteSpace(detail)
        && id.Trim() == id;
}
