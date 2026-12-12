using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Concessionaire.Core.Localization;

namespace Concessionaire.Core.Case;

/// <summary>
/// A set of accepted phrasings for one point of understanding. <see cref="Terms"/> maps a locale code to its terms; an
/// answer in any language hits the group when it holds any term of any locale (see <see cref="AnswerText.Contains"/>).
/// </summary>
public sealed record ConceptGroup(string Id, IReadOnlyDictionary<string, IReadOnlyList<string>> Terms, bool Required = true)
{
    public bool IsHitBy(string normalisedAnswer) =>
        Terms.Values.Any(terms => terms.Any(term => AnswerText.Contains(normalisedAnswer, term)));

    /// <summary>Whether the answer asserts a term, rather than denying it or citing it as a claim (<see cref="AnswerText.Asserts"/>).</summary>
    public bool IsAssertedBy(string normalisedAnswer) =>
        Terms.Values.Any(terms => terms.Any(term => AnswerText.Asserts(normalisedAnswer, term)));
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
/// The accusation check: the explanation is sound when it names the real killer and hits at least
/// <see cref="MinGroups"/> of the key evidence <see cref="Groups"/> of that killer's chain.
/// </summary>
public sealed record AccusationJudge(string KillerId, int MinGroups, IReadOnlyList<ConceptGroup> Groups, AccusationFeedback Feedback);

/// <summary>Everything a <see cref="StaticLearningJudge"/> needs for one case, in every locale.</summary>
public sealed record StaticJudgeContent(IReadOnlyList<SlotJudge> Slots, AccusationJudge Accusation)
{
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

        if (content?.Slots is null || content.Accusation?.Groups is null || content.Accusation.Feedback is null)
        {
            throw new FormatException("The judge file is missing a section.");
        }

        return content;
    }

    /// <summary>
    /// Checks the judge against the cases it judges, one per locale. Every idea needs exactly one slot judge; every
    /// group, feedback and hint needs every shipped locale; hints 1 and 2 must not hold a reference answer; and every
    /// reference answer must itself be judged correct. Returns every problem found.
    /// </summary>
    public IReadOnlyList<string> Validate(IReadOnlyList<GeneratedCase> cases)
    {
        ArgumentNullException.ThrowIfNull(cases);
        var problems = new List<string>();
        var locales = Locales.All.Select(l => l.Code).ToList();

        foreach (var slot in Slots)
        {
            var at = $"slot '{slot?.IdeaId}'";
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

        CheckAccusation(cases, locales, problems);
        foreach (var c in cases)
        {
            CheckCase(c, problems);
        }

        return problems;
    }

    internal SlotJudge? For(string ideaId) => Slots.FirstOrDefault(s => s.IdeaId == ideaId);

    private void CheckAccusation(IReadOnlyList<GeneratedCase> cases, List<string> locales, List<string> problems)
    {
        var a = Accusation;
        if (a.MinGroups < 1 || a.MinGroups > a.Groups.Count)
        {
            problems.Add($"accusation: minGroups must be between 1 and {a.Groups.Count}, not {a.MinGroups}.");
        }

        CheckGroups(a.Groups, "accusation group", locales, problems);
        CheckText(a.Feedback.Solved, "accusation feedback.solved", locales, problems);
        CheckText(a.Feedback.WeakReasoning, "accusation feedback.weakReasoning", locales, problems);
        CheckText(a.Feedback.WrongSuspect, "accusation feedback.wrongSuspect", locales, problems);
        foreach (var c in cases.Where(c => c.KillerId != a.KillerId))
        {
            problems.Add($"accusation: judges killer '{a.KillerId}', but the {c.Locale} case's killer is '{c.KillerId}'.");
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

        foreach (var slot in c.Slots)
        {
            if (For(slot.IdeaId) is not { Groups: not null, Hints: not null } judge)
            {
                continue;
            }

            foreach (var (name, puzzle) in new[] { ("original", slot.Original), ("remedial", slot.Remedial) })
            {
                var answer = AnswerText.Normalise(puzzle.ReferenceAnswer);
                if (StaticLearningJudge.Classify(judge, puzzle, puzzle.ReferenceAnswer) != VerdictKind.Correct)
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
