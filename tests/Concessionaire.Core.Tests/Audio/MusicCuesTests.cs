using Concessionaire.Core.Audio;
using Xunit;

namespace Concessionaire.Core.Tests.Audio;

public class MusicCuesTests
{
    [Theory]
    [InlineData(MusicStage.Elsewhere, MusicCue.None)]
    [InlineData(MusicStage.Hall, MusicCue.Party)]
    [InlineData(MusicStage.Upstairs, MusicCue.PartyBelow)]
    [InlineData(MusicStage.House, MusicCue.Underscore)]
    [InlineData(MusicStage.Debrief, MusicCue.Closing)]
    public void EachStageHasItsMusic(MusicStage stage, MusicCue cue) =>
        Assert.Equal(cue, MusicCues.For(new MusicMoment(stage)));

    [Fact]
    public void ThePrologueGoesFromTheRoomToTheStumbleToTheDead()
    {
        Assert.Equal(MusicCue.Party, MusicCues.For(new MusicMoment(MusicStage.Hall)));
        Assert.Equal(MusicCue.PartyBelow, MusicCues.For(new MusicMoment(MusicStage.Hall, OnTheStair: true)));
        Assert.Equal(MusicCue.PartyBelow, MusicCues.For(new MusicMoment(MusicStage.Upstairs)));
        Assert.Equal(MusicCue.None, MusicCues.For(new MusicMoment(MusicStage.Upstairs, Stumbled: true)));
        Assert.Equal(MusicCue.Dread, MusicCues.For(new MusicMoment(MusicStage.Upstairs, Stumbled: true, Found: true)));
    }

    [Fact]
    public void OnlyTheReceptionCarriesOnBetweenCues()
    {
        Assert.True(MusicCues.SameMusic(MusicCue.Party, MusicCue.PartyBelow));
        Assert.True(MusicCues.SameMusic(MusicCue.Dread, MusicCue.Dread));
        Assert.False(MusicCues.SameMusic(MusicCue.PartyBelow, MusicCue.Dread));
        Assert.False(MusicCues.SameMusic(MusicCue.None, MusicCue.Party));
    }
}
