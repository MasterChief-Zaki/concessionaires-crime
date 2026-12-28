using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Dialogue;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Save;

namespace Concessionaire.Core.Tutorial;

/// <summary>
/// A fixed, hand-made offline case from the Tutorial picker (<see cref="OfflineCaseIndex"/>), played with no model:
/// authored puzzles in each locale, a <see cref="StaticLearningJudge"/>, and both suspects as scripted NPCs. Either
/// suspect the case lists may be the killer: the content holds a chain, an accusation judge and menu lines for each,
/// and the killer of a run is chosen when it starts (<see cref="ChooseKiller"/>) and saved with it.
/// </summary>
public sealed class TutorialCase
{
    private TutorialCase(
        OfflineCaseInfo info, GeneratedCase c, CaseTemplate template, StaticJudgeContent judge, LineTable text, CompiledCase compiled, IReadOnlyList<string> killers)
    {
        Info = info;
        Case = c;
        Template = template;
        JudgeContent = judge;
        Judge = new StaticLearningJudge(judge);
        Text = text;
        Compiled = compiled;
        Killers = killers;
    }

    /// <summary>Which offline case this is.</summary>
    public OfflineCaseInfo Info { get; }

    /// <summary>The case as played: its <see cref="GeneratedCase.KillerId"/> is this run's killer.</summary>
    public GeneratedCase Case { get; }

    public CaseTemplate Template { get; }

    public StaticJudgeContent JudgeContent { get; }

    public StaticLearningJudge Judge { get; }

    /// <summary>The case's own lines (menus, evidence, names) in every locale, over the game's strings.</summary>
    public LineTable Text { get; }

    public CompiledCase Compiled { get; }

    /// <summary>Who may be the killer in this case.</summary>
    public IReadOnlyList<string> Killers { get; }

    /// <summary>The line ID of an NPC's display name in <see cref="Text"/>.</summary>
    public static string NameId(string npcId) => $"tut.name.{npcId}";

    /// <summary>A killer for a new run of <paramref name="info"/>, picked with <paramref name="random"/> among its killers.</summary>
    public static string ChooseKiller(OfflineCaseInfo info, CaseTemplate template, Random random)
    {
        ArgumentNullException.ThrowIfNull(random);
        var killers = KillersOf(info, template);
        return killers[random.Next(killers.Count)];
    }

    /// <summary>
    /// Loads, validates and compiles <paramref name="info"/> in <paramref name="locale"/>, with <paramref name="killerId"/>
    /// as the killer. <paramref name="read"/> returns the text of a content file by its path relative to the content
    /// folder. <paramref name="investigatorName"/> replaces the case's default name when given. Every killer the case
    /// lists is checked, not only this run's, so a broken variant is caught whichever is drawn. Throws
    /// <see cref="CaseGenerationException"/> listing every problem when the content does not hold together, and
    /// <see cref="ArgumentException"/> when <paramref name="killerId"/> is not one of the case's killers.
    /// </summary>
    public static TutorialCase Load(
        Func<string, string> read, OfflineCaseInfo info, string locale, ILineText strings, string killerId, string? investigatorName = null)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(strings);
        var template = CaseJson.DeserializeTemplate(read(info.Template));
        var killers = KillersOf(info, template);
        if (!killers.Contains(killerId, StringComparer.Ordinal))
        {
            throw new ArgumentException($"'{killerId}' is not a killer of the {info.Id} case; it has {string.Join(", ", killers)}.", nameof(killerId));
        }

        var shipped = CaseJson.DeserializeCase(read(info.CasePath(locale))) with { Field = info.Field };
        if (info.Hands is not null)
        {
            shipped = AuthoredHands.Attach(shipped, read(info.Hands));
        }

        if (!string.IsNullOrWhiteSpace(investigatorName))
        {
            shipped = shipped with { InvestigatorName = investigatorName.Trim() };
        }

        var judge = StaticJudgeContent.Parse(read(info.Judge));
        var text = LineTable.Parse(read(info.Text), strings);
        var testimony = template.StaticNpcs.ToDictionary(n => n.NpcId, n => StaticDialogueLoader.Parse(read(info.DialoguePath(n.NpcId))), StringComparer.Ordinal);
        var suspects = template.Agents.ToDictionary(id => id, id => StaticDialogueLoader.Parse(read(info.DialoguePath(id))), StringComparer.Ordinal);
        var menus = testimony.Values.Concat(suspects.Values).ToList();

        var problems = new List<string>();
        var variants = killers.Select(k => shipped with { KillerId = k }).ToList();
        foreach (var variant in variants)
        {
            problems.AddRange(CaseValidator.Validate(variant, template).Select(p => $"{variant.KillerId} run, {p.Path}: {p.Message}"));
        }

