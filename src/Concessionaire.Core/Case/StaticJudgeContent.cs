using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Concessionaire.Core.Localization;

namespace Concessionaire.Core.Case;

/// <summary>
/// A set of accepted phrasings for one point of understanding. <see cref="Terms"/> maps a locale code to its terms; an
/// answer hits the group when it holds any term of any locale that applies to it (see <see cref="FoldedAnswer"/> and
/// <see cref="AnswerText.Contains"/>).
/// </summary>
public sealed record ConceptGroup(string Id, IReadOnlyDictionary<string, IReadOnlyList<string>> Terms, bool Required = true)
{
    /// <summary>
    /// For an accusation group: the evidence ids it speaks of. The group counts only once the player has revealed one
    /// of them, so naming a clue the player never found earns nothing. Empty: the group always counts.
    /// </summary>
    public IReadOnlyList<string> Evidence { get; init; } = [];

    public bool IsHitBy(FoldedAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return Terms.Any(terms => answer.Takes(terms.Key) && terms.Value.Any(term => AnswerText.Contains(answer.Text, term)));
    }

    /// <summary>Whether the answer asserts a term, rather than denying it or citing it as a claim (<see cref="AnswerText.Asserts"/>).</summary>
    public bool IsAssertedBy(FoldedAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return Terms.Any(terms => answer.Takes(terms.Key) && terms.Value.Any(term => AnswerText.Asserts(answer, term, terms.Key)));
    }
}

/// <summary>Feedback for each verdict kind, each a map from locale code to text.</summary>
public sealed record SlotFeedback(
    IReadOnlyDictionary<string, string> Correct,
    IReadOnlyDictionary<string, string> Partial,
    IReadOnlyDictionary<string, string> Misconception);

/// <summary>
/// How one idea's answers are judged. <see cref="Hints"/> holds levels 1 to 3 in order: a nudge, a pointed hint and a
/// near-explanation; only level 3 may come close to the answer.
/// </summary>
public sealed record SlotJudge(
    string IdeaId,
    IReadOnlyList<ConceptGroup> Groups,
    IReadOnlyList<ConceptGroup> Misconceptions,
    SlotFeedback Feedback,
    IReadOnlyList<IReadOnlyDictionary<string, string>> Hints);

public sealed record AccusationFeedback(
    IReadOnlyDictionary<string, string> Solved,
    IReadOnlyDictionary<string, string> WeakReasoning,
    IReadOnlyDictionary<string, string> WrongSuspect);

/// <summary>
/// The accusation check for one killer: the explanation is sound when it names that killer and hits at least
/// <see cref="MinGroups"/> of the key evidence <see cref="Groups"/> of their chain, counting only groups whose
/// evidence the player has revealed (<see cref="ConceptGroup.Evidence"/>).
/// </summary>
public sealed record AccusationJudge(string KillerId, int MinGroups, IReadOnlyList<ConceptGroup> Groups, AccusationFeedback Feedback)
{
    /// <summary>The groups that count once <paramref name="revealedEvidenceIds"/> have been found.</summary>
    public IEnumerable<ConceptGroup> Counting(IReadOnlyCollection<string> revealedEvidenceIds)
    {
        ArgumentNullException.ThrowIfNull(revealedEvidenceIds);
        return Groups.Where(g => g.Evidence.Count == 0 || g.Evidence.Any(id => revealedEvidenceIds.Contains(id, StringComparer.Ordinal)));
    }
}

/// <summary>
/// Everything a <see cref="StaticLearningJudge"/> needs for one case, in every locale: a judge for each idea, and an
/// accusation judge for each killer the case can have (an offline case may be played with either suspect as killer).
/// </summary>
public sealed record StaticJudgeContent(IReadOnlyList<SlotJudge> Slots, IReadOnlyList<AccusationJudge> Accusations)
{
    /// <summary>How the answer to a hand's turn is judged, for the ideas whose puzzle has one: another question, other words.</summary>
    public IReadOnlyList<SlotJudge> Hands { get; init; } = [];

