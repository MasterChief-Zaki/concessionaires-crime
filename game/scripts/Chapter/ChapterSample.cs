using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Save;
using Concessionaire.Game.Core;
using Godot;

namespace Concessionaire.Game.Chapter;

/// <summary>
/// TEST TOOL, debug builds only: a closed case to open the chapter with, without playing one. <c>--chapter=samir</c> or
/// <c>gamal</c> starts <c>res://scenes/chapter.tscn</c> by itself; behind the name, separated by commas, may stand
/// <c>weak</c> (the reasons were thin), <c>missed</c> (no proof was found; otherwise all but one), <c>long</c> (a long name),
/// <c>case=ar_EG</c> (the language the case was written in) and <c>id=simple-machines</c> (which offline case).
/// Nothing is saved, and at the end it goes to the menu.
/// </summary>
internal sealed record ChapterSample(string Killer)
{
    public const string Option = "--chapter=";

    public string CaseId { get; init; } = "game-development";

    public bool Weak { get; init; }

    public bool Missed { get; init; }

    public bool LongName { get; init; }

    public string? CaseLocale { get; init; }

    /// <summary>What the command line asks for, or null.</summary>
    public static ChapterSample? FromArguments()
    {
        var option = OS.IsDebugBuild() ? OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(Option, StringComparison.Ordinal)) : null;
        if (option is null)
        {
            return null;
        }

        var words = option[Option.Length..].Split(',');
        return new ChapterSample(words[0])
        {
            Weak = words.Contains("weak"),
            Missed = words.Contains("missed"),
            LongName = words.Contains("long"),
            CaseLocale = After("case="),
            CaseId = After("id=") ?? "game-development",
        };

        string? After(string name) => words.FirstOrDefault(w => w.StartsWith(name, StringComparison.Ordinal))?[name.Length..];
    }

    /// <summary>The case, in the language it was written in or in <paramref name="locale"/>.</summary>
    public ClosedCase Closed(string locale)
    {
        locale = CaseLocale ?? locale;
        var offline = TutorialCaseLoader.Load(CaseId, Killer, locale);
        var c = offline.Case;
        IReadOnlyList<EvidenceEntry> chain =
        [
            .. offline.Template.Evidence[Killer].Where(p => p.Implicates == Killer).Zip(offline.Template.Slots, (p, slot) =>
                new EvidenceEntry(p.Id, TranslationServer.Translate(p.TextKey), Killer, null, slot.Id)),
        ];
        var found = c.Ideas.Take(5).ToList();
        return new ClosedCase
        {
            Mode = SaveMode.Tutorial,
            OfflineCaseId = CaseId,
            CaseHash = string.Empty,
            Debrief = new DebriefData(
                !Weak, Killer, Killer, offline.Judge.AccusationFeedback(Killer, true, !Weak, locale), chain, found, [.. c.Ideas.Skip(5).Select(i => i.Id)])
            {
                UnsolvedIdeas = [.. c.Ideas.Skip(5)],
            },
            Names = offline.Template.Agents.ToDictionary(id => id, InvestigationCast.NameKey),
            FoundFacts = Missed ? [] : [.. chain.Take(3).Select(p => p.FactId)],
            Slots = offline.Template.Slots,
            Topic = c.Topic,
            InvestigatorName = LongName ? "Abdel-Rahman Fakhr el-Din Shawarbi-Montgomery" : c.InvestigatorName,
            CaseLocale = locale,
        };
    }
}
