using System.IO;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Tutorial;

namespace Concessionaire.Core.Tests.Tutorial;

/// <summary>The shipped offline cases, read from the repository's content folder, with placeholder game strings.</summary>
public static class TutorialContent
{
    public static OfflineCaseIndex Index => OfflineCaseIndex.Parse(Read(OfflineCaseIndex.Path));

    /// <summary>The Game Development case: the one <c>--tutorial</c> starts.</summary>
    public static OfflineCaseInfo GameDevelopment => Index.Find(OfflineCaseIndex.DefaultId)!;

    public static string Read(string path) => File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", path));

    public static TutorialCase Load(string locale, string killer = "samir", string? investigatorName = null) =>
        TutorialCase.Load(Read, GameDevelopment, locale, new Placeholders(), killer, investigatorName);

    private sealed class Placeholders : ILineText
    {
        public string Resolve(string lineId, string locale) => $"[PLACEHOLDER {lineId}]";
    }
}
