using System;
using Concessionaire.Core.Tutorial;
using Concessionaire.Game.Prologue;
using Godot;

namespace Concessionaire.Game.Core;

/// <summary>
/// Loads the offline tutorial case (topic: game development) from <c>res://content/tutorial/</c> in the player's
/// language. It needs no model, network or key: start play with <see cref="TutorialCase.StartSession"/>.
/// </summary>
public static class TutorialCaseLoader
{
    public const string ContentRoot = "res://content/";

    /// <summary>
    /// The tutorial in <paramref name="locale"/> (the current translation locale when null), with the player's
    /// <paramref name="investigatorName"/> when given. Throws if the content is missing or does not hold together.
    /// </summary>
    public static TutorialCase Load(string? locale = null, string? investigatorName = null) =>
        TutorialCase.Load(Read, locale ?? TranslationServer.GetLocale(), new GodotLineText(), investigatorName);

    private static string Read(string path)
    {
        var full = ContentRoot + path;
        using var file = FileAccess.Open(full, FileAccess.ModeFlags.Read)
            ?? throw new InvalidOperationException($"Could not open {full}: {FileAccess.GetOpenError()}");
        return file.GetAsText();
    }
}
