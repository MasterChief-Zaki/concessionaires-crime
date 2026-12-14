using System;
using System.Collections.Generic;
using System.Linq;

namespace Concessionaire.Core.Case;

public enum CaseProblemCode
{
    MissingSlot,
    MissingReward,
    UnknownEvidence,
    IdeaCount,
    UnclearedImplication,
    KillerChainIncomplete,
    EmptyField,
    NpcLineLeaksAnswer,
    UnknownNpc,
    AnswerInPropText,
    MissingNpcLine,
    PuzzleItems,
    AnswerInQuestion,
}

public sealed record CaseProblem(CaseProblemCode Code, string Path, string Message);

public static class CaseTemplateValidator
{
    /// <summary>Checks that every killer run is solvable: rewards exist, evidence resolves, innocents are cleared and the killer is implicated.</summary>
    public static IReadOnlyList<CaseProblem> Validate(CaseTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        var problems = new List<CaseProblem>();

        if (template.Slots.Count == 0)
        {
            problems.Add(new(CaseProblemCode.MissingSlot, "slots", "The template has no slots."));
        }

        CheckFields(template, problems);

        foreach (var killer in template.Agents)
        {
            CheckRun(template, killer, problems);
        }

        return problems;
    }

    private static void CheckFields(CaseTemplate template, List<CaseProblem> problems)
    {
        for (var i = 0; i < template.Slots.Count; i++)
        {
            var slot = template.Slots[i];
            if (Blank(slot.Id) || Blank(slot.RoomId) || Blank(slot.Marker))
            {
                problems.Add(new(CaseProblemCode.EmptyField, $"slots[{i}]", "A slot needs an id, a room and a marker."));
            }
        }

        foreach (var npc in template.StaticNpcs)
        {
            if (Blank(npc.NpcId) || Blank(npc.TestimonyDialoguePath))
            {
                problems.Add(new(CaseProblemCode.EmptyField, "staticNpcs", "A static NPC needs an id and a testimony path."));
            }
            else if (!template.NpcVoices.TryGetValue(npc.NpcId, out var voice) || Blank(voice))
            {
                problems.Add(new(CaseProblemCode.EmptyField, $"npcVoices.{npc.NpcId}", $"Static NPC '{npc.NpcId}' has no voice description."));
            }
        }

        foreach (var agent in template.Agents)
        {
            if (!template.KillerSecretKeys.TryGetValue(agent, out var key) || Blank(key))
            {
                problems.Add(new(CaseProblemCode.EmptyField, $"killerSecretKeys.{agent}", $"Agent '{agent}' has no secret key."));
            }
        }

        var runIds = template.Evidence.Values.SelectMany(p => p).Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        var sceneEvidence = template.SceneEvidence ?? [];
        for (var i = 0; i < sceneEvidence.Count; i++)
        {
            var piece = sceneEvidence[i];
            if (piece is null || Blank(piece.Id) || Blank(piece.TextKey))
            {
                problems.Add(new(CaseProblemCode.EmptyField, $"sceneEvidence[{i}]", "A piece of scene evidence needs an id and a text key."));
            }
            else if (runIds.Contains(piece.Id))
            {
                problems.Add(new(CaseProblemCode.UnknownEvidence, $"sceneEvidence[{i}]", $"Scene evidence '{piece.Id}' has the same id as a run's evidence."));
            }
            else
            {
                CheckScenePiece(template, piece, i, runIds, problems);
            }
        }

        var sceneIds = sceneEvidence.Where(p => p is not null).Select(p => p.Id).ToList();
        foreach (var duplicate in sceneIds.GroupBy(id => id, StringComparer.Ordinal).Where(g => g.Count() > 1))
        {
            problems.Add(new(CaseProblemCode.UnknownEvidence, "sceneEvidence", $"Scene evidence '{duplicate.Key}' is listed twice."));
        }

        foreach (var (killer, pieces) in template.Evidence)
        {
            for (var i = 0; i < pieces.Count; i++)
            {
                if (Blank(pieces[i].Id) || Blank(pieces[i].TextKey))
                {
                    problems.Add(new(CaseProblemCode.EmptyField, $"evidence.{killer}[{i}]", "A piece of evidence needs an id and a text key."));
                }
            }
        }
    }

