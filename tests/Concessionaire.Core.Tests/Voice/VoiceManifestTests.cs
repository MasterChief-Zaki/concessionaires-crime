using System.Collections.Generic;
using System.Text;
using Concessionaire.Core.Voice;
using Xunit;

namespace Concessionaire.Core.Tests.Voice;

public class VoiceManifestTests
{
    internal static readonly VoiceSpec Ryan = new("azure", "en-GB-RyanNeural");

    internal static VoiceCast CastWith(VoiceSpec voice) =>
        new(new Dictionary<string, IReadOnlyDictionary<string, VoiceSpec>> { ["gamal"] = new Dictionary<string, VoiceSpec> { ["*"] = voice } });

    internal static VoiceClip ClipFor(VoiceLine line, VoiceSpec voice) =>
        new(line.LineId, line.Locale, $"{line.Locale}/{line.LineId}.wav", TextHash.Of(line.Text), 2.5, voice.Provider, voice.VoiceName, voice.Rate, voice.PitchSemitones, voice.Style);

    [Fact]
    public void Text_change_makes_clip_stale()
    {
        var line = new VoiceLine("a.gamal.t1", "gamal", "en_GB", "Good evening.");
        var manifest = new VoiceManifest();
        manifest.Put(ClipFor(line, Ryan));

        Assert.Empty(manifest.Stale([line], CastWith(Ryan)));
        var changed = line with { Text = "Good evening, Inspector." };
        Assert.Equal([changed], manifest.Stale([changed], CastWith(Ryan)));
    }

    [Fact]
    public void Voice_change_makes_clip_stale()
    {
        var line = new VoiceLine("a.gamal.t1", "gamal", "en_GB", "Good evening.");
        var manifest = new VoiceManifest();
        manifest.Put(ClipFor(line, Ryan));

        Assert.Equal([line], manifest.Stale([line], CastWith(Ryan with { VoiceName = "en-GB-OliverNeural" })));
        Assert.Equal([line], manifest.Stale([line], CastWith(Ryan with { PitchSemitones = -2 })));
        Assert.Equal([line], manifest.Stale([line], CastWith(Ryan with { Provider = "piper" })));
    }

    [Fact]
    public void A_clip_for_every_language_gives_way_to_a_languages_own()
    {
        var arabic = new VoiceLine("prologue.door.beat1", "door_guest", "ar_EG", "والقطع يا باشا؟");
        var french = arabic with { Locale = "fr", Text = "Et les pièces ?" };
        var manifest = new VoiceManifest();
        manifest.Put(ClipFor(arabic, Ryan));
        Assert.Null(manifest.Heard(arabic.LineId, "fr"));

        manifest.Put(ClipFor(arabic, Ryan) with { EveryLocale = true });
        Assert.Equal("ar_EG", manifest.Heard(arabic.LineId, "fr")?.Locale);
        Assert.Null(manifest.Heard("prologue.door.beat2", "fr"));

        manifest = VoiceManifest.Parse(manifest.Serialize());
        manifest.Put(ClipFor(french, Ryan));
        Assert.Equal("fr", manifest.Heard(arabic.LineId, "fr")?.Locale);
        Assert.Equal("ar_EG", manifest.Heard(arabic.LineId, "ru")?.Locale);
    }

    [Fact]
    public void Missing_clip_is_stale()
    {
        var line = new VoiceLine("a.gamal.t1", "gamal", "fr", "Bonsoir.");

        Assert.Equal([line], new VoiceManifest().Stale([line], CastWith(Ryan)));
    }

    [Fact]
    public void Round_trips_through_json_and_finds_by_line_and_locale()
    {
        var manifest = new VoiceManifest();
        var arabic = new VoiceLine("a.nawal.t1", "nawal", "ar_EG", "كل حاجة يا شيري");
        manifest.Put(ClipFor(arabic, new VoiceSpec("azure", "ar-EG-SalmaNeural", 0.9, 1.5)));
        manifest.Put(ClipFor(arabic with { Locale = "fr", Text = "Tout" }, Ryan));

        var json = manifest.Serialize();
        var back = VoiceManifest.Parse(json);

        Assert.Contains("\"lineId\"", json, System.StringComparison.Ordinal);
        Assert.Equal(manifest.Find("a.nawal.t1", "ar_EG"), back.Find("a.nawal.t1", "ar_EG"));
        Assert.Equal("fr/a.nawal.t1.wav", back.Find("a.nawal.t1", "fr")!.File);
        Assert.Null(back.Find("a.nawal.t1", "en_GB"));
    }

    [Fact]
    public void Put_replaces_the_clip_for_the_same_line_and_locale()
    {
        var manifest = new VoiceManifest();
        var line = new VoiceLine("a.gamal.t1", "gamal", "en_GB", "One.");
        manifest.Put(ClipFor(line, Ryan));
        manifest.Put(ClipFor(line with { Text = "Two." }, Ryan));

        Assert.Single(manifest.Clips);
        Assert.Equal(TextHash.Of("Two."), manifest.Find("a.gamal.t1", "en_GB")!.TextHash);
    }

    [Fact]
    public void TextHash_is_stable_across_normalisation()
    {
        // "Alef with hamza above" composed (U+0623) and decomposed (U+0627 U+0654).
        var composed = "أنا هنا";
        var decomposed = "أنا هنا";
        Assert.NotEqual(composed, decomposed);
        Assert.Equal(decomposed.Normalize(NormalizationForm.FormC), composed);

        Assert.Equal(TextHash.Of(composed), TextHash.Of(decomposed));
        Assert.Equal(16, TextHash.Of(composed).Length);
        Assert.Matches("^[0-9a-f]{16}$", TextHash.Of(composed));
        Assert.NotEqual(TextHash.Of("a"), TextHash.Of("b"));
    }

    [Fact]
    public void Newer_manifest_version_is_rejected()
    {
        var error = Assert.Throws<System.FormatException>(() => VoiceManifest.Parse($$"""{"version": {{VoiceManifest.CurrentVersion + 1}}, "clips": []}"""));

        Assert.Contains("version", error.Message, System.StringComparison.Ordinal);
        Assert.Empty(VoiceManifest.Parse($$"""{"version": {{VoiceManifest.CurrentVersion}}, "clips": []}""").Clips);
    }

    [Fact]
    public void Provider_case_does_not_make_clip_stale()
    {
        var line = new VoiceLine("a.gamal.t1", "gamal", "en_GB", "Good evening.");
        var manifest = new VoiceManifest();
        manifest.Put(ClipFor(line, Ryan with { Provider = "Azure" }));

        Assert.Empty(manifest.Stale([line], CastWith(Ryan)));
    }

    [Fact]
    public void Malformed_manifest_is_a_format_error()
    {
        Assert.Throws<System.FormatException>(() => VoiceManifest.Parse("{ \"clips\": [ "));
    }
}
