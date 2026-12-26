using System.Linq;
using Concessionaire.Core.Prologue;
using Xunit;

namespace Concessionaire.Core.Tests.Prologue;

public class PrologueMemoryTests
{
    [Fact]
    public void Keeps_each_heard_beat_once_in_the_order_heard()
    {
        var memory = new PrologueMemory();

        Assert.True(memory.Record(new OverheardBeat("g2", "agent:B", "n.b", "b2")));
        Assert.True(memory.Record(new OverheardBeat("g1", "agent:A", "n.a", "b1")));
        Assert.False(memory.Record(new OverheardBeat("g2", "agent:B", "n.b", "b2")));

        Assert.Equal(["b2", "b1"], memory.Beats.Select(b => b.LineId));
    }

    [Fact]
    public void Lines_are_read_in_british_english_with_the_speakers_name()
    {
        var memory = new PrologueMemory();
        memory.Record(new OverheardBeat("g1", "agent:A", "n.a", "b1"));

        Assert.Equal(["n.a@en_GB: b1@en_GB"], memory.Lines(new PrologueFixtures.Text()));
    }

    [Fact]
    public void Clear_forgets_everything()
    {
        var memory = new PrologueMemory();
        memory.Record(new OverheardBeat("g1", "agent:A", "n.a", "b1"));

        memory.Clear();

        Assert.Empty(memory.Beats);
        Assert.True(memory.Record(new OverheardBeat("g1", "agent:A", "n.a", "b1")));
    }

    [Fact]
    public void A_skipped_prologue_leaves_what_a_whole_one_leaves()
    {
        var content = PrologueFixtures.TwoGroups();
        var heard = new PrologueMemory();
        foreach (var group in content.Groups)
        {
            foreach (var beat in group.Beats)
            {
                heard.Record(OverheardBeat.Of(content, group.Id, beat));
            }
        }

        var skipped = new PrologueMemory();
        skipped.RecordAll(content);
        skipped.RecordAll(content);

        Assert.Equal(heard.Beats, skipped.Beats);
        Assert.Equal(["b1", "b2"], skipped.Beats.Where(b => b.GroupId == "g1").Select(b => b.LineId));
        Assert.Equal("name.s1", skipped.Beats[0].SpeakerNameKey);
    }
}