        if (shipped.Slots.Any(s => new[] { s.Original.Hand, s.Remedial.Hand }.Any(h => h?.Mechanic == HandMechanics.Arm.Id))
            && PuzzleTryOut.Load(info, read).OfType<LeverModel>().Any())
        {
            problems.Add("The Long Arm cannot be in a case that has the lever's paper.");
        }

        problems.AddRange(judge.Validate([shipped], killers, template));
        problems.AddRange(text.Validate(killers.SelectMany(k => RequiredLines(template, k, menus))));
        problems.AddRange(WitnessLeaks(shipped, menus, text));

        CompiledCase? compiled = null;
        foreach (var variant in variants)
        {
            try
            {
                var built = CaseCompiler.CompileOffline(variant, template, testimony, suspects, text);
                if (variant.KillerId == killerId)
                {
                    compiled = built;
                }
            }
            catch (CaseGenerationException exception)
            {
                problems.AddRange(exception.Problems.Select(p => $"{variant.KillerId} run: {p}"));
            }
        }

        if (problems.Count > 0 || compiled is null)
        {
            throw new CaseGenerationException($"The {info.Id} case does not hold together.", problems);
        }

        var c = variants.Single(v => v.KillerId == killerId);
        return new TutorialCase(info, c, template, judge, text, compiled, killers);
    }

    /// <summary>
    /// The scripted lines (questions and answers of every witness and suspect, in every locale) that would give a
    /// puzzle away by holding a slot's reference answer, original or remedial. A player must not be able to pass a
    /// puzzle by repeating what someone said.
    /// </summary>
    public static IReadOnlyList<string> WitnessLeaks(GeneratedCase c, IEnumerable<StaticNpcDef> menus, ILineText text)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(menus);
        ArgumentNullException.ThrowIfNull(text);
        var problems = new List<string>();
        var ids = menus
            .SelectMany(m => m.Questions.SelectMany(q => q.Answers.Select(a => a.AnswerId).Prepend(q.Id)))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        foreach (var id in ids)
        {
            foreach (var locale in Locales.All)
            {
                var line = text.Resolve(id, locale.Code);
                var spoken = AnswerText.Normalise(line);
                foreach (var slot in c.Slots)
                {
                    foreach (var answer in new[] { slot.Original, slot.Remedial }.SelectMany(p => new[] { p.ReferenceAnswer, p.Hand?.TurnAnswer }).OfType<string>())
                    {
                        var reference = AnswerText.Normalise(answer);
                        if (reference.Trim().Length > 0 && spoken.Contains(reference, StringComparison.Ordinal))
                        {
                            problems.Add($"Line '{id}' ({locale.Code}) holds the reference answer of {slot.SlotId}.");
                        }
                    }
                }
            }
        }

        return problems.Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>Starts the offline investigation, on <paramref name="placed"/> when the puzzles lie elsewhere than in <see cref="Template"/>: no model is held or called.</summary>
    public InvestigationSession StartSession(ManualClock clock, Action<string>? log = null, CaseTemplate? placed = null) =>
        InvestigationSession.Offline(Case, placed ?? Template, Compiled, Judge, clock, log);

    /// <summary>Continues a saved case offline: no model is held or called, and loading raises no events.</summary>
    public InvestigationSession ResumeSession(
        ManualClock clock, InvestigationProgress progress, Action<string>? log = null, string? locale = null, CaseTemplate? placed = null) =>
        InvestigationSession.ResumeOffline(Case, placed ?? Template, Compiled, Judge, clock, progress, log, locale);

    /// <summary>An NPC's display name in <paramref name="locale"/>.</summary>
    public string DisplayName(string npcId, string locale) => Text.Resolve(NameId(npcId), locale);

    private static IReadOnlyList<string> KillersOf(OfflineCaseInfo info, CaseTemplate template)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(template);
        var killers = info.Killers.Count > 0 ? info.Killers : template.Agents;
        var unknown = killers.Where(k => !template.Agents.Contains(k, StringComparer.Ordinal)).ToList();
        if (unknown.Count > 0 || killers.Count == 0)
        {
            throw new CaseGenerationException(
                $"The {info.Id} case names killers who are not suspects.", unknown.Select(k => $"'{k}' is not a suspect of the template.").ToList());
        }

        return killers;
    }

    /// <summary>Every line the case must author itself: each menu's questions and answers, the chain, and the names.</summary>
    private static IEnumerable<string> RequiredLines(CaseTemplate template, string killerId, IEnumerable<StaticNpcDef> menus)
    {
        foreach (var menu in menus)
        {
            foreach (var question in menu.Questions)
            {
                yield return question.Id;
                foreach (var answer in question.Answers)
                {
                    yield return answer.AnswerId;
                }
            }
        }

        if (template.Evidence.TryGetValue(killerId, out var pieces))
        {
            foreach (var piece in pieces)
            {
                yield return piece.TextKey;
            }
        }

        foreach (var id in template.Agents.Concat(template.StaticNpcs.Select(n => n.NpcId)))
        {
            yield return NameId(id);
        }
    }
}
