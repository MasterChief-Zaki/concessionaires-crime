using System;
using System.IO;
using System.Linq;
using System.Text;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Voice;
using Xunit;

namespace Concessionaire.Core.Tests.Voice;

public class VoiceCastTests
{
    public static readonly string[] VoicedSpeakers =
        ["gamal", "samir", "nawal", "fouad", "yassin", "metwally", "door_guest", "filler_m", "filler_f", "elegant_lady", "nadia", "investigator"];

    public static string CastPath => Path.Combine(RepoPaths.Root, "game", "content", "voice", "cast.json");

    public static string ShippedCastJson => File.ReadAllText(CastPath, Encoding.UTF8);

    [Fact]
    public void Shipped_cast_covers_every_voiced_speaker_in_all_locales()
    {
        var cast = VoiceCastJson.Parse(ShippedCastJson);

        var problems = VoiceCastValidator.Validate(cast, VoicedSpeakers, Locales.All.Select(l => l.Code));

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void Shipped_speaker_map_points_only_at_cast_speakers()
    {
        var cast = VoiceCastJson.Parse(ShippedCastJson);

        var map = VoiceCastJson.ParseSpeakerMap(ShippedCastJson);

        Assert.Equal("gamal", map["agent:A"]);
        Assert.Equal("nawal", map["static:S3"]);
        Assert.Equal("elegant_lady", map["scripted:elegant_lady"]);
        Assert.Equal("door_guest", map["scripted:mystery_guest"]);
        Assert.Contains("filler:*", map.Keys);
        Assert.All(map.Values, speaker => Assert.Contains(speaker, cast.BySpeaker.Keys));
    }

    [Theory]
    [InlineData("prologue.json")]
    [InlineData("door.json")]
    public void Every_speaker_of_the_prologue_is_cast_by_name(string file)
    {
        var map = VoiceCastJson.ParseSpeakerMap(ShippedCastJson);
        var content = PrologueContentParser.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", "prologue", file), Encoding.UTF8));

        // Not through filler:*, which would give any newcomer a man's voice.
        var speakers = content.Groups.SelectMany(g => g.Beats.Concat(g.Chatter)).Concat(content.Ambient).Select(l => l.SpeakerId);
        Assert.All(speakers.Concat(content.AgentChatter.Keys).Distinct(), speaker => Assert.Contains(speaker, map.Keys));
    }

    [Fact]
    public void Shipped_cast_is_marked_provisional()
    {
        Assert.True(VoiceCastJson.IsProvisional(ShippedCastJson));
    }

    [Fact]
    public void Parses_prosody_and_uses_star_as_fallback()
    {
        var cast = VoiceCastJson.Parse("""
            {
              "speakers": {
                "gamal": {
                  "ar_EG": { "provider": "azure", "voiceName": "ar-EG-ShakirNeural", "rate": 0.95, "pitchSemitones": -1, "style": "calm" },
                  "*": { "provider": "azure", "voiceName": "en-GB-RyanNeural" }
                }
              }
            }
            """);

        Assert.Equal(new VoiceSpec("azure", "ar-EG-ShakirNeural", 0.95, -1, "calm"), cast.Find("gamal", "ar_EG"));
        Assert.Equal(new VoiceSpec("azure", "en-GB-RyanNeural"), cast.Find("gamal", "fr"));
        Assert.Null(cast.Find("samir", "fr"));
    }

    [Fact]
    public void Validator_reports_missing_speakers_locales_and_bad_prosody()
    {
        var cast = VoiceCastJson.Parse("""
            {
              "speakers": {
                "gamal": { "en_GB": { "provider": "azure", "voiceName": "en-GB-RyanNeural", "rate": 5 } },
                "nawal": { "en_GB": { "provider": "", "voiceName": "x" } }
              }
            }
            """);

        var problems = VoiceCastValidator.Validate(cast, ["gamal", "nawal", "samir"], ["en_GB", "fr"]);

        Assert.Contains(problems, p => p.Contains("samir", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("gamal", StringComparison.Ordinal) && p.Contains("fr", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("rate", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("provider", StringComparison.Ordinal));
    }

    [Fact]
    public void Malformed_cast_is_a_format_error()
    {
        Assert.Throws<FormatException>(() => VoiceCastJson.Parse("{ \"speakers\": "));
        Assert.Throws<FormatException>(() => VoiceCastJson.Parse("{}"));
    }
}
