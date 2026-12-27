using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Agents;

namespace Concessionaire.Core.Case;

/// <summary>Checks a generated case against its template before it is played. The messages are fed back to the model.</summary>
public static class CaseValidator
{
    public static IReadOnlyList<CaseProblem> Validate(GeneratedCase c, CaseTemplate t)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(t);
        var problems = new List<CaseProblem>();

        if (Blank(c.Topic) || Blank(c.Locale) || Blank(c.InvestigatorName))
        {
            problems.Add(new(CaseProblemCode.EmptyField, "case", "The case needs a topic, a locale and an investigator name."));
        }

        if (Blank(c.KillerId) || !t.Agents.Contains(c.KillerId))
        {
            problems.Add(new(CaseProblemCode.UnknownNpc, "killerId", $"The killer '{c.KillerId}' is not one of the agents."));
        }

        CheckIdeas(c, t, problems);
        problems.AddRange(ValidateSlots(c, t));
        problems.AddRange(ValidateNpcLines(c, t));
        return problems;
    }

    /// <summary>Slot and puzzle checks only: what the puzzle call is responsible for.</summary>
    internal static IReadOnlyList<CaseProblem> ValidateSlots(GeneratedCase c, CaseTemplate t)
    {
        var problems = new List<CaseProblem>();
        var slots = c.Slots ?? Array.Empty<SlotContent>();
        var ideas = c.Ideas ?? Array.Empty<TopicIdea>();

        for (var i = 0; i < t.Slots.Count; i++)
        {
            var expected = t.Slots[i];
            var slot = i < slots.Count ? slots[i] : null;
            if (slot is null || slot.SlotId != expected.Id)
            {
                problems.Add(new(CaseProblemCode.MissingSlot, $"slots[{i}]", $"Entry {i + 1} must be slot '{expected.Id}' (slots come in the given order), but it is '{slot?.SlotId ?? "missing"}'."));
                continue;
            }

            var expectedIdea = i < ideas.Count ? ideas[i]?.Id : null;
            if (Blank(slot.IdeaId) || slot.IdeaId != expectedIdea)
            {
                problems.Add(new(CaseProblemCode.IdeaCount, $"slots[{i}]", $"Slot '{expected.Id}' must carry idea '{expectedIdea}' (ideas fill slots in difficulty order), not '{slot.IdeaId}'."));
            }

            CheckPuzzle(slot.Original, expected, $"slots[{i}].original", problems);
            CheckPuzzle(slot.Remedial, expected, $"slots[{i}].remedial", problems);
        }

        foreach (var extra in slots.Skip(t.Slots.Count))
        {
            problems.Add(new(CaseProblemCode.MissingSlot, "slots", $"There are only {t.Slots.Count} slots; remove the extra entry '{extra?.SlotId}'."));
        }

        return problems;
    }

    /// <summary>NPC topic line checks only: what the testimony call is responsible for.</summary>
    internal static IReadOnlyList<CaseProblem> ValidateNpcLines(GeneratedCase c, CaseTemplate t)
    {
        var problems = new List<CaseProblem>();
        var lines = c.NpcLines ?? Array.Empty<NpcTopicLine>();
        var ideaIds = (c.Ideas ?? Array.Empty<TopicIdea>()).Where(i => i is not null).Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
        var known = t.StaticNpcs.Select(n => n.NpcId).ToHashSet(StringComparer.Ordinal);
        var answers = ReferenceAnswers(c);

        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (line is null)
            {
                problems.Add(new(CaseProblemCode.EmptyField, $"npcLines[{i}]", $"NPC line {i + 1} is empty."));
                continue;
            }

            var path = $"npcLines.{line.NpcId}";
            if (!known.Contains(line.NpcId ?? string.Empty))
            {
                problems.Add(new(CaseProblemCode.UnknownNpc, $"npcLines[{i}]", $"'{line.NpcId}' is not a scripted NPC; use only: {string.Join(", ", known)}."));
            }

            if (Blank(line.Question) || Blank(line.Answer))
            {
                problems.Add(new(CaseProblemCode.EmptyField, path, $"The line for '{line.NpcId}' needs a question and an answer."));
            }

            if (!ideaIds.Contains(line.IdeaId ?? string.Empty))
            {
                problems.Add(new(CaseProblemCode.IdeaCount, path, $"The line for '{line.NpcId}' refers to unknown idea '{line.IdeaId}'."));
            }

            if (!Blank(line.Answer))
            {
                var spoken = PhraseLeakGuard.Normalise(line.Answer);
                foreach (var (slotId, text, normalised) in answers)
                {
                    if (spoken.Contains(normalised, StringComparison.Ordinal))
                    {
                        problems.Add(new(CaseProblemCode.NpcLineLeaksAnswer, path, $"The answer of '{line.NpcId}' contains the reference answer of slot '{slotId}': '{text}'. Remove or rephrase it; offer an angle, never the answer itself."));
                    }
                }
            }
        }

        foreach (var npc in t.StaticNpcs)
        {
            var count = lines.Count(l => l?.NpcId == npc.NpcId);
            if (count != 1)
            {
                problems.Add(new(CaseProblemCode.MissingNpcLine, $"npcLines.{npc.NpcId}", $"Scripted NPC '{npc.NpcId}' needs exactly one line, not {count}."));
            }
        }

        return problems;
    }

    private static void CheckIdeas(GeneratedCase c, CaseTemplate t, List<CaseProblem> problems)
    {
        var ideas = c.Ideas ?? Array.Empty<TopicIdea>();
        if (ideas.Count != t.Slots.Count)
        {
            problems.Add(new(CaseProblemCode.IdeaCount, "ideas", $"The case needs {t.Slots.Count} ideas, one per slot, not {ideas.Count}."));
        }

        for (var i = 0; i < ideas.Count; i++)
        {
            var idea = ideas[i];
            if (idea is null || Blank(idea.Id) || Blank(idea.Title) || Blank(idea.Explanation) || Blank(idea.Rubric))
            {
                problems.Add(new(CaseProblemCode.EmptyField, $"ideas[{i}]", "An idea needs an id, a title, an explanation and a rubric."));
            }
        }
    }

    private static void CheckPuzzle(PuzzleContent? puzzle, SlotTemplate slot, string path, List<CaseProblem> problems)
    {
        if (puzzle is null || Blank(puzzle.PropText) || Blank(puzzle.Question) || Blank(puzzle.ReferenceAnswer))
        {
            problems.Add(new(CaseProblemCode.EmptyField, path, $"The {Version(path)} puzzle of slot '{slot.Id}' needs a prop text, a question and a reference answer."));
            return;
        }

        var items = puzzle.Items ?? Array.Empty<string>();
        var needsItems = slot.Type is PuzzleType.Sequence or PuzzleType.Match;
        if (slot.Type == PuzzleType.Sequence && !DistinctEntries(items, 2))
        {
            problems.Add(new(CaseProblemCode.PuzzleItems, path, $"The {Version(path)} puzzle of slot '{slot.Id}' is a Sequence puzzle: list at least two distinct, non-empty steps in items, in their correct order."));
        }
        else if (slot.Type == PuzzleType.Match && (items.Count % 2 != 0 || !DistinctEntries(items, 4)))
        {
            var twice = items.Where(i => !Blank(i)).GroupBy(i => i, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1)?.Key;
            problems.Add(new(CaseProblemCode.PuzzleItems, path, $"The {Version(path)} puzzle of slot '{slot.Id}' is a Match puzzle: list at least two pairs, with distinct, non-empty sides."
                + (twice is null ? string.Empty : $" '{twice}' stands there more than once, so nobody can tell which pair is meant: give every entry its own text, which says something only that one pair shares.")));
        }
        else if (!needsItems && items.Count > 0)
        {
            problems.Add(new(CaseProblemCode.PuzzleItems, path, $"The {Version(path)} puzzle of slot '{slot.Id}' is a {slot.Type} puzzle: items and pairs must be empty."));
        }

        var answer = PhraseLeakGuard.Normalise(puzzle.ReferenceAnswer);
        if (answer.Trim().Length == 0)
        {
            return;
        }

        if (PhraseLeakGuard.Normalise(puzzle.PropText).Contains(answer, StringComparison.Ordinal))
        {
            problems.Add(new(CaseProblemCode.AnswerInPropText, path, $"The {Version(path)} puzzle of slot '{slot.Id}' states its reference answer in the prop text. The prop must give material to reason about, not the answer."));
        }

        if (PhraseLeakGuard.Normalise(puzzle.Question).Contains(answer, StringComparison.Ordinal))
        {
            problems.Add(new(CaseProblemCode.AnswerInQuestion, path, $"The {Version(path)} puzzle of slot '{slot.Id}' states its reference answer in the question. Ask for the understanding without giving it."));
        }
    }

    private static bool DistinctEntries(IReadOnlyList<string> items, int minimum) =>
        items.Count >= minimum && !items.Any(Blank) && items.Distinct(StringComparer.Ordinal).Count() == items.Count;

    private static List<(string SlotId, string Text, string Normalised)> ReferenceAnswers(GeneratedCase c)
    {
        var answers = new List<(string, string, string)>();
        foreach (var slot in c.Slots ?? Array.Empty<SlotContent>())
        {
            foreach (var puzzle in new[] { slot?.Original, slot?.Remedial })
            {
                if (slot is not null && puzzle is not null && !Blank(puzzle.ReferenceAnswer))
                {
                    var normalised = PhraseLeakGuard.Normalise(puzzle.ReferenceAnswer);
                    if (normalised.Trim().Length > 0)
                    {
                        answers.Add((slot.SlotId, puzzle.ReferenceAnswer.Trim(), normalised));
                    }
                }

                if (slot is not null && puzzle?.Hand is { TurnAnswer: { } turn } && PhraseLeakGuard.Normalise(turn) is { } said && said.Trim().Length > 0)
                {
                    answers.Add((slot.SlotId, turn.Trim(), said));
                }
            }
        }

        return answers;
    }

    private static string Version(string path) => path.EndsWith(".remedial", StringComparison.Ordinal) ? "remedial" : "original";

    private static bool Blank(string? value) => string.IsNullOrWhiteSpace(value);
}
