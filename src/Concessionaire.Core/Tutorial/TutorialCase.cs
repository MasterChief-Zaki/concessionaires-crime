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
/// The fixed, hand-made tutorial case on game development, played with no model: authored puzzles in each locale, a
/// <see cref="StaticLearningJudge"/>, and both suspects as scripted NPCs. Paths are relative to the game's content
/// folder (<c>res://content/</c>).
/// </summary>
public sealed class TutorialCase
{
    public const string TemplatePath = "investigation/case_template.json";
    public const string JudgePath = "tutorial/tutorial_judge.json";
    public const string TextPath = "tutorial/tutorial_text.json";

    private TutorialCase(GeneratedCase c, CaseTemplate template, StaticJudgeContent judge, LineTable text, CompiledCase compiled)
    {
        Case = c;
        Template = template;
        JudgeContent = judge;
        Judge = new StaticLearningJudge(judge);
        Text = text;
        Compiled = compiled;
    }

    public GeneratedCase Case { get; }

    public CaseTemplate Template { get; }

    public StaticJudgeContent JudgeContent { get; }

    public ILearningJudge Judge { get; }

    /// <summary>The tutorial's own lines (menus, evidence, names) in every locale, over the game's strings.</summary>
    public LineTable Text { get; }

    public CompiledCase Compiled { get; }

    /// <summary>The case file for a locale; unknown locales resolve to a shipped one.</summary>
    public static string CasePath(string locale) => $"tutorial/tutorial_case.{Locales.Resolve(locale).Code}.json";

    /// <summary>The scripted menu of a witness or suspect in the tutorial.</summary>
    public static string DialoguePath(string npcId) => $"tutorial/npcs/{npcId}.json";

    /// <summary>The line ID of an NPC's display name in <see cref="Text"/>.</summary>
    public static string NameId(string npcId) => $"tut.name.{npcId}";

    /// <summary>
    /// Loads, validates and compiles the tutorial in <paramref name="locale"/>. <paramref name="read"/> returns the text
    /// of a content file by its path relative to the content folder. <paramref name="investigatorName"/> replaces the
    /// case's default name when given. Throws <see cref="CaseGenerationException"/> listing every problem when the
    /// content does not hold together.
    /// </summary>
    public static TutorialCase Load(Func<string, string> read, string locale, ILineText strings, string? investigatorName = null)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(strings);
        var template = CaseJson.DeserializeTemplate(read(TemplatePath));
        var c = CaseJson.DeserializeCase(read(CasePath(locale)));
        if (!string.IsNullOrWhiteSpace(investigatorName))
        {
            c = c with { InvestigatorName = investigatorName.Trim() };
        }

        var judge = StaticJudgeContent.Parse(read(JudgePath));
        var text = LineTable.Parse(read(TextPath), strings);
        var testimony = template.StaticNpcs.ToDictionary(n => n.NpcId, n => StaticDialogueLoader.Parse(read(DialoguePath(n.NpcId))), StringComparer.Ordinal);
        var suspects = template.Agents.ToDictionary(id => id, id => StaticDialogueLoader.Parse(read(DialoguePath(id))), StringComparer.Ordinal);

        var problems = new List<string>();
        problems.AddRange(CaseValidator.Validate(c, template).Select(p => $"{p.Path}: {p.Message}"));
        problems.AddRange(judge.Validate([c]));
        problems.AddRange(text.Validate(RequiredLines(template, c, testimony.Values.Concat(suspects.Values))));
        if (problems.Count > 0)
        {
            throw new CaseGenerationException("The tutorial case does not hold together.", problems);
        }

        var compiled = CaseCompiler.CompileOffline(c, template, testimony, suspects, text);
        return new TutorialCase(c, template, judge, text, compiled);
    }

    /// <summary>Starts the offline investigation: no model is held or called.</summary>
    public InvestigationSession StartSession(ManualClock clock, Action<string>? log = null) =>
        InvestigationSession.Offline(Case, Template, Compiled, Judge, clock, log);

    /// <summary>Continues a saved tutorial offline: no model is held or called, and loading raises no events.</summary>
    public InvestigationSession ResumeSession(ManualClock clock, InvestigationProgress progress, Action<string>? log = null, string? locale = null) =>
        InvestigationSession.ResumeOffline(Case, Template, Compiled, Judge, clock, progress, log, locale);

    /// <summary>An NPC's display name in <paramref name="locale"/>.</summary>
    public string DisplayName(string npcId, string locale) => Text.Resolve(NameId(npcId), locale);

    private static IEnumerable<string> RequiredLines(CaseTemplate template, GeneratedCase c, IEnumerable<StaticNpcDef> menus)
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

        if (template.Evidence.TryGetValue(c.KillerId, out var pieces))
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
