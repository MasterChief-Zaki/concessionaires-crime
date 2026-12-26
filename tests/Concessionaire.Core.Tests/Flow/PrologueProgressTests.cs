using System;
using System.IO;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Save;
using Xunit;

namespace Concessionaire.Core.Tests.Flow;

public sealed class PrologueProgressTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "concessionaire-progress-" + Guid.NewGuid().ToString("N"));

    private string MarkerPath => Path.Combine(_directory, PrologueProgress.FileName);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void A_new_player_has_not_finished_it()
    {
        var progress = new PrologueProgress(_directory);

        Assert.Null(progress.AdoptSaves());

        Assert.False(progress.Finished);
        Assert.False(Directory.Exists(_directory));
    }

    [Fact]
    public void Once_finished_it_stays_so_the_next_time_the_game_starts()
    {
        Assert.Null(new PrologueProgress(_directory).MarkFinished());

        Assert.True(new PrologueProgress(_directory).Finished);
        Assert.Equal([MarkerPath], Directory.GetFiles(_directory));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{\"version\":1,\"prolo")]
    [InlineData("not json")]
    public void A_damaged_file_still_counts(string text)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(MarkerPath, text);

        Assert.True(new PrologueProgress(_directory).Finished);
    }

    [Theory]
    [InlineData(SaveStore.FileName)]
    [InlineData(SaveStore.FileName + ".bak")]
    [InlineData(SaveStore.LegacyTutorialFileName)]
    [InlineData(SaveStore.LegacyTutorialFileName + ".bak")]
    [InlineData("tutorial.simple-machines.save.json")]
    [InlineData("tutorial.simple-machines.save.json.bak")]
    public void Any_save_of_an_earlier_version_counts_and_outlives_the_save(string file)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Path.Combine(_directory, file), "damaged, or from a newer game");
        var progress = new PrologueProgress(_directory);

        Assert.Null(progress.AdoptSaves());

        Assert.True(progress.Finished);
        File.Delete(Path.Combine(_directory, file));
        Assert.True(new PrologueProgress(_directory).Finished);
    }

    [Theory]
    [InlineData(SaveStore.FileName + ".tmp")]
    [InlineData("tutorial.simple-machines.save.json.tmp")]
    [InlineData("settings.cfg")]
    [InlineData("tutorial.txt")]
    public void Other_files_prove_nothing(string file)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Path.Combine(_directory, file), "{}");
        var progress = new PrologueProgress(_directory);

        Assert.Null(progress.AdoptSaves());

        Assert.False(progress.Finished);
    }

    [Fact]
    public void What_cannot_be_written_holds_until_the_game_is_closed()
    {
        // A file where the folder should be: nothing can be written into it.
        File.WriteAllText(_directory, string.Empty);
        try
        {
            var progress = new PrologueProgress(_directory);

            Assert.NotNull(progress.MarkFinished());

            Assert.True(progress.Finished);
            Assert.False(new PrologueProgress(_directory).Finished);
        }
        finally
        {
            File.Delete(_directory);
        }
    }
}
