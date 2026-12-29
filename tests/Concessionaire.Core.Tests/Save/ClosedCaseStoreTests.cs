using System;
using System.IO;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Save;
using Concessionaire.Core.Tests.Flow;
using Concessionaire.Core.Tests.Tutorial;
using Xunit;

namespace Concessionaire.Core.Tests.Save;

/// <summary>The closed case beside its save: it lives and dies with the accusation it holds.</summary>
public sealed class ClosedCaseStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "concessionaire-closed-" + Guid.NewGuid().ToString("N"));
    private readonly SaveStore _store;
    private readonly SaveGame _game = SaveSamples.TutorialGame();
    private readonly ClosedCase _closed = ClosedCaseTests.Tutorial(accused: "gamal");

    public ClosedCaseStoreTests()
    {
        _store = new SaveStore(_directory, SaveMode.Tutorial, SaveSamples.OfflineCaseId);
    }

    private string ClosedPath => Path.Combine(_directory, SaveStore.ClosedFileNameFor(SaveMode.Tutorial, SaveSamples.OfflineCaseId));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void It_is_kept_at_its_step_and_the_save_stays()
    {
        _store.Write(_game);
        _store.WriteClosed(_closed);
        _store.WriteClosed(_closed with { Step = ClosingStep.Annex });

        Assert.Equal(ClosingStep.Annex, _store.ReadClosed()!.Step);
        Assert.Equal(SaveLoadStatus.Ok, _store.Read(SaveSamples.ReadCase).Status);
        Assert.Equal([ClosedPath, ClosedPath.Replace(".closed.", ".save.", StringComparison.Ordinal)], Directory.GetFiles(_directory));
    }

    [Fact]
    public void The_next_save_of_the_house_removes_it_though_the_case_is_the_same()
    {
        _store.Write(_game);
        _store.WriteClosed(_closed);

        _store.Write(_game with { PlaySeconds = 1 });

        Assert.False(File.Exists(ClosedPath));
        Assert.Null(_store.ReadClosed());
    }

    [Fact]
    public void Deleting_the_save_removes_it()
    {
        _store.Write(_game);
        _store.WriteClosed(_closed);

        _store.Delete();

        Assert.Empty(Directory.GetFiles(_directory));
    }

    [Fact]
    public void Without_its_save_or_beside_the_save_of_another_case_it_counts_for_nothing()
    {
        _store.WriteClosed(_closed);
        Assert.Null(_store.ReadClosed());

        _store.Write(_game);
        _store.WriteClosed(_closed with { Debrief = _closed.Debrief with { KillerId = "gamal" } });
        Assert.Null(_store.ReadClosed());
    }

    [Fact]
    public void A_damaged_one_is_none()
    {
        _store.Write(_game);
        _store.WriteClosed(_closed);
        File.WriteAllText(ClosedPath, File.ReadAllText(ClosedPath)[..200]);

        Assert.Null(_store.ReadClosed());
    }

    [Fact]
    public void Each_case_has_its_own()
    {
        _store.Write(_game);
        _store.WriteClosed(_closed);

        Assert.Null(new SaveStore(_directory, SaveMode.Tutorial, TutorialContent.SimpleMachinesId).ReadClosed());
        Assert.Null(new SaveStore(_directory).ReadClosed());
        Assert.Throws<ArgumentException>(() => _store.WriteClosed(ClosedCaseTests.Campaign()));
        Assert.Throws<ArgumentException>(() => new SaveStore(_directory).WriteClosed(_closed));
    }

    [Fact]
    public void It_does_not_pass_for_a_save()
    {
        Assert.False(SaveStore.IsSaveFile(SaveStore.ClosedFileNameFor(SaveMode.Campaign, null)));
        Assert.False(SaveStore.IsSaveFile(SaveStore.ClosedFileNameFor(SaveMode.Tutorial, SaveSamples.OfflineCaseId)));
    }
}
