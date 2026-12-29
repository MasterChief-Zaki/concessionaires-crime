using System;
using System.IO;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Save;
using Concessionaire.Core.Tests.Tutorial;
using Concessionaire.Core.Tutorial;
using Xunit;

namespace Concessionaire.Core.Tests.Save;

public sealed class SaveStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "concessionaire-save-" + Guid.NewGuid().ToString("N"));
    private readonly SaveStore _store;

    public SaveStoreTests()
    {
        _store = new SaveStore(_directory, SaveMode.Tutorial, SaveSamples.OfflineCaseId);
    }

    private string MainPath => Path.Combine(_directory, SaveStore.FileNameFor(SaveMode.Tutorial, SaveSamples.OfflineCaseId));

    private string BackupPath => MainPath + ".bak";

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void Unfinished_machines_save_from_before_try_outs_continues()
    {
        var current = TutorialContent.LoadCase(TutorialContent.SimpleMachinesId, "en_GB");
        var old = TutorialCase.Load(TutorialContent.Read, current.Info with { TryOuts = null }, "en_GB", current.Text, current.Case.KillerId);
        using var session = old.StartSession(new ManualClock());
        var path = old.Info.CasePath(old.Case.Locale);
        var save = new SaveGame(SaveJson.CurrentVersion, SaveMode.Tutorial, "res://content/" + path,
            SaveJson.Sha256(TutorialContent.Read(path)), old.Case.Topic, old.Case.InvestigatorName, old.Case.Locale,
            SaveSamples.SavedAt, 120, session.Capture(), [], [], new PlayerPlace("study", 1, 0, 1, 0, 0))
        {
            OfflineCaseId = old.Info.Id,
            KillerId = old.Case.KillerId,
        };
        var store = new SaveStore(_directory, SaveMode.Tutorial, old.Info.Id);
        store.Write(save);
        var load = store.Read(file => file == "res://content/" + current.Info.CasePath(save.Locale) ? TutorialContent.Read(path) : null);
        Assert.Equal(SaveLoadStatus.Ok, load.Status);
        using var resumed = current.ResumeSession(new ManualClock(), load.Game!.Progress);
        Assert.Equal(session.CurrentPuzzle("slot1").Question, resumed.CurrentPuzzle("slot1").Question);
        Assert.False(resumed.Progress("slot1").Solved);
    }

    [Fact]
    public void No_file_is_Missing()
    {
        var load = _store.Read(SaveSamples.ReadCase);

        Assert.Equal(SaveLoadStatus.Missing, load.Status);
        Assert.Null(load.Game);
        Assert.Null(_store.Peek());
    }

    [Fact]
    public void Written_save_reads_back_with_the_checked_case_text()
    {
        _store.Write(SaveSamples.TutorialGame());

        var load = _store.Read(SaveSamples.ReadCase);

        Assert.Equal(SaveLoadStatus.Ok, load.Status);
        Assert.False(load.FromBackup);
        Assert.Equal(754.5, load.Game!.PlaySeconds);
        Assert.Equal(SaveSamples.TutorialCaseJson, load.CaseJson);
        Assert.False(File.Exists(MainPath + ".tmp"));
    }

    [Fact]
    public void Write_keeps_previous_as_backup()
    {
        _store.Write(SaveSamples.TutorialGame(playSeconds: 10));
        _store.Write(SaveSamples.TutorialGame(playSeconds: 20));

        Assert.Equal(20, SaveJson.Deserialize(File.ReadAllText(MainPath)).Game!.PlaySeconds);
        Assert.Equal(10, SaveJson.Deserialize(File.ReadAllText(BackupPath)).Game!.PlaySeconds);
    }

    [Fact]
    public void Save_of_another_case_is_not_kept_as_backup()
    {
        var first = SaveSamples.TutorialGame(playSeconds: 10);
        _store.Write(first);
        _store.Write(first with { PlaySeconds = 20 });

        _store.Write(first with { KillerId = "gamal", PlaySeconds = 30 });

        Assert.Equal(30, SaveJson.Deserialize(File.ReadAllText(MainPath)).Game!.PlaySeconds);
        Assert.False(File.Exists(BackupPath));
    }

    [Fact]
    public void Truncated_save_falls_back_to_backup()
    {
        _store.Write(SaveSamples.TutorialGame(playSeconds: 10));
        _store.Write(SaveSamples.TutorialGame(playSeconds: 20));
        var text = File.ReadAllText(MainPath);
        File.WriteAllText(MainPath, text[..(text.Length / 2)]);

        var load = _store.Read(SaveSamples.ReadCase);

        Assert.Equal(SaveLoadStatus.Ok, load.Status);
        Assert.True(load.FromBackup);
        Assert.Equal(10, load.Game!.PlaySeconds);
    }

    [Fact]
    public void Flipped_envelope_version_falls_back_to_backup()
    {
        _store.Write(SaveSamples.TutorialGame(playSeconds: 10));
        _store.Write(SaveSamples.TutorialGame(playSeconds: 20));
        var text = File.ReadAllText(MainPath);
        var current = $"\"version\": {SaveJson.CurrentVersion},";
        var envelopeVersion = text.IndexOf(current, StringComparison.Ordinal);
        File.WriteAllText(MainPath, text[..envelopeVersion] + $"\"version\": {SaveJson.CurrentVersion + 1}," + text[(envelopeVersion + current.Length)..]);

        var load = _store.Read(SaveSamples.ReadCase);

        Assert.Equal(SaveLoadStatus.Ok, load.Status);
        Assert.True(load.FromBackup);
    }

    [Fact]
    public void Writing_over_a_corrupt_save_keeps_the_good_backup()
    {
        _store.Write(SaveSamples.TutorialGame(playSeconds: 10));
        _store.Write(SaveSamples.TutorialGame(playSeconds: 20));
        File.WriteAllText(MainPath, "{ broken");

        _store.Write(SaveSamples.TutorialGame(playSeconds: 30));

        Assert.Equal(30, SaveJson.Deserialize(File.ReadAllText(MainPath)).Game!.PlaySeconds);
        Assert.Equal(10, SaveJson.Deserialize(File.ReadAllText(BackupPath)).Game!.PlaySeconds);
    }

    [Fact]
    public void Both_files_bad_is_Corrupt_with_problem()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(MainPath, "{ broken");
        File.WriteAllText(BackupPath, "also broken");

        var load = _store.Read(SaveSamples.ReadCase);

        Assert.Equal(SaveLoadStatus.Corrupt, load.Status);
        Assert.Null(load.Game);
        Assert.False(string.IsNullOrWhiteSpace(load.Problem));
        Assert.Null(_store.Peek());
    }

    [Fact]
    public void Newer_main_file_is_TooNew_without_falling_back()
    {
        _store.Write(SaveSamples.TutorialGame(playSeconds: 10));
        _store.Write(SaveSamples.TutorialGame(playSeconds: 20));
        File.WriteAllText(MainPath, """{"format": "concessionaire-save", "version": 99, "sha256": "x", "payload": {"version": 99}}""");

        Assert.Equal(SaveLoadStatus.TooNew, _store.Read(SaveSamples.ReadCase).Status);
    }

    [Fact]
    public void Missing_case_file_is_Mismatch()
    {
        _store.Write(SaveSamples.TutorialGame());

        var load = _store.Read(_ => null);

        Assert.Equal(SaveLoadStatus.Mismatch, load.Status);
        Assert.Contains(SaveSamples.TutorialCaseFile, load.Problem, StringComparison.Ordinal);
        Assert.Null(load.CaseJson);
    }

    [Fact]
    public void Edited_file_of_a_written_case_is_Mismatch()
    {
        var campaign = new SaveStore(_directory);
        campaign.Write(SaveSamples.CampaignGame());

        var load = campaign.Read(path => SaveSamples.ReadCase(path) + " ");

        Assert.Equal(SaveLoadStatus.Mismatch, load.Status);
        Assert.Null(load.Game);
    }

    [Fact]
    public void Unreadable_case_file_is_Mismatch()
    {
        _store.Write(SaveSamples.TutorialGame());

        var load = _store.Read(_ => throw new IOException("Locked."));

        Assert.Equal(SaveLoadStatus.Mismatch, load.Status);
    }

    [Fact]
    public void Absolute_case_path_is_refused_on_write()
    {
        var save = SaveSamples.TutorialGame();

        Assert.Throws<ArgumentException>(() => _store.Write(save with { CaseFile = @"C:\Users\someone\case.json" }));
        Assert.Throws<ArgumentException>(() => _store.Write(save with { CaseFile = "/home/someone/case.json" }));
        Assert.Throws<ArgumentException>(() => _store.Write(save with { CaseFile = "user://cases/../../secret.json" }));
        Assert.False(File.Exists(MainPath));
    }

    [Fact]
    public void Peek_reads_summary_without_full_validation()
    {
        _store.Write(SaveSamples.TutorialGame());

        var summary = _store.Peek();

        Assert.Equal(SaveLoadStatus.Mismatch, _store.Read(_ => null).Status);
        Assert.NotNull(summary);
        Assert.Equal("Hana", summary.InvestigatorName);
        Assert.Equal(SaveSamples.Tutorial.Case.Topic, summary.Topic);
        Assert.Equal(1, summary.SlotsSolved);
        Assert.Equal(6, summary.SlotCount);
        Assert.Equal("ar_EG", summary.Locale);
        Assert.Equal(SaveSamples.SavedAt, summary.SavedAt);
    }

    [Fact]
    public void Peek_falls_back_to_backup()
    {
        _store.Write(SaveSamples.TutorialGame());
        _store.Write(SaveSamples.TutorialGame());
        File.WriteAllText(MainPath, "{ broken");

        Assert.NotNull(_store.Peek());
    }

    [Fact]
    public void Delete_removes_main_and_backup()
    {
        _store.Write(SaveSamples.TutorialGame());
        _store.Write(SaveSamples.TutorialGame());

        _store.Delete();

        Assert.False(File.Exists(MainPath));
        Assert.False(File.Exists(BackupPath));
        Assert.Equal(SaveLoadStatus.Missing, _store.Read(SaveSamples.ReadCase).Status);
        _store.Delete();
    }

    [Fact]
    public void Tutorial_and_Campaign_saves_have_their_own_files()
    {
        var campaign = new SaveStore(_directory);
        campaign.Write(SaveSamples.CampaignGame());
        _store.Write(SaveSamples.TutorialGame());

        Assert.Equal(SaveMode.Campaign, campaign.Read(SaveSamples.ReadCase).Game!.Mode);
        Assert.Equal(SaveMode.Tutorial, _store.Read(SaveSamples.ReadCase).Game!.Mode);
        Assert.True(File.Exists(Path.Combine(_directory, SaveStore.FileName)));
        Assert.Throws<ArgumentException>(() => campaign.Write(SaveSamples.TutorialGame()));
        _store.Delete();
        Assert.Equal(SaveLoadStatus.Ok, campaign.Read(SaveSamples.ReadCase).Status);
    }

    [Fact]
    public void A_save_of_the_other_mode_in_the_file_is_Corrupt()
    {
        var campaign = new SaveStore(_directory);
        campaign.Write(SaveSamples.CampaignGame());
        File.Copy(Path.Combine(_directory, SaveStore.FileName), MainPath);

        Assert.Equal(SaveLoadStatus.Corrupt, _store.Read(SaveSamples.ReadCase).Status);
    }

    [Fact]
    public void Each_offline_case_has_its_own_file()
    {
        var other = new SaveStore(_directory, SaveMode.Tutorial, "simple-machines");
        _store.Write(SaveSamples.TutorialGame());

        Assert.Equal("tutorial.game-development.save.json", Path.GetFileName(MainPath));
        Assert.Equal(SaveLoadStatus.Missing, other.Read(SaveSamples.ReadCase).Status);
        Assert.Null(other.Peek());
        Assert.Throws<ArgumentException>(() => other.Write(SaveSamples.TutorialGame()));
        other.Delete();
        Assert.Equal(SaveLoadStatus.Ok, _store.Read(SaveSamples.ReadCase).Status);
    }

    [Fact]
    public void A_save_of_another_offline_case_in_the_file_is_Corrupt()
    {
        _store.Write(SaveSamples.TutorialGame());
        var other = new SaveStore(_directory, SaveMode.Tutorial, "simple-machines");
        File.Copy(MainPath, Path.Combine(_directory, SaveStore.FileNameFor(SaveMode.Tutorial, "simple-machines")));

        Assert.Equal(SaveLoadStatus.Corrupt, other.Read(SaveSamples.ReadCase).Status);
    }

    [Fact]
    public void The_old_single_tutorial_file_is_read_as_the_game_development_save_until_it_writes_its_own()
    {
        _store.Write(SaveSamples.TutorialGame(playSeconds: 10));
        var legacy = Path.Combine(_directory, SaveStore.LegacyTutorialFileName);
        File.Move(MainPath, legacy);

        Assert.Equal(10, _store.Read(SaveSamples.ReadCase).Game!.PlaySeconds);
        Assert.Equal(SaveLoadStatus.Missing, new SaveStore(_directory, SaveMode.Tutorial, "simple-machines").Read(SaveSamples.ReadCase).Status);
        _store.Write(SaveSamples.TutorialGame(playSeconds: 20));
        Assert.False(File.Exists(legacy));
        Assert.Equal(20, _store.Read(SaveSamples.ReadCase).Game!.PlaySeconds);
    }

    [Theory]
    [InlineData(SaveMode.Tutorial, null)]
    [InlineData(SaveMode.Tutorial, "../campaign")]
    [InlineData(SaveMode.Campaign, "game-development")]
    public void A_store_names_an_offline_case_only_for_the_tutorial(SaveMode mode, string? caseId)
    {
        Assert.Throws<ArgumentException>(() => new SaveStore(_directory, mode, caseId));
    }
}
