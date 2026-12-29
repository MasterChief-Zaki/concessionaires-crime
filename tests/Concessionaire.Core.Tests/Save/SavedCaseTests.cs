using System;
using System.IO;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Save;
using Concessionaire.Core.Tests.Flow;
using Concessionaire.Core.Tests.Tutorial;
using Xunit;

namespace Concessionaire.Core.Tests.Save;

/// <summary>Which case a save, its backup and the closed case beside it belong to.</summary>
public sealed class SavedCaseTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "concessionaire-saved-case-" + Guid.NewGuid().ToString("N"));

    /// <summary>Every offline case in every language, with the hash that saves used to hold and the one they hold now.</summary>
    public static TheoryData<string, string, bool> Everywhere()
    {
        var data = new TheoryData<string, string, bool>();
        foreach (var id in TutorialContent.CaseIds)
        {
            foreach (var locale in Locales.All)
            {
                data.Add(id, locale.Code, true);
                data.Add(id, locale.Code, false);
            }
        }

        return data;
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Theory]
    [MemberData(nameof(Everywhere))]
    public void An_offline_save_outlives_a_corrected_word_but_not_a_changed_structure(string caseId, string locale, bool old)
    {
        var (store, save, text) = Saved(caseId, locale, old);
        store.Write(save);
        var c = CaseJson.DeserializeCase(text);

        Assert.Equal(SaveLoadStatus.Ok, store.Read(_ => text).Status);
        var corrected = CaseJson.Serialize(c with
        {
            Topic = c.Topic + "!",
            Ideas = [c.Ideas[0] with { Title = "Another title" }, .. c.Ideas.Skip(1)],
            Slots = [c.Slots[0] with { Original = c.Slots[0].Original with { Question = "Another question?" } }, .. c.Slots.Skip(1)],
        });
        var load = store.Read(_ => corrected);
        Assert.Equal(SaveLoadStatus.Ok, load.Status);
        Assert.Equal(corrected, load.CaseJson);

        foreach (var changed in new[]
        {
            c with { Slots = [c.Slots[0] with { IdeaId = c.Slots[1].IdeaId }, c.Slots[1] with { IdeaId = c.Slots[0].IdeaId }, .. c.Slots.Skip(2)] },
            c with { Slots = [c.Slots[1], c.Slots[0], .. c.Slots.Skip(2)] },
            c with { Slots = [.. c.Slots.Skip(1)] },
            c with { Slots = [c.Slots[0] with { Original = c.Slots[0].Original with { Items = ["One more"] } }, .. c.Slots.Skip(1)] },
            c with { Ideas = [c.Ideas[0] with { Id = "another" }, .. c.Ideas.Skip(1)] },
            c with { NpcLines = [c.NpcLines[0] with { IdeaId = c.NpcLines[1].IdeaId }, .. c.NpcLines.Skip(1)] },
        })
        {
            var refused = store.Read(_ => CaseJson.Serialize(changed));
            Assert.Equal(SaveLoadStatus.Mismatch, refused.Status);
            Assert.Equal($"The case file '{save.CaseFile}' has changed since the save.", refused.Problem);
        }

        Assert.Equal(SaveLoadStatus.Mismatch, store.Read(_ => "{ broken").Status);
        Assert.Equal(SaveLoadStatus.Mismatch, store.Read(_ => "{}").Status);
        Assert.Equal(SaveLoadStatus.Mismatch, store.Read(_ => string.Empty).Status);
    }

    [Fact]
    public void An_offline_case_is_known_by_the_same_hash_in_every_language_and_another_case_by_another()
    {
        var hashes = TutorialContent.CaseIds.Select(id => Locales.All.Select(l => SavedCase.HashOf(SaveMode.Tutorial, Text(id, l.Code))).Distinct().ToList()).ToList();

        Assert.All(hashes, h => Assert.Single(h));
        Assert.Equal(hashes.Count, hashes.SelectMany(h => h).Distinct().Count());
    }

    [Fact]
    public void A_version_7_save_loads_from_its_file_also_after_a_corrected_word()
    {
        Directory.CreateDirectory(_directory);
        File.Copy(
            Path.Combine(RepoPaths.Root, "tests", "Concessionaire.Core.Tests", "Save", "Fixtures", "tutorial_version_7.json"),
            Path.Combine(_directory, SaveStore.FileNameFor(SaveMode.Tutorial, SaveSamples.OfflineCaseId)));
        var store = new SaveStore(_directory, SaveMode.Tutorial, SaveSamples.OfflineCaseId);
        var c = CaseJson.DeserializeCase(SaveSamples.TutorialCaseJson);

        Assert.Equal(SaveLoadStatus.Ok, store.Read(SaveSamples.ReadCase).Status);
        Assert.Equal(SaveLoadStatus.Ok, store.Read(_ => CaseJson.Serialize(c with { Topic = "Making games" })).Status);
        Assert.Equal(SaveLoadStatus.Mismatch, store.Read(_ => CaseJson.Serialize(c with { Slots = [.. c.Slots.Reverse()] })).Status);
    }

    [Fact]
    public void A_written_case_is_its_file_to_the_letter()
    {
        var store = new SaveStore(_directory);
        var save = SaveSamples.CampaignGame();
        store.Write(save);

        Assert.Equal(save.CaseHash, SavedCase.HashOf(SaveMode.Campaign, SaveSamples.CampaignCaseJson));
        Assert.Equal(SaveLoadStatus.Ok, store.Read(SaveSamples.ReadCase).Status);
        Assert.Equal(SaveLoadStatus.Mismatch, store.Read(path => SaveSamples.ReadCase(path) + " ").Status);

        store.Write(save);
        store.Write(save with { CaseFile = "user://cases/case-20261212-080000.json" });
        Assert.Single(Directory.GetFiles(_directory));
        store.WriteClosed(ClosedCaseTests.Campaign() with { CaseHash = "0123" });
        Assert.Null(store.ReadClosed());
        store.WriteClosed(ClosedCaseTests.Campaign());
        Assert.NotNull(store.ReadClosed());
    }

    [Fact]
    public void The_backup_stays_when_the_language_changes_and_goes_with_another_killer()
    {
        var (store, english, _) = Saved(SaveSamples.OfflineCaseId, "en_GB", old: true);
        var arabic = Saved(SaveSamples.OfflineCaseId, "ar_EG", old: false).Save;
        store.Write(english);

        store.Write(arabic);
        Assert.Equal(2, Directory.GetFiles(_directory).Length);
        store.Write(english);
        Assert.Equal(2, Directory.GetFiles(_directory).Length);

        store.Write(english with { KillerId = "gamal" });
        Assert.Single(Directory.GetFiles(_directory));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_closed_case_belongs_to_its_save_in_any_language_but_not_to_another_killers(bool old)
    {
        var (store, save, _) = Saved(SaveSamples.OfflineCaseId, "ar_EG", old);
        var closed = ClosedCaseTests.Tutorial();
        store.Write(save);

        store.WriteClosed(closed);
        Assert.NotNull(store.ReadClosed());
        store.WriteClosed(closed with { CaseHash = SavedCase.HashOf(SaveMode.Tutorial, Text(SaveSamples.OfflineCaseId, "fr")) });
        Assert.NotNull(store.ReadClosed());

        store.WriteClosed(closed with { CaseHash = SavedCase.HashOf(SaveMode.Tutorial, Text(TutorialContent.SimpleMachinesId, "ar_EG")) });
        Assert.Null(store.ReadClosed());
        store.WriteClosed(closed with { Debrief = closed.Debrief with { KillerId = "gamal" } });
        Assert.Null(store.ReadClosed());
    }

    [Fact]
    public void An_offline_save_is_valid_for_its_case_in_every_language()
    {
        foreach (var locale in Locales.All)
        {
            var tutorial = TutorialContent.Load(locale.Code);
            Assert.Empty(SaveValidator.Validate(SaveSamples.TutorialGame(), tutorial.Case, tutorial.Template));
        }

        var other = TutorialContent.Load("fr", "gamal");
        Assert.Contains(SaveValidator.Validate(SaveSamples.TutorialGame(), other.Case, other.Template), p => p.Contains("killer", StringComparison.Ordinal));
    }

    private (SaveStore Store, SaveGame Save, string Text) Saved(string caseId, string locale, bool old)
    {
        var tutorial = TutorialContent.LoadCase(caseId, locale);
        using var session = tutorial.StartSession(new ManualClock());
        var text = Text(caseId, locale);
        return (new SaveStore(_directory, SaveMode.Tutorial, caseId), SaveSamples.TutorialGame() with
        {
            CaseFile = "res://content/" + tutorial.Info.CasePath(locale),
            CaseHash = old ? SaveJson.Sha256(text) : SavedCase.HashOf(SaveMode.Tutorial, text),
            Topic = tutorial.Case.Topic,
            OfflineCaseId = caseId,
            KillerId = tutorial.Case.KillerId,
            Progress = session.Capture(),
        }, text);
    }

    private static string Text(string caseId, string locale) => TutorialContent.Read(TutorialContent.Index.Find(caseId)!.CasePath(locale));
}
