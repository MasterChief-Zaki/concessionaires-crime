using Concessionaire.Core.Audio;
using Xunit;

namespace Concessionaire.Core.Tests.Audio;

public class FadeTests
{
    [Fact]
    public void FadesInOverItsLength()
    {
        var fade = new Fade(2, fadingIn: true);
        Assert.Equal(AudioMath.SilenceDb, fade.Db);

        fade.Step(1);
        Assert.Equal(AudioMath.FadeDb(0.5f, fadingIn: true), fade.Db);
        Assert.False(fade.Done);

        fade.Step(1.5);
        Assert.True(fade.Done);
        Assert.Equal(0f, fade.Db);
    }

    [Fact]
    public void TurningAroundMidFadeKeepsTheLevel()
    {
        var fade = new Fade(2, fadingIn: true);
        fade.Step(0.6);
        var before = fade.Db;

        fade.Restart(0.7, fadingIn: false);

        Assert.Equal(before, fade.Db, 0.01f);
        fade.Step(0.7);
        Assert.Equal(AudioMath.SilenceDb, fade.Db);
    }

    [Fact]
    public void RestartingTheSameWayAfterItEndsStaysPut()
    {
        var fade = new Fade(1, fadingIn: true);
        fade.Step(5);
        fade.Restart(1, fadingIn: true);

        Assert.Equal(0f, fade.Db);
    }

    [Fact]
    public void ZeroLengthFadeIsInstant()
    {
        Assert.Equal(0f, new Fade(0, fadingIn: true).Db);
        Assert.Equal(AudioMath.SilenceDb, new Fade(0, fadingIn: false).Db);
    }
}
