using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;

namespace Concessionaire.Core.Save;

/// <summary>
/// Checks a loaded save against the case and template it claims to continue, before the session is resumed. An empty
/// list means the save fits; each problem names what is wrong, for the log.
/// </summary>
public static class SaveValidator
{
    public static IReadOnlyList<string> Validate(SaveGame s, GeneratedCase c, CaseTemplate t)
    {
        ArgumentNullException.ThrowIfNull(s);
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(t);
        var problems = new List<string>();
        if (!string.Equals(s.Topic, c.Topic, StringComparison.Ordinal))
        {
            problems.Add("The save's topic does not match the case.");
        }

        var progress = s.Progress;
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
                SlotProgress.Restore(slot.Version, slot.HintLevel, slot.Solved, slot.Attempts);
            }
            catch (ArgumentOutOfRangeException exception)
            {
                problems.Add($"Slot '{slot.SlotId}' progress is out of range: {exception.Message}");
            }
        }

        var solved = progress.Slots.Where(slot => slot.Solved).Select(slot => slot.SlotId).ToHashSet(StringComparer.Ordinal);
        if (progress.SolvedOrder.Count != solved.Count || !solved.SetEquals(progress.SolvedOrder))
        {
            problems.Add("The solve order does not match the solved slots.");
        }

        var evidence = t.Evidence.TryGetValue(c.KillerId, out var pieces)
            ? pieces.Select(p => p.Id).ToHashSet(StringComparer.Ordinal)
            : [];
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

        foreach (var pin in s.Pins)
        {
            if (!found.Contains(pin.EvidenceId))
            {
                problems.Add($"A pin is on evidence '{pin.EvidenceId}', which has not been found.");
            }
        }

        foreach (var agentId in progress.AgentMemory.Keys)
        {
            if (!t.Agents.Contains(agentId, StringComparer.Ordinal))
            {
                problems.Add($"'{agentId}' is not an agent in this case.");
            }
        }

        return problems.AsReadOnly();
    }
}
