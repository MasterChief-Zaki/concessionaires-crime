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

    /// <summary>A killer for a new run of <paramref name="info"/>, drawn at random among its suspects.</summary>
    public static string ChooseKiller(OfflineCaseInfo info) =>
        TutorialCase.ChooseKiller(info, CaseJson.DeserializeTemplate(Read(info.Template)), new Random());

    /// <summary>
    /// The case <paramref name="caseId"/> in <paramref name="locale"/> (the current translation locale when null), with
    /// <paramref name="killerId"/> as the killer and the player's <paramref name="investigatorName"/> when given.
    /// Throws if the content is missing or does not hold together.
    /// </summary>
    public static TutorialCase Load(string caseId, string killerId, string? locale = null, string? investigatorName = null) =>
        TutorialCase.Load(Reader(Info(caseId), locale), Info(caseId), locale ?? TranslationServer.GetLocale(), new GodotLineText(), killerId, investigatorName);

    /// <summary>TEST TOOL, debug builds only: <c>--hand-sample=ID</c> or <c>ID:SLOT</c> lays that hand puzzle into the case (<see cref="HandSample"/>).</summary>
    private static Func<string, string> Reader(OfflineCaseInfo info, string? locale)
    {
        const string option = "--hand-sample=";
        if (!OS.IsDebugBuild() || info.Hands is null
            || OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(option, StringComparison.Ordinal)) is not { } wanted)
        {
            return Read;
        }

        var c = CaseJson.DeserializeCase(Read(info.CasePath(locale ?? TranslationServer.GetLocale())));
        var (hands, judge) = HandSample.Lay(c, Read(info.Hands), Read(info.Judge), Read(HandSample.Path), wanted[option.Length..]);
        return path => path == info.Hands ? hands : path == info.Judge ? judge : Read(path);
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
