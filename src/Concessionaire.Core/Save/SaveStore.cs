using System;
using System.IO;
using System.Text;
using Concessionaire.Core.Flow;

namespace Concessionaire.Core.Save;

/// <summary>
/// One save file in <paramref name="directory"/> (the game passes <c>user://saves/</c>, globalised): the Campaign's, or
/// for the Tutorial the one of the offline case <paramref name="offlineCaseId"/> (each case has its own, so Continue
/// works per case), with the previous good save of the same case kept beside it as
/// <c>.bak</c>. A write goes to a temporary file, is flushed to disk, then replaces the main file, so a crash mid-write
/// leaves the old save whole. (<see cref="File.Replace(string, string, string?)"/> is an atomic swap on Windows; on
/// Linux and macOS .NET emulates it with renames, which are each atomic.)
/// <para>
/// Beside the save lies the record of its case once the accusation is made (<see cref="WriteClosed"/>), so that the
/// closing steps can be gone on with. It belongs to that save alone: every save written after it, and deleting the save,
/// removes it.
/// </para>
/// </summary>
public sealed class SaveStore(string directory, SaveMode mode = SaveMode.Campaign, string? offlineCaseId = null)
{
    public const string FileName = "campaign.save.json";

    /// <summary>
    /// The one Tutorial file before the Tutorial offered a choice of cases: read as the Game Development case's save
    /// until that case writes its own, and removed then.
    /// </summary>
    public const string LegacyTutorialFileName = "tutorial.save.json";

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly string _directory = string.IsNullOrWhiteSpace(directory)
        ? throw new ArgumentException("The save directory is required.", nameof(directory))
        : directory;

    public SaveMode Mode { get; } = Enum.IsDefined(mode) ? mode : throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown save mode.");

    /// <summary>The offline case whose save this is; null for the Campaign.</summary>
    public string? OfflineCaseId { get; } = mode != SaveMode.Tutorial
        ? offlineCaseId is null ? null : throw new ArgumentException("Only a Tutorial save names an offline case.", nameof(offlineCaseId))
        : Tutorial.OfflineCaseIndex.IsValidId(offlineCaseId) ? offlineCaseId : throw new ArgumentException($"'{offlineCaseId}' is not an offline case id.", nameof(offlineCaseId));

    private string MainPath => Path.Combine(_directory, FileNameFor(Mode, OfflineCaseId));

    private string BackupPath => MainPath + ".bak";

    private string TempPath => MainPath + ".tmp";

    private string ClosedPath => Path.Combine(_directory, ClosedFileNameFor(Mode, OfflineCaseId));

    /// <summary>The version 1 Tutorial file, if this store's case is the one it held.</summary>
    private string? LegacyPath => Mode == SaveMode.Tutorial && OfflineCaseId == SaveMigrations.Version1Case
        ? Path.Combine(_directory, LegacyTutorialFileName)
        : null;

    /// <summary>The save's file name: <c>campaign.save.json</c>, or <c>tutorial.&lt;case id&gt;.save.json</c>.</summary>
    public static string FileNameFor(SaveMode mode, string? offlineCaseId) =>
        mode == SaveMode.Tutorial ? $"tutorial.{offlineCaseId}.save.json" : FileName;

    /// <summary>The file name of the closed case: <c>campaign.closed.json</c>, or <c>tutorial.&lt;case id&gt;.closed.json</c>.</summary>
    public static string ClosedFileNameFor(SaveMode mode, string? offlineCaseId) =>
        mode == SaveMode.Tutorial ? $"tutorial.{offlineCaseId}.closed.json" : "campaign.closed.json";

    /// <summary>Whether <paramref name="fileName"/> is a save of any case, of this version or an earlier one, or its backup.</summary>
    public static bool IsSaveFile(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        var name = fileName.EndsWith(".bak", StringComparison.Ordinal) ? fileName[..^".bak".Length] : fileName;
        return name is FileName or LegacyTutorialFileName
            || (name.StartsWith("tutorial.", StringComparison.Ordinal) && name.EndsWith(".save.json", StringComparison.Ordinal));
    }

    /// <summary>
    /// Writes the save. A good main file of the same case becomes the backup. A main file of another case is
    /// overwritten and any backup of another case removed, so a new case never resumes into an old one. A damaged main
    /// file is overwritten, keeping a good backup. A main file from a newer game is overwritten too, deliberately: the
    /// player chose to play on in this version.
    /// </summary>
    /// <exception cref="ArgumentException">The save is for the other mode or another offline case, or its case file is not a Godot path.</exception>
    public void Write(SaveGame s)
    {
        ArgumentNullException.ThrowIfNull(s);
        if (s.Mode != Mode)
        {
            throw new ArgumentException($"A {s.Mode} save cannot be written to the {Mode} file.", nameof(s));
        }

        if (!string.Equals(s.OfflineCaseId, OfflineCaseId, StringComparison.Ordinal))
        {
            throw new ArgumentException($"A save of case '{s.OfflineCaseId}' cannot be written to the file of '{OfflineCaseId}'.", nameof(s));
        }

        if (!SaveGame.IsGodotPath(s.CaseFile))
        {
            throw new ArgumentException($"The case file '{s.CaseFile}' must be a user:// or res:// path.", nameof(s));
        }

        WriteWhole(TempPath, SaveJson.Serialize(s));

        // The house is played again, so an old accusation counts no more.
        File.Delete(ClosedPath);
        if (Load(MainPath) is { Status: SaveLoadStatus.Ok, Game: { } previous } && SameCase(previous, s))
        {
            File.Replace(TempPath, MainPath, BackupPath, ignoreMetadataErrors: true);
            return;
        }

        File.Move(TempPath, MainPath, overwrite: true);
        if (Load(BackupPath) is { Status: SaveLoadStatus.Ok, Game: { } backup } && !SameCase(backup, s))
        {
            File.Delete(BackupPath);
        }

        DeleteLegacy();
    }

