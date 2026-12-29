using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Concessionaire.Core.Content;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Voice;
using Xunit;

namespace Concessionaire.Core.Tests.Voice;

/// <summary>The clips in <c>game/audio/voice/</c> say what the captions say, and are all there.</summary>
public class ShippedVoicesTests
{
    private static readonly string Folder = Path.Combine(RepoPaths.Root, "game", "audio", "voice");

    private static readonly IReadOnlyList<IReadOnlyList<string>> Strings = CsvTable.Parse(File.ReadAllText(RepoPaths.StringsCsv, Encoding.UTF8));

    private static VoiceManifest Manifest => VoiceManifest.Parse(File.ReadAllText(Path.Combine(Folder, "manifest.json"), Encoding.UTF8));

    [Fact]
    public void Every_clip_has_its_file_and_every_file_its_clip()
    {
        var listed = Manifest.Clips.Select(c => c.File).Order(StringComparer.Ordinal);
        var shipped = Directory.EnumerateFiles(Folder, "*.ogg", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(Folder, f).Replace('\\', '/')).Order(StringComparer.Ordinal);

        Assert.Equal(shipped, listed);
        Assert.NotEmpty(Manifest.Clips);
    }

    [Fact]
    public void Every_clip_was_recorded_from_the_text_shown()
    {
        var column = Strings[0].ToList();
        Assert.All(Manifest.Clips, clip =>
        {
            var row = Strings.Single(r => r[0] == clip.LineId);
            Assert.Equal(TextHash.Of(row[column.IndexOf(clip.Locale)]), clip.TextHash);
        });
    }

    [Fact]
    public void The_manifest_gives_each_clip_its_real_length() =>
        Assert.All(Manifest.Clips, clip => Assert.Equal(OggSeconds(Path.Combine(Folder, clip.File)), clip.Seconds, 0.01));

    [Fact]
    public void The_study_door_is_heard_in_every_language_and_in_the_cast_voices()
    {
        var json = VoiceCastTests.ShippedCastJson;
        var door = PrologueContentParser.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", "prologue", "door.json"), Encoding.UTF8));
        var lines = StaticVoiceLines.Collect(door, VoiceCastJson.ParseSpeakerMap(json), [], Strings, ["ar_EG"]);

        Assert.Equal(4, lines.Count);
        Assert.Empty(Manifest.Stale(lines, VoiceCastJson.Parse(json)));
        Assert.All(Locales.All, locale => Assert.All(
            lines.Select(l => l.LineId).Concat(["prologue.door.after1", NadiaEvening.TwoGlassesLine, NadiaEvening.OrderLine]),
            id => Assert.NotNull(Manifest.Heard(id, locale.Code))));
    }

    [Fact]
    public void The_voice_without_a_speaker_is_heard_in_every_language() =>
        Assert.All(Locales.All, locale => Assert.All(
            GlassesLines.All,
            id => Assert.Equal($"ar_EG/{id}.ogg", Manifest.Heard(id, locale.Code)?.File)));

    /// <summary>An Ogg Vorbis file's length: the last page's sample position over the rate in its first header.</summary>
    private static double OggSeconds(string path)
    {
        var bytes = File.ReadAllBytes(path).AsSpan();
        var rate = BinaryPrimitives.ReadInt32LittleEndian(bytes[(bytes.IndexOf("\u0001vorbis"u8) + 12)..]);
        var samples = BinaryPrimitives.ReadInt64LittleEndian(bytes[(bytes.LastIndexOf("OggS"u8) + 6)..]);
        return (double)samples / rate;
    }
}
