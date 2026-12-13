using System.IO;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Tutorial;

namespace Concessionaire.Core.Tests.Tutorial;

/// <summary>The shipped offline cases, read from the repository's content folder, with placeholder game strings.</summary>
public static class TutorialContent
{
    /// <summary>The Simple Machines case.</summary>
    public const string SimpleMachinesId = "simple-machines";

    /// <summary>Every shipped offline case, by id.</summary>
    public static readonly string[] CaseIds = [OfflineCaseIndex.DefaultId, SimpleMachinesId];

    public static OfflineCaseIndex Index => OfflineCaseIndex.Parse(Read(OfflineCaseIndex.Path));

    /// <summary>The Game Development case: the one <c>--tutorial</c> starts.</summary>
    public static OfflineCaseInfo GameDevelopment => Index.Find(OfflineCaseIndex.DefaultId)!;

    public static string Read(string path) => File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", path));

    public static TutorialCase Load(string locale, string killer = "samir", string? investigatorName = null) =>
        TutorialCase.Load(Read, GameDevelopment, locale, new Placeholders(), killer, investigatorName);

    /// <summary>The offline case <paramref name="caseId"/> in <paramref name="locale"/>, with <paramref name="killer"/> as the killer.</summary>
    public static TutorialCase LoadCase(string caseId, string locale, string killer = "samir") =>
        TutorialCase.Load(Read, Index.Find(caseId)!, locale, new Placeholders(), killer);

    /// <summary>The prefix of a case's own menu line IDs.</summary>
    public static string LinePrefix(string caseId) => caseId == OfflineCaseIndex.DefaultId ? "tut." : "sm.";

    private sealed class Placeholders : ILineText
    {
        public string Resolve(string lineId, string locale) => $"[PLACEHOLDER {lineId}]";
    }
}
