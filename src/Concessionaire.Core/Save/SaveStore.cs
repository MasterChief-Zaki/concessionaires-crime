using System;
using System.IO;
using System.Text;

namespace Concessionaire.Core.Save;

/// <summary>
/// The one campaign save file in <paramref name="directory"/> (the game passes <c>user://saves/</c>, globalised), with
/// the previous good save kept beside it as <c>.bak</c>. A write goes to a temporary file, is flushed to disk, then
/// replaces the main file, so a crash mid-write leaves the old save whole.
/// </summary>
public sealed class SaveStore(string directory)
{
    public const string FileName = "campaign.save.json";

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly string _directory = string.IsNullOrWhiteSpace(directory)
        ? throw new ArgumentException("The save directory is required.", nameof(directory))
        : directory;

    private string MainPath => Path.Combine(_directory, FileName);

    private string BackupPath => MainPath + ".bak";

    private string TempPath => MainPath + ".tmp";

    /// <summary>
    /// Writes the save. A good main file becomes the backup; a damaged one is overwritten so it never replaces a good
    /// backup.
    /// </summary>
    public void Write(SaveGame s)
    {
        ArgumentNullException.ThrowIfNull(s);
        var text = SaveJson.Serialize(s);
        Directory.CreateDirectory(_directory);
        using (var stream = new FileStream(TempPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(Utf8.GetBytes(text));
            stream.Flush(flushToDisk: true);
        }

        if (Load(MainPath).Status == SaveLoadStatus.Ok)
        {
            File.Replace(TempPath, MainPath, BackupPath, ignoreMetadataErrors: true);
        }
        else
        {
            File.Move(TempPath, MainPath, overwrite: true);
        }
    }

    /// <summary>
    /// Reads the main file, else the backup (<see cref="SaveLoad.FromBackup"/>), then checks the case file it points
    /// to. <paramref name="readCaseJson"/> returns a case file's text by its path, or null if it is gone. A main file
    /// from a newer game is reported as <see cref="SaveLoadStatus.TooNew"/> without falling back.
    /// </summary>
    public SaveLoad Read(Func<string, string?> readCaseJson)
    {
        ArgumentNullException.ThrowIfNull(readCaseJson);
        var load = Choose();
        return load.Status == SaveLoadStatus.Ok ? CheckCase(load, readCaseJson) : load;
    }

    /// <summary>The save's summary for the Campaign card, from the main file or the backup, without checking the case file.</summary>
    public SaveSummary? Peek() => Choose() is { Status: SaveLoadStatus.Ok, Game: { } game } ? SaveSummary.Of(game) : null;

    /// <summary>Removes the save and its backup.</summary>
    public void Delete()
    {
        File.Delete(MainPath);
        File.Delete(BackupPath);
        File.Delete(TempPath);
    }

    private static SaveLoad Load(string path)
    {
        string text;
        try
        {
            if (!File.Exists(path))
            {
                return new SaveLoad(SaveLoadStatus.Missing, null, null);
            }

            text = File.ReadAllText(path, Utf8);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new SaveLoad(SaveLoadStatus.Corrupt, null, $"The save cannot be opened: {exception.Message}");
        }

        return SaveJson.Deserialize(text);
    }

    private static SaveLoad CheckCase(SaveLoad load, Func<string, string?> readCaseJson)
    {
        var game = load.Game!;
        string? caseJson;
        try
        {
            caseJson = readCaseJson(game.CaseFile);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Mismatch(load, $"The case file '{game.CaseFile}' cannot be read: {exception.Message}");
        }

        if (caseJson is null)
        {
            return Mismatch(load, $"The case file '{game.CaseFile}' is missing.");
        }

        return string.Equals(SaveJson.Sha256(caseJson), game.CaseHash, StringComparison.OrdinalIgnoreCase)
            ? load
            : Mismatch(load, $"The case file '{game.CaseFile}' has changed since the save.");
    }

    private static SaveLoad Mismatch(SaveLoad load, string problem) => new(SaveLoadStatus.Mismatch, null, problem, load.FromBackup);

    private SaveLoad Choose()
    {
        var main = Load(MainPath);
        if (main.Status is SaveLoadStatus.Ok or SaveLoadStatus.TooNew)
        {
            return main;
        }

        var backup = Load(BackupPath);
        if (backup.Status == SaveLoadStatus.Ok || (main.Status == SaveLoadStatus.Missing && backup.Status == SaveLoadStatus.TooNew))
        {
            return backup with { FromBackup = true };
        }

        if (main.Status == SaveLoadStatus.Missing && backup.Status == SaveLoadStatus.Missing)
        {
            return main;
        }

        var problem = main.Status == SaveLoadStatus.Missing
            ? $"The save is missing and its backup is damaged: {backup.Problem}"
            : backup.Status == SaveLoadStatus.Missing
                ? $"{main.Problem} There is no backup."
                : $"{main.Problem} The backup is damaged too: {backup.Problem}";
        return new SaveLoad(SaveLoadStatus.Corrupt, null, problem);
    }
}