    private static void CheckRun(CaseTemplate template, string killer, List<CaseProblem> problems)
    {
        if (!template.Evidence.TryGetValue(killer, out var pieces))
        {
            problems.Add(new(CaseProblemCode.KillerChainIncomplete, $"evidence.{killer}", $"No evidence for a run where '{killer}' is the killer."));
            return;
        }

        var byId = new Dictionary<string, EvidencePiece>(StringComparer.Ordinal);
        foreach (var piece in pieces)
        {
            byId[piece.Id] = piece;
        }

        // Slot index at which each piece is revealed in this run.
        var revealedAt = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < template.Slots.Count; i++)
        {
            var slot = template.Slots[i];
            if (!slot.RewardByKiller.TryGetValue(killer, out var rewardId) || Blank(rewardId))
            {
                problems.Add(new(CaseProblemCode.MissingReward, $"slots[{i}].rewardByKiller.{killer}", $"Slot '{slot.Id}' has no reward when '{killer}' is the killer."));
            }
            else if (!byId.ContainsKey(rewardId))
            {
                problems.Add(new(CaseProblemCode.UnknownEvidence, $"slots[{i}].rewardByKiller.{killer}", $"Slot '{slot.Id}' rewards unknown evidence '{rewardId}'."));
            }
            else
            {
                revealedAt[rewardId] = i;
            }
        }

        foreach (var piece in pieces)
        {
            if (!revealedAt.ContainsKey(piece.Id))
            {
                problems.Add(new(CaseProblemCode.MissingSlot, $"evidence.{killer}.{piece.Id}", $"Evidence '{piece.Id}' is never revealed by a slot when '{killer}' is the killer."));
            }

            if (piece.Implicates is not null && !template.Agents.Contains(piece.Implicates))
            {
                problems.Add(new(CaseProblemCode.UnknownEvidence, $"evidence.{killer}.{piece.Id}.implicates", $"Evidence '{piece.Id}' implicates unknown agent '{piece.Implicates}'."));
            }

            if (piece.Clears is not null && !byId.ContainsKey(piece.Clears))
            {
                problems.Add(new(CaseProblemCode.UnknownEvidence, $"evidence.{killer}.{piece.Id}.clears", $"Evidence '{piece.Id}' clears unknown evidence '{piece.Clears}'."));
            }
        }

        if (!pieces.Any(p => p.Implicates == killer))
        {
            problems.Add(new(CaseProblemCode.KillerChainIncomplete, $"evidence.{killer}", $"No evidence implicates '{killer}' when they are the killer."));
        }

        foreach (var piece in pieces.Where(p => p.Implicates is not null && p.Implicates != killer))
        {
            if (!revealedAt.TryGetValue(piece.Id, out var shownAt))
            {
                continue;
            }

            var cleared = pieces.Any(c => c.Clears == piece.Id && revealedAt.TryGetValue(c.Id, out var clearedAt) && clearedAt > shownAt);
            if (!cleared)
            {
                problems.Add(new(CaseProblemCode.UnclearedImplication, $"evidence.{killer}.{piece.Id}", $"Evidence '{piece.Id}' implicates innocent '{piece.Implicates}' and is not cleared by a later slot."));
            }
        }
    }

    /// <summary>
    /// A scene piece may point at a suspect or a witness, may explain away a run's evidence, and may name only suspects as
    /// the killers whose runs it lies in.
    /// </summary>
    private static void CheckScenePiece(CaseTemplate template, EvidencePiece piece, int index, HashSet<string> runIds, List<CaseProblem> problems)
    {
        var path = $"sceneEvidence[{index}]";
        var people = template.Agents.Concat(template.StaticNpcs.Select(n => n.NpcId)).ToHashSet(StringComparer.Ordinal);
        if (piece.Implicates is not null && !people.Contains(piece.Implicates))
        {
            problems.Add(new(CaseProblemCode.UnknownEvidence, $"{path}.implicates", $"Scene evidence '{piece.Id}' implicates unknown person '{piece.Implicates}'."));
        }

        if (piece.Clears is not null && !runIds.Contains(piece.Clears))
        {
            problems.Add(new(CaseProblemCode.UnknownEvidence, $"{path}.clears", $"Scene evidence '{piece.Id}' clears unknown evidence '{piece.Clears}'."));
        }

        if (piece.Corroborates is { } fact && template.Agents.Where(piece.InRun).Any(killer =>
            !template.Evidence.TryGetValue(killer, out var chain) ||
            !chain.Any(p => p.Id == fact && p.Implicates == piece.Implicates)))
        {
            problems.Add(new(CaseProblemCode.UnknownEvidence, $"{path}.corroborates", $"'{fact}' must point to the same person in every run with '{piece.Id}'."));
        }

        foreach (var killer in piece.Killers ?? [])
        {
            if (!template.Agents.Contains(killer, StringComparer.Ordinal))
            {
                problems.Add(new(CaseProblemCode.UnknownEvidence, $"{path}.killers", $"Scene evidence '{piece.Id}' names '{killer}', who is not a suspect."));
            }
        }

        if (piece.RoomId is { } room && Blank(room))
        {
            problems.Add(new(CaseProblemCode.EmptyField, $"{path}.roomId", $"Scene evidence '{piece.Id}' has a blank room."));
        }
    }

    private static bool Blank(string? value) => string.IsNullOrWhiteSpace(value);
}
