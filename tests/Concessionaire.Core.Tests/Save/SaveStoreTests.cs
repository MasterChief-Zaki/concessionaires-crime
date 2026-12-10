using System;
using System.IO;
using Concessionaire.Core.Save;
using Xunit;

namespace Concessionaire.Core.Tests.Save;

public sealed class SaveStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "concessionaire-save-" + Guid.NewGuid().ToString("N"));
    private readonly SaveStore _store;

    public SaveStoreTests()
    {
        _store = new SaveStore(_directory);
    }

    private string MainPath => Path.Combine(_directory, SaveStore.FileName);

    private string BackupPath => MainPath + ".bak";

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void No_file_is_Missing()
    {
        var load = _store.Read(ReadCase);

        Assert.Equal(SaveLoadStatus.Missing, load.Status);
        Assert.Null(load.Game);
        Assert.Null(_store.Peek());
    }

    [Fact]
    public void Written_save_reads_back()
    {
        _store.Write(SaveSamples.Game());

        var load = _store.Read(ReadCase);

        Assert.Equal(SaveLoadStatus.Ok, load.Status);
        Assert.False(load.FromBackup);
        Assert.Equal(754.5, load.Game!.PlaySeconds);
        Assert.False(File.Exists(MainPath + ".tmp"));
    }

    [Fact]
    public void Write_keeps_previous_as_backup()
    {
        _store.Write(SaveSamples.Game(playSeconds: 10));
        _store.Write(SaveSamples.Game(playSeconds: 20));

        Assert.Equal(20, SaveJson.Deserialize(File.ReadAllText(MainPath)).Game!.PlaySeconds);
        Assert.Equal(10, SaveJson.Deserialize(File.ReadAllText(BackupPath)).Game!.PlaySeconds);
    }

    [Fact]
    public void Truncated_save_falls_back_to_backup()
    {
        _store.Write(SaveSamples.Game(playSeconds: 10));
        _store.Write(SaveSamples.Game(playSeconds: 20));
        var text = File.ReadAllText(MainPath);
        File.WriteAllText(MainPath, text[..(text.Length / 2)]);

        var load = _store.Read(ReadCase);

        Assert.Equal(SaveLoadStatus.Ok, load.Status);
        Assert.True(load.FromBackup);
        Assert.Equal(10, load.Game!.PlaySeconds);
    }

    [Fact]
    public void Writing_over_a_corrupt_save_keeps_the_good_backup()
    {
        _store.Write(SaveSamples.Game(playSeconds: 10));
        _store.Write(SaveSamples.Game(playSeconds: 20));
        File.WriteAllText(MainPath, "{ broken");

        _store.Write(SaveSamples.Game(playSeconds: 30));

        Assert.Equal(30, SaveJson.Deserialize(File.ReadAllText(MainPath)).Game!.PlaySeconds);
        Assert.Equal(10, SaveJson.Deserialize(File.ReadAllText(BackupPath)).Game!.PlaySeconds);
    }

    [Fact]
    public void Both_files_bad_is_Corrupt_with_problem()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(MainPath, "{ broken");
        File.WriteAllText(BackupPath, "also broken");

        var load = _store.Read(ReadCase);

        Assert.Equal(SaveLoadStatus.Corrupt, load.Status);
        Assert.Null(load.Game);
        Assert.False(string.IsNullOrWhiteSpace(load.Problem));
        Assert.Null(_store.Peek());
    }

    [Fact]
    public void Newer_main_file_is_TooNew_without_falling_back()
    {
        _store.Write(SaveSamples.Game(playSeconds: 10));
        _store.Write(SaveSamples.Game(playSeconds: 20));
        File.WriteAllText(MainPath, """{"format": "concessionaire-save", "version": 99, "sha256": "x", "payload": {}}""");

        Assert.Equal(SaveLoadStatus.TooNew, _store.Read(ReadCase).Status);
    }

    [Fact]
    public void Missing_case_file_is_Mismatch()
    {
        _store.Write(SaveSamples.Game());

        var load = _store.Read(_ => null);

        Assert.Equal(SaveLoadStatus.Mismatch, load.Status);
        Assert.Contains(SaveSamples.CaseFile, load.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void Edited_case_file_is_Mismatch()
    {
        _store.Write(SaveSamples.Game());

        var load = _store.Read(path => ReadCase(path)!.Replace(SaveSamples.Tutorial.Case.Topic, "Another topic", StringComparison.Ordinal));

        Assert.Equal(SaveLoadStatus.Mismatch, load.Status);
        Assert.Null(load.Game);
    }

    [Fact]
    public void Unreadable_case_file_is_Mismatch()
    {
        _store.Write(SaveSamples.Game());

        var load = _store.Read(_ => throw new IOException("Locked."));

        Assert.Equal(SaveLoadStatus.Mismatch, load.Status);
    }

    [Fact]
    public void Peek_reads_summary_without_full_validation()
    {
        _store.Write(SaveSamples.Game());

        var summary = _store.Peek();

        Assert.NotNull(summary);
        Assert.Equal("Hana", summary.InvestigatorName);
        Assert.Equal(SaveSamples.Tutorial.Case.Topic, summary.Topic);
        Assert.Equal(1, summary.SlotsSolved);
        Assert.Equal(6, summary.SlotCount);
        Assert.Equal("ar_EG", summary.Locale);
        Assert.Equal(new DateTimeOffset(2026, 12, 11, 21, 30, 5, TimeSpan.FromHours(2)), summary.SavedAt);
    }

    [Fact]
    public void Peek_falls_back_to_backup()
    {
        _store.Write(SaveSamples.Game());
        _store.Write(SaveSamples.Game());
        File.WriteAllText(MainPath, "{ broken");

        Assert.NotNull(_store.Peek());
    }

    [Fact]
    public void Delete_removes_main_and_backup()
    {
        _store.Write(SaveSamples.Game());
        _store.Write(SaveSamples.Game());

        _store.Delete();

        Assert.False(File.Exists(MainPath));
        Assert.False(File.Exists(BackupPath));
        Assert.Equal(SaveLoadStatus.Missing, _store.Read(ReadCase).Status);
        _store.Delete();
    }

    private static string? ReadCase(string path) => path == SaveSamples.CaseFile ? SaveSamples.CaseJsonText : null;
}
