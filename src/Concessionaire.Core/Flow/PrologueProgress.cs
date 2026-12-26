using System;
using System.IO;
using System.Linq;
using System.Text;
using Concessionaire.Core.Save;

namespace Concessionaire.Core.Flow;

/// <summary>
/// Whether this player has finished the prologue once, kept as a small file beside the saves in
/// <paramref name="directory"/>. That the file is there is the whole answer: a damaged one still counts, so nothing
/// can take the skip away again. It is written when the prologue ends and never deleted.
/// </summary>
public sealed class PrologueProgress(string directory)
{
    public const string FileName = "progress.json";

    private const string Text = "{\"version\":1,\"prologueFinished\":true}\n";

    private readonly string _directory = string.IsNullOrWhiteSpace(directory)
        ? throw new ArgumentException("The save directory is required.", nameof(directory))
        : directory;

    private bool _finished;

    /// <summary>Whether the prologue has been finished once, in either mode.</summary>
    public bool Finished => _finished || File.Exists(FilePath);

    private string FilePath => Path.Combine(_directory, FileName);

    /// <summary>
    /// Players of an earlier version: only the investigation writes saves, so any save (or its backup), readable or
    /// not, proves that the prologue before it was finished. Then it is marked, as the save itself goes one day.
    /// </summary>
    /// <returns>Why it could not be written, or null.</returns>
    public string? AdoptSaves()
    {
        if (Finished || !Directory.Exists(_directory))
        {
            return null;
        }

        try
        {
            return Directory.EnumerateFiles(_directory).Any(f => SaveStore.IsSaveFile(Path.GetFileName(f))) ? MarkFinished() : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return exception.Message;
        }
    }

    /// <summary>The prologue was played to its end. If that cannot be written it still holds until the game is closed.</summary>
    /// <returns>Why it could not be written, or null.</returns>
    public string? MarkFinished()
    {
        _finished = true;
        if (File.Exists(FilePath))
        {
            return null;
        }

        try
        {
            Directory.CreateDirectory(_directory);
            var temporary = FilePath + ".tmp";
            File.WriteAllText(temporary, Text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(temporary, FilePath, overwrite: true);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return exception.Message;
        }
    }
}
