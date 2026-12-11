using Concessionaire.Core.Audio;
using Xunit;

namespace Concessionaire.Core.Tests.Audio;

public class MurmurMixTests
{
    [Fact]
    public void TheMurmurOpensAsSheLeansIn()
    {
        const float radius = 2.4f;
        Assert.Equal(MurmurMix.FarCutoffHz, MurmurMix.CutoffHz(10f, radius), 1f);
        Assert.Equal(MurmurMix.NearCutoffHz, MurmurMix.CutoffHz(0.5f, radius), 1f);

        var outside = MurmurMix.CutoffHz(radius * 1.5f, radius);
        var edge = MurmurMix.CutoffHz(radius, radius);
        var inside = MurmurMix.CutoffHz(radius * 0.7f, radius);
        Assert.True(outside < edge && edge < inside, $"{outside} < {edge} < {inside}");
    }

    [Fact]
    public void OtherTablesStepBackUnderSpeechAndAToldTableGoesQuiet()
    {
        Assert.Equal(0f, MurmurMix.LevelDb(focused: true, told: false, speech: 1f));
        Assert.Equal(0f, MurmurMix.LevelDb(focused: false, told: false, speech: 0f));
        Assert.Equal(MurmurMix.OthersDuckDb, MurmurMix.LevelDb(focused: false, told: false, speech: 1f));
        Assert.Equal(MurmurMix.ToldDb, MurmurMix.LevelDb(focused: true, told: true, speech: 0.5f));
        Assert.Equal(MurmurMix.ToldDb + (MurmurMix.OthersDuckDb / 2), MurmurMix.LevelDb(focused: false, told: true, speech: 0.5f));
    }
}
