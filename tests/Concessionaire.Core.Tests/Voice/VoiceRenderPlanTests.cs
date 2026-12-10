using System;
using System.Linq;
using Concessionaire.Core.Voice;
using Xunit;
using static Concessionaire.Core.Tests.Voice.VoiceManifestTests;

namespace Concessionaire.Core.Tests.Voice;

public class VoiceRenderPlanTests
{
    [Fact]
    public void Plan_skips_up_to_date_and_counts_characters()
    {
        var current = new VoiceLine("a.gamal.t1", "gamal", "en_GB", "Good evening.");
        var changed = new VoiceLine("a.gamal.t2", "gamal", "en_GB", "Rain again.");
        var missing = new VoiceLine("a.gamal.t2", "gamal", "ar_EG", "مطر تاني.");
        var manifest = new VoiceManifest();
        manifest.Put(ClipFor(current, Ryan));
        manifest.Put(ClipFor(changed with { Text = "Old text." }, Ryan));

        var plan = VoiceRenderPlan.Build([current, changed, missing], manifest, CastWith(Ryan));

        Assert.Equal([changed, missing], plan.Jobs.Select(j => j.Line));
        Assert.Equal(changed.Text.Length + missing.Text.Length, plan.Characters);
        Assert.Equal("en_GB/a.gamal.t2.wav", plan.Jobs[0].File);
        Assert.Equal("ar_EG/a.gamal.t2.wav", plan.Jobs[1].File);
        Assert.All(plan.Jobs, job => Assert.Equal(Ryan, job.Voice));
    }

    [Fact]
    public void Plan_rejects_a_line_whose_speaker_has_no_voice()
    {
        var line = new VoiceLine("a.nobody.t1", "nobody", "en_GB", "Hello.");

        var error = Assert.Throws<InvalidOperationException>(() => VoiceRenderPlan.Build([line], new VoiceManifest(), CastWith(Ryan)));
        Assert.Contains("nobody", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("../../escape", "en_GB")]
    [InlineData("a/b", "en_GB")]
    [InlineData("a\\b", "en_GB")]
    [InlineData("a.gamal.t1", "../fr")]
    [InlineData("", "en_GB")]
    public void Plan_rejects_line_ids_that_escape_the_voice_folder(string lineId, string locale)
    {
        var line = new VoiceLine(lineId, "gamal", locale, "Hello.");

        Assert.Throws<ArgumentException>(() => VoiceRenderPlan.Build([line], new VoiceManifest(), CastWith(Ryan)));
    }
}