    /// <summary>The judge of <paramref name="ideaId"/> while its hand is in play.</summary>
    public SlotJudge? ForHand(string ideaId) => Hands.FirstOrDefault(s => s.IdeaId == ideaId);

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Parses the judge file. Throws <see cref="FormatException"/> when a section is missing.</summary>
    public static StaticJudgeContent Parse(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        StaticJudgeContent? content;
        try
        {
            content = JsonSerializer.Deserialize<StaticJudgeContent>(json, Options);
        }
        catch (JsonException exception)
        {
            throw new FormatException($"The judge file is not valid: {exception.Message}", exception);
        }

        if (content?.Slots is null || content.Accusations is null || content.Accusations.Count == 0
            || content.Accusations.Any(a => a?.Groups is null || a.Feedback is null || a.Groups.Any(g => g?.Evidence is null)))
        {
            throw new FormatException("The judge file is missing a section.");
        }

        return content;
    }

    /// <summary>The accusation judge for <paramref name="killerId"/>, or null when the case has none for them.</summary>
    public AccusationJudge? AccusationFor(string killerId) => Accusations.FirstOrDefault(a => a.KillerId == killerId);

    /// <summary>
    /// Checks the judge against the cases it judges, one per locale. Every idea needs exactly one slot judge; every
    /// group, feedback and hint needs every shipped locale; hints 1 and 2 must not hold a reference answer; and every
    /// reference answer must itself be judged correct. There must be exactly one accusation judge for each of
    /// <paramref name="killers"/> (by default, the cases' killers), and when <paramref name="template"/> is given every
    /// accusation group must name evidence of its killer's chain. Returns every problem found.
    /// </summary>
    public IReadOnlyList<string> Validate(
        IReadOnlyList<GeneratedCase> cases, IReadOnlyCollection<string>? killers = null, CaseTemplate? template = null)
    {
        ArgumentNullException.ThrowIfNull(cases);
        var problems = new List<string>();
        var locales = Locales.All.Select(l => l.Code).ToList();

        foreach (var slot in Slots.Concat(Hands ?? []))
        {
            var at = $"{(Hands?.Contains(slot) == true ? "hand" : "slot")} '{slot?.IdeaId}'";
            if (slot is null || string.IsNullOrWhiteSpace(slot.IdeaId) || slot.Groups is null || slot.Misconceptions is null
                || slot.Feedback is null || slot.Hints is null)
            {
                problems.Add($"{at}: a slot judge needs an idea id, groups, misconceptions, feedback and hints.");
                continue;
            }

            if (slot.Groups.Count == 0 || !slot.Groups.Any(g => g.Required))
            {
                problems.Add($"{at}: needs at least one required group.");
            }

            CheckGroups(slot.Groups, $"{at} group", locales, problems);
            CheckGroups(slot.Misconceptions, $"{at} misconception", locales, problems);
            CheckText(slot.Feedback.Correct, $"{at} feedback.correct", locales, problems);
            CheckText(slot.Feedback.Partial, $"{at} feedback.partial", locales, problems);
            CheckText(slot.Feedback.Misconception, $"{at} feedback.misconception", locales, problems);
            if (slot.Hints.Count != SlotProgress.MaxHintLevel)
            {
                problems.Add($"{at}: needs exactly {SlotProgress.MaxHintLevel} hint levels, not {slot.Hints.Count}.");
            }

            for (var i = 0; i < slot.Hints.Count; i++)
            {
                CheckText(slot.Hints[i], $"{at} hint {i + 1}", locales, problems);
            }
        }

        CheckAccusations(killers ?? cases.Select(c => c.KillerId).Distinct(StringComparer.Ordinal).ToList(), template, locales, problems);
        foreach (var c in cases)
        {
            CheckCase(c, problems);
        }

        return problems;
    }

    internal SlotJudge? For(string ideaId) => Slots.FirstOrDefault(s => s.IdeaId == ideaId);

