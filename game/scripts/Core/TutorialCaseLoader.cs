using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Tutorial;
using Concessionaire.Game.Prologue;
using Godot;

namespace Concessionaire.Game.Core;

/// <summary>
/// Loads the offline cases of the Tutorial picker from <c>res://content/</c>: the index
/// (<see cref="OfflineCaseIndex"/>) and, in the player's language, a case. They need no model, network or key: start
/// play with <see cref="TutorialCase.StartSession"/>.
/// </summary>
public static class TutorialCaseLoader
{
    public const string ContentRoot = "res://content/";

    private static OfflineCaseIndex? _index;

    /// <summary>For the test drives: the sample hands the next cases get, written as for <c>--hand-sample</c> and in its place.</summary>
    internal static string? Sample { get; set; }

    /// <summary>The offline cases, read once. Throws if the index is missing or does not hold together.</summary>
    public static OfflineCaseIndex Index => _index ??= OfflineCaseIndex.Parse(Read(OfflineCaseIndex.Path));

    /// <summary>The case <paramref name="caseId"/> of the index; throws <see cref="InvalidOperationException"/> if it lists none.</summary>
    public static OfflineCaseInfo Info(string caseId) =>
        Index.Find(caseId) ?? throw new InvalidOperationException($"There is no offline case '{caseId}'.");

    public static IReadOnlyList<PuzzleTryOut> TryOuts(string? caseId)
    {
        if (caseId is null)
        {
            return [];
        }

        try
        {
            return PuzzleTryOut.Load(Info(caseId), Read);
        }
        catch (Exception exception) when (exception is FormatException or InvalidOperationException)
        {
            GD.PushWarning($"Skipping optional try-outs: {exception.Message}");
            return [];
        }
    }

    /// <summary>The topic of <paramref name="caseId"/> and the investigator's name in <paramref name="locale"/>, to name the case without loading all of it.</summary>
    public static (string Topic, string InvestigatorName) TitleOf(string caseId, string locale)
    {
        var c = CaseJson.DeserializeCase(Read(Info(caseId).CasePath(locale)));
        return (c.Topic, c.InvestigatorName);
    }

    /// <summary>A killer for a new run of <paramref name="info"/>, drawn at random among its suspects.</summary>
    public static string ChooseKiller(OfflineCaseInfo info) =>
        TutorialCase.ChooseKiller(info, CaseJson.DeserializeTemplate(Read(info.Template)), new Random());

    /// <summary>
    /// The case <paramref name="caseId"/> in <paramref name="locale"/> (the current translation locale when null), with
    /// <paramref name="killerId"/> as the killer and the player's <paramref name="investigatorName"/> when given.
    /// Throws if the content is missing or does not hold together.
    /// </summary>
    public static TutorialCase Load(string caseId, string killerId, string? locale = null, string? investigatorName = null)
    {
        var (info, read) = WithSample(Info(caseId));
        return TutorialCase.Load(read, info, locale ?? TranslationServer.GetLocale(), new GodotLineText(), killerId, investigatorName);
    }

    /// <summary>
    /// TEST TOOL, debug builds only: <c>--hand-sample=ID</c> or <c>ID:SLOT</c>, or several with commas between, lays that hand puzzle into the case (<see cref="HandSample"/>).
    /// </summary>
    private static (OfflineCaseInfo Info, Func<string, string> Read) WithSample(OfflineCaseInfo info)
    {
        const string flag = "--hand-sample=";
        var sample = Sample ?? OS.GetCmdlineUserArgs().LastOrDefault(a => a.StartsWith(flag, StringComparison.Ordinal))?[flag.Length..];
        return sample is null || !OS.IsDebugBuild() ? (info, Read) : HandSample.Lay(info, Read, sample);
    }

    /// <summary>The case file of <paramref name="tutorial"/> in its language, as a Godot path: what a save points to.</summary>
    public static string CaseFile(TutorialCase tutorial) => ContentRoot + tutorial.Info.CasePath(tutorial.Case.Locale);

    /// <summary>Whether every case the index lists can be read: what the picker shows.</summary>
    public static bool TryIndex(out OfflineCaseIndex? index, out string? problem)
    {
        try
        {
            index = Index;
            problem = null;
            return index.Cases.Any();
        }
        catch (Exception exception) when (exception is FormatException or InvalidOperationException)
        {
            index = null;
            problem = exception.Message;
            return false;
        }
    }

    private static string Read(string path)
    {
        var full = ContentRoot + path;
        using var file = FileAccess.Open(full, FileAccess.ModeFlags.Read)
            ?? throw new InvalidOperationException($"Could not open {full}: {FileAccess.GetOpenError()}");
        return file.GetAsText();
    }
}