    /// <summary>Writes the closed case beside the save, whole or not at all. The save stays as it is.</summary>
    /// <exception cref="ArgumentException">The case is of the other mode or another offline case.</exception>
    public void WriteClosed(ClosedCase closed)
    {
        ArgumentNullException.ThrowIfNull(closed);
        if (closed.Mode != Mode || !string.Equals(closed.OfflineCaseId, OfflineCaseId, StringComparison.Ordinal))
        {
            throw new ArgumentException($"The {closed.Mode} case '{closed.OfflineCaseId}' does not belong beside the {Mode} save of '{OfflineCaseId}'.", nameof(closed));
        }

        var temporary = ClosedPath + ".tmp";
        WriteWhole(temporary, ClosedCaseJson.Serialize(closed));
        File.Move(temporary, ClosedPath, overwrite: true);
    }

    /// <summary>
    /// The closed case beside the save, without the texts the game looks up (<see cref="ClosedCase"/>); null when there
    /// is none, when it is damaged or from another version, or when the save it lies beside is gone or of another case.
    /// </summary>
    public ClosedCase? ReadClosed()
    {
        if (!File.Exists(ClosedPath))
        {
            return null;
        }

        return ClosedCaseJson.Deserialize(File.ReadAllText(ClosedPath, Utf8)) is { } closed
            && closed.Mode == Mode
            && string.Equals(closed.OfflineCaseId, OfflineCaseId, StringComparison.Ordinal)
            && Choose() is { Status: SaveLoadStatus.Ok, Game: { } game }
            && string.Equals(closed.CaseHash, game.CaseHash, StringComparison.OrdinalIgnoreCase)
                ? closed
                : null;
    }

    /// <summary>
    /// Reads the main file, else the backup (<see cref="SaveLoad.FromBackup"/>), then checks the case file it points
    /// to. <paramref name="readCaseJson"/> returns a case file's text by its path, or null if it is gone; on success
    /// the matching text is returned in <see cref="SaveLoad.CaseJson"/>. A main file from a newer game is reported as
    /// <see cref="SaveLoadStatus.TooNew"/> without falling back.
    /// </summary>
    public SaveLoad Read(Func<string, string?> readCaseJson)
    {
        ArgumentNullException.ThrowIfNull(readCaseJson);
        var load = Choose();
        return load.Status == SaveLoadStatus.Ok ? CheckCase(load, readCaseJson) : load;
    }

    /// <summary>The save's summary for the Campaign card, from the main file or the backup, without checking the case file.</summary>
    public SaveSummary? Peek() => Choose() is { Status: SaveLoadStatus.Ok, Game: { } game } ? SaveSummary.Of(game) : null;

    /// <summary>
    /// Removes the save, its backup and the closed case beside it. Each file goes on its own; a crash between them leaves
    /// a backup that Read still finds. The closed case goes last: without a save it counts for nothing, while a save
    /// without it would open a house whose accusation is made.
    /// </summary>
    public void Delete()
    {
        File.Delete(MainPath);
        File.Delete(BackupPath);
        File.Delete(TempPath);
        DeleteLegacy();
        File.Delete(ClosedPath);
    }

    private void WriteWhole(string path, string text)
    {
        Directory.CreateDirectory(_directory);
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        stream.Write(Utf8.GetBytes(text));
        stream.Flush(flushToDisk: true);
    }

    private void DeleteLegacy()
    {
        if (LegacyPath is { } legacy)
        {
            File.Delete(legacy);
            File.Delete(legacy + ".bak");
        }
    }

    private static bool SameCase(SaveGame a, SaveGame b) =>
        string.Equals(a.CaseFile, b.CaseFile, StringComparison.Ordinal)
        && string.Equals(a.CaseHash, b.CaseHash, StringComparison.OrdinalIgnoreCase);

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
        if (!SaveGame.IsGodotPath(game.CaseFile))
        {
            return Mismatch(load, $"The case file '{game.CaseFile}' is not a user:// or res:// path.");
        }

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
            ? load with { CaseJson = caseJson }
            : Mismatch(load, $"The case file '{game.CaseFile}' has changed since the save.");
    }

    private static SaveLoad Mismatch(SaveLoad load, string problem) => new(SaveLoadStatus.Mismatch, null, problem, load.FromBackup);

    /// <summary>A file of the other mode, or of another offline case, as if it were in the wrong slot, reads as Corrupt.</summary>
    private SaveLoad LoadOwn(string path)
    {
        var load = Load(path);
        if (load is not { Status: SaveLoadStatus.Ok, Game: { } game })
        {
            return load;
        }

        return game.Mode != Mode ? new SaveLoad(SaveLoadStatus.Corrupt, null, $"The {Mode} save file holds a {game.Mode} save.")
            : !string.Equals(game.OfflineCaseId, OfflineCaseId, StringComparison.Ordinal)
                ? new SaveLoad(SaveLoadStatus.Corrupt, null, $"The save file of '{OfflineCaseId}' holds a save of '{game.OfflineCaseId}'.")
                : load;
    }

    private SaveLoad Choose()
    {
        var own = Choose(MainPath, BackupPath);
        return own.Status == SaveLoadStatus.Missing && LegacyPath is { } legacy ? Choose(legacy, legacy + ".bak") : own;
    }

    private SaveLoad Choose(string mainPath, string backupPath)
    {
        var main = LoadOwn(mainPath);
        if (main.Status is SaveLoadStatus.Ok or SaveLoadStatus.TooNew)
        {
            return main;
        }

        var backup = LoadOwn(backupPath);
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