    private void CheckAccusations(IReadOnlyCollection<string> killers, CaseTemplate? template, List<string> locales, List<string> problems)
    {
        foreach (var killer in killers)
        {
            var count = Accusations.Count(a => a.KillerId == killer);
            if (count != 1)
            {
                problems.Add($"accusation: killer '{killer}' needs exactly one accusation judge, not {count}.");
            }
        }

        foreach (var a in Accusations)
        {
            var at = $"accusation '{a.KillerId}'";
            if (!killers.Contains(a.KillerId, StringComparer.Ordinal))
            {
                problems.Add($"{at}: '{a.KillerId}' is not a killer this case can have.");
            }

            if (a.MinGroups < 1 || a.MinGroups > a.Groups.Count)
            {
                problems.Add($"{at}: minGroups must be between 1 and {a.Groups.Count}, not {a.MinGroups}.");
            }

            CheckGroups(a.Groups, $"{at} group", locales, problems);
            CheckText(a.Feedback.Solved, $"{at} feedback.solved", locales, problems);
            CheckText(a.Feedback.WeakReasoning, $"{at} feedback.weakReasoning", locales, problems);
            CheckText(a.Feedback.WrongSuspect, $"{at} feedback.wrongSuspect", locales, problems);
            if (template is null)
            {
                continue;
            }

            var chain = template.Evidence.TryGetValue(a.KillerId, out var pieces)
                ? pieces.Select(p => p.Id).ToHashSet(StringComparer.Ordinal)
                : [];
            chain.UnionWith(template.SceneEvidenceFor(a.KillerId).Select(p => p.Id));
            foreach (var group in a.Groups.Where(g => g is not null))
            {
                if (group.Evidence.Count == 0)
                {
                    problems.Add($"{at} group '{group.Id}': names no evidence, so it would count before anything is found.");
                }

                foreach (var id in group.Evidence.Where(id => !chain.Contains(id)))
                {
                    problems.Add($"{at} group '{group.Id}': '{id}' is not evidence in the {a.KillerId} run.");
                }
            }
        }
    }

    private void CheckCase(GeneratedCase c, List<string> problems)
    {
        foreach (var idea in c.Ideas)
        {
            var count = Slots.Count(s => s?.IdeaId == idea.Id);
            if (count != 1)
            {
                problems.Add($"{c.Locale}: idea '{idea.Id}' needs exactly one slot judge, not {count}.");
            }
        }

        foreach (var slot in c.Slots.Where(s => (s.Original.Hand ?? s.Remedial.Hand) is not null && ForHand(s.IdeaId) is null))
        {
            problems.Add($"{c.Locale}: the hand of {slot.SlotId} has no judge of its own.");
        }

        foreach (var slot in c.Slots)
        {
            if (For(slot.IdeaId) is not { Groups: not null, Hints: not null } judge)
            {
                continue;
            }

            foreach (var (name, puzzle) in new[] { ("original", slot.Original), ("remedial", slot.Remedial) })
            {
                var answer = AnswerText.Normalise(puzzle.ReferenceAnswer);
                if (StaticLearningJudge.Classify(judge, puzzle, puzzle.ReferenceAnswer, c.Locale) != VerdictKind.Correct)
                {
                    problems.Add($"{c.Locale} {slot.SlotId} {name}: the reference answer is not judged correct; widen the groups.");
                }

                for (var level = 0; level < Math.Min(2, judge.Hints.Count); level++)
                {
                    if (judge.Hints[level] is { } hints && hints.TryGetValue(c.Locale, out var hint) && hint is not null
                        && AnswerText.Normalise(hint).Contains(answer, StringComparison.Ordinal))
                    {
                        problems.Add($"{c.Locale} {slot.SlotId}: hint {level + 1} gives the {name} reference answer.");
                    }
                }

                if (puzzle.Hand is { } hand && ForHand(slot.IdeaId) is { Groups: not null } turn
                    && StaticLearningJudge.Classify(turn, puzzle with { Question = hand.Turn }, hand.TurnAnswer, c.Locale) != VerdictKind.Correct)
                {
                    problems.Add($"{c.Locale} {slot.SlotId} {name}: the answer to the hand's turn is not judged correct; widen the groups.");
                }
            }
        }
    }

    private static void CheckGroups(IReadOnlyList<ConceptGroup>? groups, string at, List<string> locales, List<string> problems)
    {
        foreach (var group in groups ?? Array.Empty<ConceptGroup>())
        {
            if (group?.Terms is null || string.IsNullOrWhiteSpace(group.Id))
            {
                problems.Add($"{at}: a group needs an id and terms.");
                continue;
            }

            foreach (var locale in locales)
            {
                if (!group.Terms.TryGetValue(locale, out var terms) || terms is null || terms.Count == 0
                    || terms.Any(t => string.IsNullOrWhiteSpace(t) || AnswerText.Normalise(t.Replace('+', ' ').TrimStart('=')).Trim().Length == 0))
                {
                    problems.Add($"{at} '{group.Id}': needs non-empty terms in {locale}.");
                }
            }
        }
    }

    private static void CheckText(IReadOnlyDictionary<string, string>? text, string at, List<string> locales, List<string> problems)
    {
        foreach (var locale in locales)
        {
            if (text is null || !text.TryGetValue(locale, out var value) || string.IsNullOrWhiteSpace(value))
            {
                problems.Add($"{at}: needs text in {locale}.");
            }
        }
    }
}
